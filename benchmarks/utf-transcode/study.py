"""Strict UTF conversion against Rust with complete in-kernel comparison and heap requests.

prepare <cli.dll> <new-directory>; verify <directory>. No timing or history dependency.
"""
import argparse,ctypes,importlib.util,json,os,random,shutil,struct,subprocess
from functools import cache
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]

def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module
FILL=load('transcode_heap',ROOT/'benchmarks/span-fill/study.py')
require,sha,read,save,command=FILL.require,FILL.sha,FILL.read,FILL.save,FILL.command

def policy():return dict(primary='Rust std::str::from_utf8 / char::decode_utf16 with exact-capacity Vec output',timed=False,scope='Both passes, exact output allocation, full element comparison and cleanup. Borrowed source/expected buffers supplied by observer outside module heap. Actual HeapAlloc/HeapFree requests, not process RSS or elapsed-time evidence.')

@cache
def cases():
    rows=[]
    def add(kind,source):
        encoding='utf-8' if kind==0 else 'utf-16-le'
        try:output=source.decode(encoding).encode('utf-16-le' if kind==0 else 'utf-8');error=-1
        except UnicodeDecodeError as e:output=b'';error=e.start//(1 if kind==0 else 2)
        rows.append(dict(kind=kind,source=source,output=output,error=error))
    for n in [0,1,7,15,16,17,31,32,33,63,64,65,257,4096]:
        for pattern in ['A','中','😀','\0\ufeffe\u0301\uffff']:
            text=(pattern*n);add(0,text.encode());add(1,text.encode('utf-16-le'))
    for byte in range(256):add(0,b'A'+bytes([byte]))
    for prefix in [b'',b'abc',b'\xf0\x9f\x98\x80',b'A'*31]:
        for bad in ['80','BF','C080','C1BF','C2','C27F','E09F80','EDA080','EDBFBF','E0A0','F08FBFBF','F4908080','F5808080','FF','F09080','F09080C0']:
            add(0,prefix+bytes.fromhex(bad))
    for prefix in [[],[65],[0xD83D,0xDE00],[65]*31]:
        for bad in [[0xD800],[0xDFFF],[0xD800,65],[0xD800,0xD800],[0xDFFF,0xD800]]:add(1,struct.pack('<'+'H'*(len(prefix)+len(bad)),*(prefix+bad)))
    rng=random.Random(860086)
    for _ in range(48):
        scalars=[rng.randrange(0x110000) for _ in range(rng.randrange(1,100))];text=''.join(chr(s) for s in scalars if not 0xD800<=s<=0xDFFF)
        add(0,text.encode());add(1,text.encode('utf-16-le'))
    return rows

def bundle():
    return struct.pack('<ii',0x00860001,len(cases()))+b''.join(struct.pack('<iiii',c['kind'],c['error'],len(c['source'])//(1 if c['kind']==0 else 2),len(c['output'])//(2 if c['kind']==0 else 1))+c['source']+c['output'] for c in cases())

def prepare(cli,folder):
    require(not any(os.environ.get(n) for n in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']),'Default x86-64 O0/O2 required')
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for name in ['Kernels.sp','reference.rs']:shutil.copy2(Path(__file__).parent/name,source/name)
    for name in ['Utf8.sp','UtfTranscoder.sp']:shutil.copy2(ROOT/'lib/Sharpest.Text'/name,source/name)
    shutil.copytree(cli.parent,folder/'compiler');cli=folder/'compiler'/cli.name
    save(folder/'plan.json',policy());save(folder/'versions.json',dict(rust=subprocess.check_output(['rustc','-vV'],text=True),dotnet=subprocess.check_output(['dotnet','--info'],text=True)))
    command(folder,['dotnet','restore','benchmarks/utf-transcode/Host.csproj','--locked-mode'],'host-restore.log')
    command(folder,['dotnet','build','benchmarks/utf-transcode/Host.csproj','-c','Release','--no-restore'],'host-build.log')
    shutil.copytree(ROOT/'benchmarks/utf-transcode/bin/Release/net10.0',folder/'host');(folder/'inputs.bin').write_bytes(bundle())
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))));dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    save(folder/'dumper.json',dict(path=str(dumpbin),sha256=sha(dumpbin)))
    for level,profile in [(0,'dev'),(2,'release')]:
        command(folder,['dotnet',cli,'build-library',*[source/n for n in ['Kernels.sp','Utf8.sp','UtfTranscoder.sp']],'--profile',profile,'-o',folder/f'sharpest-o{level}.dll','--export','decode=Api.Decode','--export','encode=Api.Encode'],f'sharpest-o{level}.log')
        command(folder,['rustc',source/'reference.rs','--edition=2024','--crate-type=cdylib','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','--emit=link,obj,llvm-ir,asm','--crate-name',f'rust_o{level}','--out-dir',folder],f'rust_o{level}.log')
        for name in [f'sharpest-o{level}',f'rust_o{level}']:
            command(folder,[dumpbin,'/nologo','/disasm','/symbols',folder/(name+('.obj' if name.startswith('sharpest') else '.o'))],name+'.object-disasm.txt')
            command(folder,[dumpbin,'/nologo','/disasm',folder/(name+'.dll')],name+'.disasm.txt')
            command(folder,[dumpbin,'/nologo','/headers','/exports','/imports','/pdata',folder/(name+'.dll')],name+'.pe.txt')
            command(folder,['dotnet',folder/'host/Host.dll',folder/(name+'.dll'),folder/'inputs.bin',folder/(name+'.outputs.bin')],name+'.json')
    save(folder/'prepared.json',{p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file()})

