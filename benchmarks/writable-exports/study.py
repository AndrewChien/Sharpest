"""External UTF buffers vs Rust; prepare <cli.dll> <new-directory> or verify <directory>.

Full returned states, source/target bytes, guards, tails and ordered aliased copyout.
This is a behavior experiment, with no timing or memory-usage acceptance claims.
"""
import argparse,ctypes,datetime,hashlib,json,os,random,re,shutil,struct,subprocess,sys
from pathlib import Path
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[2]
FEATURES='+cx16,+sse,+sse2,+sse3,+sahf'
# sahf is already in this fixed Rust MSVC target's baseline. Its explicit
# frontend switch is unstable; verify the complete effective backend set instead.
RUST_FEATURES='+cmpxchg16b,+sse,+sse2,+sse3'

def require(value,message):
    if not value:raise ValueError(message)
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def save(path,value):path.write_text(json.dumps(value,ensure_ascii=False,indent=2),encoding='utf-8')
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def policy():
    return dict(primary='Rust',timed=False,revision=2,target='x86_64-pc-windows-msvc',cpu='x86-64',backend_features=FEATURES,rust_features=RUST_FEATURES,
        scope='External initialized caller buffers; explicit common compilation-unit features and same-build Rust pre/post LLVM bitcode. Prebuilt Rust std remains separate. No heap, stack-size, RSS, GC or build-time acceptance.')
def oracle(kind,source):
    try:
        text=source.decode('utf-8' if kind==0 else 'utf-16-le',errors='strict')
        return text.encode('utf-16-le' if kind==0 else 'utf-8',errors='strict'),-1
    except UnicodeDecodeError as error:return b'',error.start//(1 if kind==0 else 2)

def cases():
    inputs=[]
    texts=['','A','中','😀','\0\ufeffe\u0301\uffff',''.join(chr(c) for c in [0x7f,0x80,0x7ff,0x800,0xd7ff,0xe000,0xffff,0x10000,0x10ffff])]
    texts += ['A'*n+tail for n in [7,15,16,17,31,32,33,63,64,65,127,128,129] for tail in ['', '中😀']]
    rng=random.Random(880088)
    for n in range(32):
        values=[rng.randrange(0x110000) for _ in range(n)]
        texts.append(''.join(chr(c) for c in values if not 0xd800<=c<=0xdfff))
    for text in texts:
        for kind in [0,1]:inputs.append((kind,text.encode('utf-8' if kind==0 else 'utf-16-le')))
    for value in ['80','c080','e08080','eda080','f0808080','f4908080','f5808080','c2','e0a0','f09080','41e228a1','41f09f98']:
        for prefix in [b'',b'A'*17]:inputs.append((0,prefix+bytes.fromhex(value)))
    for values in [[0xd800],[0xdfff],[65,0xd800],[0xd800,65],[0xdc00,0xd800],[0xdbff,0xdbff],[0xd800,0xdc00,0xdc00]]:
        inputs.append((1,b''.join(struct.pack('<H',v) for v in values)))
    for n in range(1,65):inputs.append((0,bytes(rng.randrange(256) for _ in range(n))))
    rows=[]
    for kind,source in dict.fromkeys(inputs):
        output,_=oracle(kind,source);count=len(output)//(2 if kind==0 else 1)
        for capacity in sorted({0,max(0,count-1),count,count+3}):rows.append(dict(kind=kind,source=source.hex(),capacity=capacity,alias='separate'))
    for kind,text in [(0,'A中😀'),(1,'A中😀')]:
        for source in [text.encode('utf-8' if kind==0 else 'utf-16-le'),b'\xff' if kind==0 else b'\x00\xd8']:
            output,_=oracle(kind,source);count=len(output)//(2 if kind==0 else 1)
            for capacity in sorted({0,count,count+3}):
                for alias in ['same','source','destination']:rows.append(dict(kind=kind,source=source.hex(),capacity=capacity,alias=alias))
    return rows

