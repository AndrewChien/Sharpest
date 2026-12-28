"""Complete Fastenshtein checks including all twenty legacy and twenty-six single-column tasks."""
from functools import cache
from pathlib import Path
import datetime,gzip,hashlib,importlib.util,json,os,shutil,struct,subprocess,tempfile
ROOT=Path(__file__).resolve().parents[3]
def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
ORACLE=load('single_column_full_matrix',ROOT/'eng/verify-fastenshtein.py')
COST=load('single_column_cost_matrix',ROOT/'eng/analyze-fastenshtein-costs.py')
BEFORE='f219808779068d22254acb06a68bbc4309db08bbbe1db1759acd3390734712ab'
def require(ok,message):
    if not ok:raise ValueError(message)
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def save(path,value):
    path.parent.mkdir(parents=True,exist_ok=True)
    with path.open('x',encoding='utf-8') as f:json.dump(value,f,ensure_ascii=False,indent=2)
def inventory(folder):return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file() and p!=folder/'manifest.json'}
def cli_identity(cli):
    return dict(driver=str(cli),compiler=sha(cli.parent/'Sharpest.Compiler.dll'),ownership=sha(cli.parent/'Sharpest.Ownership.dll'),files=inventory(cli.parent))
def cases():
    result=[]
    for row in COST.cases():
        n,m=len(row['First']),len(row['Second']);work=n*m
        calls=4194304 if not work else min(4194304,max(32,((8388608+work-1)//work+31)//32*32))
        result.append(dict(row,Calls=2*calls))
    target=0xd800;misses=[0,0xffff,0x4e2d,0xdc00]
    for n in [1,8,64,256,1024]:
        for pattern in (['hit-all','miss-all'] if n==1 else ['hit-all','miss-all','hit-first','hit-last','alternating','seeded-half']):
            state=0x5eed242a;first=[]
            for i in range(n):
                state=(1664525*state+1013904223)&0xffffffff
                hit=pattern=='hit-all' or pattern=='hit-first' and i==0 or pattern=='hit-last' and i==n-1 or pattern=='alternating' and i%2==0 or pattern=='seeded-half' and state>>31==1
                first.append(target if hit else misses[(state>>16)%4])
            second=[target];calls=min(1048576,max(32,((16777216+n-1)//n+31)//32*32))
            expected=ORACLE.oracle(first,second);require(expected==n-int(target in first),'Independent single-column closed form')
            result.append(dict(Name=f'single-{pattern}-{n}',First=first,Second=second,Calls=calls,Expected=expected))
    require(len(result)==46,'All original twenty and new twenty-six tasks');return result
def encode(rows):
    data=bytearray(struct.pack('<i',len(rows)))
    for row in rows:
        for key in ['First','Second']:data+=struct.pack('<i'+'H'*len(row[key]),len(row[key]),*row[key])
        data+=struct.pack('<ii',row['Calls'],row['Expected'])
    return bytes(data)
def command(folder,args,name,env=None,expected=0):
    args=list(map(str,args));path=folder/name;path.parent.mkdir(parents=True,exist_ok=True);start=datetime.datetime.now(datetime.timezone.utc).isoformat()
    with path.open('xb') as f:p=subprocess.run(args,cwd=ROOT,env=env,stdout=f,stderr=subprocess.STDOUT)
    save(folder/(name+'.receipt.json'),dict(command=args,exit_code=p.returncode,started_utc=start,completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    require(p.returncode==expected,'Actual command failed; preserve '+name);print(name,'completed',flush=True)
def host(folder,heap=False):return ['dotnet','--fx-version','10.0.10',folder/('heap-host' if heap else 'value-host')/'Host.dll']
@cache
def expected_guards():
    rows=[]
    for n in [0,1,2,3,7,15,16,17,31,32,33,127,256,257,2047,2048]:
        a=[i*257&65535 for i in range(n)];b=[(i*257+1)&65535 for i in range(min(n,3))]
        rows.extend(dict(Length=n,FirstSide=i,SecondSide=j,Result=ORACLE.oracle(a,b)) for i in range(2) for j in range(2))
    return rows
@cache
def expected_aliases():
    units=[i*513&65535 for i in range(128)]
    return [dict(Offset=o,Length=n,Result=ORACLE.oracle(units[:n],units[o:o+n])) for o in [0,1,7,31] for n in [0,1,2,16,65]]
def inspect_heap(rows):
    require(len(rows)==46,'All forty-six heap tasks')
    for i,(row,case) in enumerate(zip(rows,cases())):
        n,m=len(case['First']),len(case['Second']);require((row['Case'],row['FirstLength'],row['SecondLength'])==(i,n,m),'Actual heap task binding')
        for key,size,export,count,want in [('Calibration',17,'iat-control',17,0),('Heap',m*4,'distance',m,case['Expected'])]:
            h=row[key];blocks=int(size>0)
            fields=dict(PrimaryBaseline='Rust',Export=export,Count=count,Seed=0,Output=want,Allocations=blocks,Frees=blocks,Reallocations=0,TotalRequestedBytes=size,TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=size,PeakLiveBlocks=blocks,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={str(size)+'/0':1} if blocks else {})
            require(all(h[k]==v for k,v in fields.items()),'Actual calibrated heap '+str((i,key)))
            require(h['PeakLiveHeapBytes']>=size and (blocks or h['PeakLiveHeapBytes']==0),'Actual HeapSize extent')
def prepare(before,after,folder):
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for label,name in [('module.sp','modules/Fastenshtein/StaticLevenshtein.sp'),('rust.rs','benchmarks/fastenshtein/main.rs')]:shutil.copy2(ROOT/name,source/label)
    identities={s:cli_identity(c) for s,c in [('before',before),('after',after)]};save(folder/'identity.json',dict(cli=identities,sources=inventory(source)))
    require(identities['before']['compiler']==BEFORE!=identities['after']['compiler'],'Pinned actual parent and distinct current compiler')
    for label,project in [('value-host','benchmarks/fastenshtein/host/Host.csproj'),('heap-host','benchmarks/fastenshtein/heap-host/Host.csproj')]:
        command(folder,['dotnet','build',ROOT/project,'-c','Release','-p:RestoreLockedMode=true','-o',folder/label],label+'.log')
    (folder/'inputs.bin').write_bytes(encode(cases()));save(folder/'cases.json',cases())
    env=os.environ.copy();env.update(SHARPEST_TARGET_CPU='x86-64',SHARPEST_TARGET_FEATURES='-sse3,-ssse3,-sse4.1,-sse4.2,-avx,-avx2,-bmi,-bmi2');env.pop('SHARPEST_LLVM_PASSES',None)
    for profile,level in [('dev',0),('release',2)]:
        (folder/profile).mkdir()
        for side,cli in [('before',before),('after',after),('rust',None)]:
            dll=folder/profile/(side+'.dll');label=profile+'-'+side
            if cli:
                require(cli_identity(cli)==identities[side],'Stable CLI before build')
                command(folder,['dotnet',cli,'build-library',source/'module.sp','--export','distance=Fastenshtein.Levenshtein.Distance','--profile',profile,'-o',dll],label+'.log',env)
                require(cli_identity(cli)==identities[side],'Stable CLI after build')
            else:command(folder,['rustc',source/'rust.rs','--edition=2024','--target','x86_64-pc-windows-msvc','--crate-type=cdylib','--crate-name=fastenshtein','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64',f'--emit=link={dll},obj={dll.with_suffix(".obj")},llvm-ir={dll.with_suffix(".ll")},asm={dll.with_suffix(".s")}'],label+'.log')
            command(folder,[*host(folder),dll,label,folder/'values'/(label+'.gz')],'values/'+label+'.json')
            command(folder,[*host(folder),'guard',dll],'guard/'+label+'.json');command(folder,[*host(folder),'aliases',dll],'aliases/'+label+'.json')
            for kind in range(8):command(folder,[*host(folder),'invalid',dll,kind],f'invalid/{label}-{kind}.log',expected=70)
            command(folder,[*host(folder,True),dll,folder/'inputs.bin'],'heap/'+label+'.json')
    command(folder,[*host(folder),'csharp','csharp',folder/'values/csharp.gz'],'values/csharp.json')
    save(folder/'tools.json',dict(dotnet=subprocess.check_output(['dotnet','--info'],text=True),rustc=subprocess.check_output(['rustc','-vV'],text=True),cpu='x86-64',sharpest_features=env['SHARPEST_TARGET_FEATURES'],runtime='10.0.10'))
    save(folder/'manifest.json',inventory(folder));verify(folder)
def verify(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact native inventory')
    require(read(folder/'cases.json')==cases() and (folder/'inputs.bin').read_bytes()==encode(cases()),'Exact complete tasks')
    identity=read(folder/'identity.json');require(identity['cli']['before']['compiler']==BEFORE!=identity['cli']['after']['compiler'],'Pinned actual compiler variants');require(inventory(folder/'source')==identity['sources'],'Actual module source identities')
    require((folder/'source/module.sp').read_bytes()==(ROOT/'modules/Fastenshtein/StaticLevenshtein.sp').read_bytes() and (folder/'source/rust.rs').read_bytes()==(ROOT/'benchmarks/fastenshtein/main.rs').read_bytes(),'Unchanged actual module algorithms')
    expected=ORACLE.expected_records();digest=hashlib.sha256(expected).hexdigest().upper();calls=0
    with tempfile.TemporaryDirectory(prefix='sharpest-static-replay-') as temporary:
        for profile in ['dev','release']:
            for side in ['before','after','rust']:
                label=profile+'-'+side;dll=folder/profile/(side+'.dll')
                saved=read(folder/'values'/(label+'.json'));require(saved==dict(Implementation=label,Inputs=262864,ResultsSHA256=digest) and gzip.decompress((folder/'values'/(label+'.gz')).read_bytes())==expected,'Every saved complete scalar '+label)
                fresh=Path(temporary)/(label+'.gz');report=json.loads(subprocess.check_output(list(map(str,[*host(folder),dll,label,fresh]))))
                require(report==saved and gzip.decompress(fresh.read_bytes())==expected,'Every fresh actual native scalar '+label);calls+=262864
                for mode,oracle in [('guard',expected_guards()),('aliases',expected_aliases())]:
                    require(read(folder/mode/(label+'.json'))==oracle,'Saved protected/aliased buffers '+label)
                    require(json.loads(subprocess.check_output(list(map(str,[*host(folder),mode,dll]))))==oracle,'Actual protected/aliased buffers '+label)
                for kind in range(8):
                    receipt=read(folder/f'invalid/{label}-{kind}.log.receipt.json');require(receipt['exit_code']==70,'Saved invalid descriptor '+label)
                    process=subprocess.run(list(map(str,[*host(folder),'invalid',dll,kind])),stdout=subprocess.PIPE,stderr=subprocess.PIPE);require(process.returncode==70,'Actual invalid descriptor '+label)
                saved_heap=read(folder/'heap'/(label+'.json'));inspect_heap(saved_heap)
                fresh_heap=json.loads(subprocess.check_output(list(map(str,[*host(folder,True),dll,folder/'inputs.bin']))));inspect_heap(fresh_heap);require(fresh_heap==saved_heap,'Exact fresh actual heap '+label)
    require(read(folder/'values/csharp.json')==dict(Implementation='csharp',Inputs=262864,ResultsSHA256=digest) and gzip.decompress((folder/'values/csharp.gz').read_bytes())==expected,'Original C# complete result oracle')
    require(read(folder/'heap/dev-before.json')==read(folder/'heap/dev-after.json') and read(folder/'heap/release-before.json')==read(folder/'heap/release-after.json'),'Every parent heap metric retained')
    return dict(native_results=calls,original_results=262864,guard_cases=384,alias_cases=120,invalid_runs=48,heap_windows=276,positive_controls=276,results_sha256=digest,manifest_sha256=sha(folder/'manifest.json'))
