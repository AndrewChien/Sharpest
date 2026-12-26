"""Freeze/replay complete UTF-8 bytes, hash controls and calibrated native heaps."""
from collections import Counter
from pathlib import Path
import argparse,ctypes,hashlib,importlib.util,json,os,shutil,sys
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent


def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m


COMMON=load('chain_common',ROOT/'benchmarks/string-literal-concat/recheck.py')
ORACLE=load('chain_oracle',ROOT/'eng/verify-string-concat.py')
SIDES=['before','after','rust']
PROFILES=[('dev',0),('release',2)]


def require(ok,message):
    if not ok:raise ValueError(message)


def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))


def files(path):return {p.relative_to(path).as_posix():sha(p) for p in sorted(path.rglob('*')) if p.is_file()}


def save(path,value):COMMON.save(path,value)


def complete_bytes(specification):
    count,kind,shape=specification>>3,(specification>>2)&1,specification&3
    a=ORACLE.data(count,kind)
    return [b'A'+a+'\0中'.encode(),a+b'B'+a,a+b'BC'+a,a][shape]


def byte_cases():
    rows=[]
    for count in [0,1,2,17,257]:
        for kind in [0,1]:
            for shape in range(4):
                spec=(count<<3)|(kind<<2)|shape;data=complete_bytes(spec)
                for index in [-1,*range(len(data)),len(data),len(data)+1]:
                    rows.append(dict(Export='read_byte',First=spec,Second=index,
                        Expected=len(data) if index<0 else data[index] if index<len(data) else -1))
    return rows


def hash_cases():
    return [dict(Export=e,First=n,Second=k,Expected=ORACLE.oracle(e,n,k))
        for e in ORACLE.EXPORTS for n in ORACLE.LENGTHS for k in range(4)]


def heap_cases():
    return [c for c in byte_cases() if c['Second']==-1]+[
        dict(Export=e,First=n,Second=k,Expected=ORACLE.oracle(e,n,k))
        for e in ORACLE.EXPORTS for n in [0,1,257,65536] for k in range(4)]


def heap_model(side,c):
    if c['Export']!='read_byte':
        model=ORACLE.heap_oracle(c['Export'],c['First'],c['Second'])
        if side=='before' and c['Export']=='chain':
            a=len(ORACLE.data(c['First'],c['Second']));sizes=[a,a+1,a+5]
        else:return {k:v for k,v in model.items() if k!='AllocationHistogram'}
    else:
        a=len(ORACLE.data(c['First']>>3,(c['First']>>2)&1));shape=c['First']&3
        sizes=[a]+([[a+1,a+5],[a+1,2*a+1],[a+1,a+1,2*a+2],[a,a]][shape]
            if side=='before' else [[a+5],[2*a+1],[2*a+2],[a]][shape])
    sizes=[s for s in sizes if s]
    return dict(Allocations=len(sizes),Frees=len(sizes),Reallocations=0,TotalRequestedBytes=sum(sizes),
        TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=sum(sizes),PeakLiveBlocks=len(sizes),
        RemainingBlocks=0,RemainingRequestedBytes=0)