def initial(case):
    source=bytes.fromhex(case['source']);width=2 if case['kind']==0 else 1
    return bytearray(b'Z'*16+source+b'Z'*16),bytearray(b'\xa5'*(32+width*case['capacity']))
def expected(case):
    source,target=initial(case);converted,error=oracle(case['kind'],bytes.fromhex(case['source']))
    width=2 if case['kind']==0 else 1;success=error==-1 and len(converted)//width<=case['capacity'];written=len(converted)//width if success else 0
    if success:target[16:16+len(converted)]=converted
    a,b=written,error
    if case['alias']=='same':a=error
    elif case['alias']=='source':struct.pack_into('<i',source,16,written)
    elif case['alias']=='destination':struct.pack_into('<i',target,16,written)
    return dict(result=int(success),written=a,error=b,source=source.hex(),destination=target.hex())
def observe(function,case):
    a,b=initial(case);source=ctypes.create_string_buffer(bytes(a),len(a));target=ctypes.create_string_buffer(bytes(b),len(b))
    start=ctypes.addressof(source)+16;output=ctypes.addressof(target)+16
    require(start%4==0 and output%4==0,'Aligned host storage')
    written,error=ctypes.c_int32(67),ctypes.c_int32(68)
    first,second=ctypes.addressof(written),ctypes.addressof(error)
    if case['alias']=='same':second=first
    elif case['alias']=='source':first=start
    elif case['alias']=='destination':first=output
    size=len(bytes.fromhex(case['source']))//(1 if case['kind']==0 else 2)
    result=function(start if size else None,size,output if case['capacity'] else None,case['capacity'],first,second)
    return dict(result=result,written=ctypes.c_int32.from_address(first).value,error=ctypes.c_int32.from_address(second).value,source=source.raw.hex(),destination=target.raw.hex())
def compare(actual,wanted):require(actual==wanted,'Complete state/source/destination/guard/copyout comparison')
def run_library(path,inputs):
    dll=ctypes.CDLL(str(path));functions=[getattr(dll,n) for n in ['decode','encode']]
    for f in functions:f.argtypes=[ctypes.c_void_p,ctypes.c_int32,ctypes.c_void_p,ctypes.c_int32,ctypes.c_void_p,ctypes.c_void_p];f.restype=ctypes.c_int32
    try:return [observe(functions[c['kind']],c) for c in inputs]
    finally:require(ctypes.windll.kernel32.FreeLibrary(ctypes.c_void_p(dll._handle))!=0,'Release native module')