def verify(folder,library_root=None):
    library_root=ROOT/'lib/Sharpest.Text' if library_root is None else library_root
    require(read(folder/'plan.json')==policy(),'Fixed scope')
    for name,digest in read(folder/'prepared.json').items():require(sha(folder/name)==digest,'Actual frozen bytes '+name)
    for name in ['Kernels.sp','reference.rs']:require((folder/'source'/name).read_bytes()==(Path(__file__).parent/name).read_bytes(),'Actual probe source '+name)
    for name in ['Utf8.sp','UtfTranscoder.sp']:require((folder/'source'/name).read_bytes()==(library_root/name).read_bytes(),'Actual production library '+name)
    require((folder/'inputs.bin').read_bytes()==bundle(),'Complete independently generated inputs and expected output arrays')
    reports=[]
    for name in ['sharpest-o0','rust_o0','sharpest-o2','rust_o2']:
        report=read(folder/(name+'.json'));require(report['PrimaryBaseline']=='Rust' and report['Runtime']=='10.0.10' and report['LibrarySha256']==sha(folder/(name+'.dll')),'Actual observer identity')
        FILL.BASE.heap_check(report['Calibration'],0,1,17,17,{'17/0':1})
        require(report['Cases']==len(cases()) and len(report['Rows'])==len(cases()) and (folder/(name+'.outputs.bin')).read_bytes()==bytes(4*len(cases())),'All full-output comparison statuses')
        dll=ctypes.CDLL(str(folder/(name+'.dll')));functions=[getattr(dll,n) for n in ['decode','encode']]
        for f in functions:f.argtypes=[ctypes.c_void_p,ctypes.c_int,ctypes.c_void_p,ctypes.c_int,ctypes.c_int];f.restype=ctypes.c_int
        for index,(c,row) in enumerate(zip(cases(),report['Rows'])):
            n=len(c['source'])//(1 if c['kind']==0 else 2);m=len(c['output'])//(2 if c['kind']==0 else 1);size=len(c['output']);hist=row['Heap']['AllocationHistogram'];sizes={}
            require((row['Index'],row['Kind'],row['Length'],row['ExpectedLength'],row['Error'])==(index,c['kind'],n,m,c['error']),'Complete actual case identity')
            for key,count in hist.items():
                amount,flags=map(int,key.split('/'));require(flags in [0,8],'Actual allocation flags');sizes[amount]=sizes.get(amount,0)+count
            require(sizes==({size:1} if size else {}),'One exact nonempty output allocation; invalid/empty allocate nothing')
            FILL.BASE.heap_check(row['Heap'],0,int(size>0),size,size,hist)
            a=ctypes.create_string_buffer(c['source']);b=ctypes.create_string_buffer(c['output'])
            require(functions[c['kind']](a,n,b,m,c['error'])==0,'Fresh full-output comparison '+name)
        native_controls=0
        for kind in [0,1]:
            c=next(c for c in cases() if c['kind']==kind and len(c['output'])>=8)
            n=len(c['source'])//(1 if kind==0 else 2);m=len(c['output'])//(2 if kind==0 else 1);a=ctypes.create_string_buffer(c['source'])
            for position in [0,len(c['output'])//2,len(c['output'])-1]:
                wrong=bytearray(c['output']);wrong[position]^=1;b=ctypes.create_string_buffer(bytes(wrong))
                require(functions[kind](a,n,b,m,-1)==2,'Actual native full output comparison rejects corruption '+name);native_controls+=1
            b=ctypes.create_string_buffer(c['output']+b'\0\0')
            require(functions[kind](a,n,b,m+1,-1)==1 and functions[kind](a,n,b,m,0)==1,'Actual native output length and success state checked '+name);native_controls+=2
            c=next(c for c in cases() if c['kind']==kind and c['error']>=0)
            a=ctypes.create_string_buffer(c['source']);n=len(c['source'])//(1 if kind==0 else 2)
            require(functions[kind](a,n,None,0,c['error']+1)==1,'Actual native error offset checked '+name);native_controls+=1
        reports.append(dict(name=name,cases=len(cases()),recorded_statuses=len(cases()),fresh_full_output_comparisons=len(cases()),heap_observations=1+len(cases()),native_comparison_controls=native_controls,output_bytes_compared=sum(len(c['output']) for c in cases())))
    return dict(**policy(),reports=reports)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==2,'prepare <cli.dll> <new-directory>');prepare(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),indent=2))