def prepare(before,after,dumpbin,directory):
    for key in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']:
        require(not os.environ.get(key),'Default target/passes required: '+key)
    directory.mkdir(parents=True,exist_ok=False)
    save(directory/'plan.json',dict(primary='Rust',full_acceptance=False,compilers={s:files(c.parent) for s,c in [('before',before),('after',after)]},
        dumpbin_sha256=sha(dumpbin),profiles=PROFILES,heap_cases=heap_cases(),
        limits='Requested native heap and complete outputs; no timing, total process memory, GC, compilation-speed or whole-language acceptance.'))
    save(directory/'heap-model.json',{s:[heap_model(s,c) for c in heap_cases()] for s in SIDES})
    sources=[*HERE.glob('*.sp'),*HERE.glob('*.rs'),*HERE.glob('*.py'),ROOT/'benchmarks/strings/ConcatKernels.sp',
        ROOT/'benchmarks/strings/concat.rs',ROOT/'eng/verify-string-concat.py',ROOT/'eng/verify-stack-probes.py',
        ROOT/'benchmarks/string-literal-concat/recheck.py',ROOT/'benchmarks/string-literal-concat/timing/measure.py',
        ROOT/'benchmarks/interface-borrows/timing/measure.py',ROOT/'eng/analyze-fastenshtein-costs.py',
        * (ROOT/'benchmarks/string-literal-concat/heap-host').glob('*.cs*'),
        ROOT/'benchmarks/string-literal-concat/heap-host/packages.lock.json',
        ROOT/'benchmarks/retained-objects/host/HeapObservation.cs',ROOT/'Directory.Build.props',ROOT/'global.json']
    for p in sources:
        target=directory/'source'/p.relative_to(ROOT);target.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(p,target)
    for side,cli in [('before',before),('after',after)]:shutil.copytree(cli.parent,directory/(side+'-cli'))
    run=lambda args,name:COMMON.command(directory,args,name)
    run(['rustc','--version','--verbose'],'rustc.txt');run(['dotnet','--info'],'dotnet.txt')
    run(['dotnet','build',ROOT/'benchmarks/string-literal-concat/heap-host/Host.csproj','-c','Release',
        '-p:RestoreLockedMode=true','-o',directory/'heap-host'],'heap-build.log')
    run(['rustc',HERE/'timing-host.rs','--edition=2024','-C','opt-level=2','-C','panic=abort','-C','target-cpu=x86-64',
        f'--emit=link={directory/"host.exe"},llvm-ir={directory/"host.ll"},asm={directory/"host.s"}'],'host-build.log')
    outputs=[]
    for profile,level in PROFILES:
        (directory/profile).mkdir()
        for side in SIDES:
            for suite in ['hash','bytes']:
                dll=directory/profile/(side+'-'+suite+'.dll')
                if side!='rust':
                    args=['dotnet',directory/(side+'-cli')/'sharpest.dll','build-library',
                        ROOT/'benchmarks/strings/ConcatKernels.sp' if suite=='hash' else HERE/'Bytes.sp','--profile',profile,'-o',dll]
                    for export,method in ([('concat','Concat'),('self_concat','Self'),('empty','Empty'),('chain','Chain')] if suite=='hash' else [('read_byte','ReadByte')]):
                        args+=['--export',export+'='+('Sharpest.StringBench.ConcatKernels.' if suite=='hash' else 'ChainBytes.')+method]
                else:
                    args=['rustc',ROOT/'benchmarks/strings/concat.rs' if suite=='hash' else HERE/'bytes.rs','--edition=2024',
                        '--crate-type=cdylib','--crate-name=rust','-C','opt-level='+str(level),'-C','panic=abort',
                        '-C','codegen-units=1','-C','target-cpu=x86-64',
                        f'--emit=link={dll},llvm-ir={dll.with_suffix(".ll")},asm={dll.with_suffix(".s")}']
                run(args,profile+'/'+side+'-'+suite+'.log')
                lib=ctypes.CDLL(str(dll))
                for index,c in enumerate(hash_cases() if suite=='hash' else byte_cases()):
                    fn=getattr(lib,c['Export']);fn.argtypes=[ctypes.c_int32,ctypes.c_int32];fn.restype=ctypes.c_int32
                    actual=fn(c['First'],c['Second']);require(actual==c['Expected'],'Complete native output '+str((profile,side,suite,index)))
                    outputs.append(dict(profile=profile,side=side,suite=suite,case=index,actual=actual))
                cases=[c for c in heap_cases() if (c['Export']=='read_byte')==(suite=='bytes')]
                casefile=directory/(suite+'-heap-cases.json')
                if not casefile.exists():save(casefile,cases)
                run(['dotnet',directory/'heap-host/Host.dll',dll,casefile],'heap/'+profile+'-'+side+'-'+suite+'.json')
                run([dumpbin,'/disasm',dll],profile+'/'+side+'-'+suite+'.disasm.txt')
                run([dumpbin,'/headers','/exports','/pdata',dll],profile+'/'+side+'-'+suite+'.pe.txt')
    save(directory/'outputs.json',outputs);save(directory/'manifest.json',files(directory))