def command(folder,args,name,overrides=None):
    args=list(map(str,args));overrides=overrides or {};started=datetime.datetime.now(datetime.timezone.utc).isoformat()
    with (folder/name).open('xb') as log:
        process=subprocess.Popen(args,cwd=ROOT,env=dict(os.environ,**overrides),stdout=log,stderr=subprocess.STDOUT);code=process.wait()
    save(folder/(name+'.command.json'),dict(command=args,overrides=overrides,pid=process.pid,exit_code=code,started_utc=started,
        completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    require(code==0,'Command failed: '+name)

def ir_features(text):
    values=re.findall(r'"target-features"="([^"]+)"',text)
    require(values and all(set(value.split(','))==set(FEATURES.split(',')) for value in values),'Exact Rust compilation-unit backend features')
    require(set(re.findall(r'"target-cpu"="([^"]+)"',text))=={'x86-64'},'Exact Rust compilation-unit CPU')
    require('target triple = "x86_64-pc-windows-msvc"' in text,'Exact Rust compilation-unit triple')

def candidate_api(text):
    for method in ['TryDecodeUtf8Into','TryEncodeUtf8Into']:
        original='Sharpest.Text.UtfTranscoder.'+method
        require(text.count(original)==1,'Single explicit transcoder route '+method)
        text=text.replace(original,'Sharpest.Text.UtfTranscoderAsciiCandidate.'+method)
    return text

def sharpest_sources(folder):
    variant=read(folder/'versions.json').get('variant','baseline')
    require(variant in ['baseline','ascii-prefix'],'Known transcoder variant')
    source=folder/'source';candidate=variant=='ascii-prefix'
    require(all((source/name).is_file()==candidate for name in ['CandidateApi.sp','AsciiPrefixCandidate.sp']),'Exact optional candidate sources')
    if candidate:
        require((source/'CandidateApi.sp').read_text(encoding='utf-8')==candidate_api((source/'Api.sp').read_text(encoding='utf-8')),'Only transcoder routing changes in candidate API')
    names=['CandidateApi.sp' if candidate else 'Api.sp','Utf8.sp','UtfTranscoder.sp']
    if candidate:names.append('AsciiPrefixCandidate.sp')
    return [source/name for name in names]

def verify_build(folder):
    versions=read(folder/'versions.json');recorded=Path(versions['recorded_directory']);reports=[]
    for level,profile in [(0,'dev'),(2,'release')]:
        sharp=read(folder/f'sharpest-o{level}.log.command.json');rust=read(folder/f'rust_o{level}.log.command.json')
        common=[recorded/path.relative_to(folder) for path in sharpest_sources(folder)]
        expected=['dotnet',versions['cli'],'build-library',*map(str,common),'--export','decode=Sharpest.Text.Native.Api.Decode','--export','encode=Sharpest.Text.Native.Api.Encode','--profile',profile,'-o',str(recorded/f'sharpest-o{level}.dll')]
        require(sharp['command']==expected and sharp['overrides']=={'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':FEATURES},'Actual Sharpest target build command')
        expected=['rustc',str(recorded/'source/reference.rs'),'--edition=2024','--crate-type=cdylib','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+RUST_FEATURES,'-C','save-temps','--emit=link,obj,llvm-ir,asm','--crate-name',f'rust_o{level}','--out-dir',str(recorded)]
        require(rust['command']==expected and rust['overrides']=={},'Actual Rust target and save-temps build command')
        for build in [sharp,rust]:require(build['pid']>0 and build['exit_code']==0 and build['started_utc']<build['completed_utc'],'Actual completed build')
        before=list(folder.glob(f'rust_o{level}.*-cgu.0.rcgu.no-opt.bc'));require(len(before)==1,'Single same-build Rust preoptimization CGU')
        prefix=before[0].name.removesuffix('.no-opt.bc');after=folder/(prefix+'.bc')
        for path in [before[0],after]:require(path.read_bytes().startswith(b'BC\xc0\xde') and path.stat().st_size>100,'Actual LLVM bitcode '+path.name)
        ir=(folder/f'rust_o{level}.ll').read_text(encoding='utf-8');ir_features(ir)
        for suffix,public in [('.ll','.ll'),('.o','.o'),('.s','.s')]:
            require((folder/(prefix+suffix)).read_bytes()==(folder/f'rust_o{level}{public}').read_bytes(),'Same CGU optimized output '+suffix)
        reports.append(dict(level=level,preoptimization=before[0].name,pre_sha256=sha(before[0]),optimized=after.name,optimized_sha256=sha(after),llvm_ir_sha256=sha(folder/f'rust_o{level}.ll')))
    return dict(policy=policy(),variant=versions.get('variant','baseline'),rust_cgu=reports,backend_source_sha256=sha(folder/'source/NativeLlvm.cs'))

def prepare(cli,folder,variant='baseline'):
    require(variant in ['baseline','ascii-prefix'],'Known transcoder variant')
    require(os.name=='nt' and struct.calcsize('P')==8,'Windows x64')
    require(not any(os.environ.get(n) for n in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']),'No external target/pass overrides')
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    files={'Api.sp':ROOT/'examples/utf-transcode-buffer/Api.sp','Utf8.sp':ROOT/'lib/Sharpest.Text/Utf8.sp','UtfTranscoder.sp':ROOT/'lib/Sharpest.Text/UtfTranscoder.sp','NativeLlvm.cs':ROOT/'src/Sharpest.Compiler/NativeLlvm.cs','reference.rs':Path(__file__).with_name('reference.rs'),'study.py':Path(__file__)}
    for name,path in files.items():shutil.copy2(path,source/name)
    if variant=='ascii-prefix':
        shutil.copy2(Path(__file__).with_name('AsciiPrefixCandidate.sp'),source/'AsciiPrefixCandidate.sp')
        (source/'CandidateApi.sp').write_text(candidate_api((source/'Api.sp').read_text(encoding='utf-8')),encoding='utf-8')
    save(folder/'policy.json',policy());save(folder/'cases.json',cases())
    save(folder/'versions.json',dict(rust=subprocess.check_output(['rustc','-vV'],text=True),dotnet=subprocess.check_output(['dotnet','--info'],text=True),compiler_sha256=sha(cli.parent/'Sharpest.Compiler.dll'),driver_sha256=sha(cli),cli=str(cli),recorded_directory=str(folder),variant=variant))
    for level,profile in [(0,'dev'),(2,'release')]:
        name=f'sharpest-o{level}'
        command(folder,['dotnet',cli,'build-library',*sharpest_sources(folder),'--export','decode=Sharpest.Text.Native.Api.Decode','--export','encode=Sharpest.Text.Native.Api.Encode','--profile',profile,'-o',folder/(name+'.dll')],name+'.log',{'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':FEATURES})
        command(folder,['rustc',source/'reference.rs','--edition=2024','--crate-type=cdylib','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+RUST_FEATURES,'-C','save-temps','--emit=link,obj,llvm-ir,asm','--crate-name',f'rust_o{level}','--out-dir',folder],f'rust_o{level}.log')
    save(folder/'build-contract.json',verify_build(folder))
    for name in ['sharpest-o0','rust_o0','sharpest-o2','rust_o2']:
        rows=run_library(folder/(name+'.dll'),cases());save(folder/(name+'.json'),rows);compare(rows,[expected(c) for c in cases()])
    save(folder/'manifest.json',{p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file()})

def verify(folder):
    require(os.name=='nt' and struct.calcsize('P')==8,'Windows x64')
    inventory=read(folder/'manifest.json')
    require(set(inventory)=={p.relative_to(folder).as_posix() for p in folder.rglob('*') if p.is_file() and p!=folder/'manifest.json'},'Exact inventory')
    for name,digest in inventory.items():require(sha(folder/name)==digest,'Frozen bytes '+name)
    require(sha(Path(__file__))==sha(folder/'source/study.py'),'Exact oracle script')
    require(read(folder/'policy.json')==policy() and read(folder/'cases.json')==cases(),'Fixed policy and complete inputs')
    require(read(folder/'build-contract.json')==verify_build(folder),'Same-build IR and explicit target contract')
    wanted=[expected(c) for c in cases()];reports=[]
    for name in ['sharpest-o0','rust_o0','sharpest-o2','rust_o2']:
        compare(read(folder/(name+'.json')),wanted);compare(run_library(folder/(name+'.dll'),cases()),wanted)
        reports.append(dict(name=name,sha256=sha(folder/(name+'.dll')),recorded_full_states=len(wanted),fresh_full_states=len(wanted)))
    return dict(**policy(),variant=read(folder/'versions.json').get('variant','baseline'),cases=len(wanted),reports=reports,build_contract=read(folder/'build-contract.json'))

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','prepare-candidate','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action in ['prepare','prepare-candidate']:require(len(paths)==2,'prepare[-candidate] <cli.dll> <new-directory>');prepare(*paths,variant='ascii-prefix' if args.action=='prepare-candidate' else 'baseline')
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),indent=2))