def verify(directory):
    actual=files(directory);actual.pop('manifest.json',None);require(actual==read(directory/'manifest.json'),'Exact native archive hashes/inventory')
    mandatory={'plan.json','heap-model.json','outputs.json','commands.jsonl','rustc.txt','dotnet.txt',
        'host.exe','host.ll','host.s','bytes-heap-cases.json','hash-heap-cases.json',
        'source/benchmarks/string-concat-chain/recheck.py','source/benchmarks/string-concat-chain/Bytes.sp',
        'source/benchmarks/string-concat-chain/bytes.rs','source/benchmarks/string-concat-chain/timing.py',
        'source/benchmarks/string-concat-chain/timing-host.rs','source/benchmarks/strings/ConcatKernels.sp',
        'source/benchmarks/strings/concat.rs','source/eng/verify-string-concat.py'}
    for profile,_ in PROFILES:
        for side in SIDES:
            for suite in ['hash','bytes']:
                stem=profile+'/'+side+'-'+suite
                mandatory|={stem+ext for ext in ['.dll','.ll','.log','.disasm.txt','.pe.txt']}
                if side!='rust':mandatory.add(stem+'.codegen.ll')
                mandatory.add('heap/'+profile+'-'+side+'-'+suite+'.json')
    require(mandatory<=actual.keys(),'Mandatory codegen, source, output and heap evidence')
    plan=read(directory/'plan.json');require(plan['primary']=='Rust' and plan['full_acceptance'] is False,'Rust primary and scoped acceptance')
    require(plan['profiles']==[list(v) for v in PROFILES] and plan['heap_cases']==heap_cases(),'Fixed profiles and heap coverage')
    for side in SIDES[:2]:require(files(directory/(side+'-cli'))==plan['compilers'][side],'Actual compiler '+side)
    for n,d in files(directory/'source').items():require(sha(ROOT/n)==d,'Actual frozen source '+n)
    require('release: 1.98.1' in (directory/'rustc.txt').read_text(),'Fixed Rust version')
    models={s:[heap_model(s,c) for c in heap_cases()] for s in SIDES}
    require(read(directory/'heap-model.json')==models,'Independent resource predictions')
    expected=[];observations=0;pids=set();images={}
    for profile,_ in PROFILES:
        images[profile]={}
        for side in SIDES:
            for suite in ['hash','bytes']:
                stem=side+'-'+suite;dll=directory/profile/(stem+'.dll');images[profile][stem]=COMMON.image(dll)
                for index,c in enumerate(hash_cases() if suite=='hash' else byte_cases()):expected.append(dict(profile=profile,side=side,suite=suite,case=index,actual=c['Expected']))
                observed=read(directory/'heap'/(profile+'-'+stem+'.json'))
                require(observed['SHA256'].lower()==sha(dll) and observed['Runtime']=='10.0.10','Actual observed image/runtime')
                require(observed['PID'] not in pids,'Independent heap process');pids.add(observed['PID'])
                cases=[c for c in heap_cases() if (c['Export']=='read_byte')==(suite=='bytes')]
                require(read(directory/(suite+'-heap-cases.json'))==cases and len(observed['Rows'])==len(cases),'Exact heap inputs')
                for index,(row,c) in enumerate(zip(observed['Rows'],cases)):
                    require((row['Case'],row['Input'],row['Heap']['Output'])==(index,c,c['Expected']),'Actual heap output')
                    for key,value in heap_model(side,c).items():require(row['Heap'][key]==value,'Actual heap '+str((profile,stem,index,key)))
                    calibration=heap_model('after',dict(Export='read_byte',First=(17<<3)|3,Second=-1));calibration.update(Allocations=1,Frees=1,TotalRequestedBytes=17,PeakLiveRequestedBytes=17,PeakLiveBlocks=1)
                    for key,value in calibration.items():require(row['Calibration'][key]==value,'Positive IAT calibration '+key)
                    require(row['Calibration']['AllocationHistogram']=={'17/0':1},'Calibration allocation flags')
                    histogram=Counter()
                    for key,count in row['Heap']['AllocationHistogram'].items():histogram[int(key.split('/')[0])]+=count
                    require(sum(histogram.values())==row['Heap']['Allocations'] and sum(k*v for k,v in histogram.items())==row['Heap']['TotalRequestedBytes'],'Actual allocation histogram')
                    require(row['Heap']['PeakLiveHeapBytes']>=row['Heap']['PeakLiveRequestedBytes'],'Actual allocator extent')
                    observations+=1
    require(read(directory/'outputs.json')==expected,'Every complete byte/length and hash result')
    commands=[json.loads(line) for line in (directory/'commands.jsonl').read_text().splitlines()]
    require(len(commands)==52 and all(c['exit_code']==0 for c in commands),'Every native preparation command completed')
    return dict(primary='Rust',full_acceptance=False,complete_byte_values=6*len(byte_cases()),hash_values=6*len(hash_cases()),
        calibrated_heap_observations=observations,heap_processes=len(pids),images=images)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);sub=parser.add_subparsers(dest='action',required=True)
    p=sub.add_parser('prepare')
    for n in ['before','after','dumpbin','directory']:p.add_argument('--'+n,type=Path,required=True)
    p=sub.add_parser('verify');p.add_argument('directory',type=Path);args=parser.parse_args()
    if args.action=='prepare':prepare(args.before.resolve(),args.after.resolve(),args.dumpbin.resolve(),args.directory.resolve())
    else:print(json.dumps(verify(args.directory.resolve()),ensure_ascii=False,indent=2))
