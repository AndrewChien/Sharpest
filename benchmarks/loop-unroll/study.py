"""Controlled LLVM unroll diagnostics; never changes the production compiler."""
from pathlib import Path
from collections import Counter
import argparse,ctypes,hashlib,importlib.util,json,os,shutil,subprocess,sys
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[2]


def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m


LITERAL=load('unroll_literal',ROOT/'benchmarks/string-literal-concat/recheck.py')
TIMING=load('unroll_timing',ROOT/'benchmarks/string-literal-concat/timing/measure.py')
ARMS={'default':[], 'eight':['-unroll-count=8'],
      'prolog':['-unroll-runtime-epilog=false'],
      'eight-prolog':['-unroll-count=8','-unroll-runtime-epilog=false']}
EXPORTS=['read_byte=LiteralConcatKernels.ReadByte','literal=LiteralConcatKernels.Literal','dynamic=LiteralConcatKernels.Dynamic']


def require(ok,msg):
    if not ok:raise ValueError(msg)


def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))


def save(path,value):
    with path.open('x',encoding='utf-8') as f:json.dump(value,f,ensure_ascii=False,indent=2);f.write('\n')


def files(path):return {p.relative_to(path).as_posix():sha(p) for p in sorted(path.rglob('*')) if p.is_file()}


def run(directory,args,name):LITERAL.command(directory,args,name)


def prepare(cli,driver,dumpbin,directory):
    for key in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']:
        require(not os.environ.get(key),'Default target and passes required: '+key)
    directory.mkdir(parents=True,exist_ok=False)
    # Freeze every experiment arm, input and decision rule before building or timing.
    plan=dict(arms=ARMS,primary='Rust',cases=LITERAL.cases(),timing_policy=TIMING.policy(),
        selection='One batch per non-default arm against the same default/Rust. Preserve all failures. Diagnostic options only; no production adoption in this study.',
        caveat='Options affect all loops, not just literal hashing. This is a mechanism study, not an isolated single-instruction or cross-host causal proof.',
        compiler=files(cli.parent),driver=files(driver.parent),dumpbin_sha256=sha(dumpbin))
    save(directory/'plan.json',plan)
    shutil.copytree(cli.parent,directory/'cli');shutil.copytree(driver.parent,directory/'driver')
    sources=['benchmarks/loop-unroll/study.py','benchmarks/loop-unroll/driver/Program.cs',
        'benchmarks/loop-unroll/driver/Driver.csproj','benchmarks/loop-unroll/driver/packages.lock.json',
        'benchmarks/string-literal-concat/Kernels.sp','benchmarks/string-literal-concat/main.rs',
        'benchmarks/string-literal-concat/recheck.py','benchmarks/string-literal-concat/timing/main.rs',
        'benchmarks/string-literal-concat/timing/measure.py','benchmarks/string-literal-concat/heap-host/Program.cs',
        'benchmarks/string-literal-concat/heap-host/Host.csproj','benchmarks/string-literal-concat/heap-host/packages.lock.json',
        'benchmarks/retained-objects/host/HeapObservation.cs','benchmarks/interface-borrows/timing/measure.py',
        'eng/analyze-fastenshtein-costs.py','Directory.Build.props','global.json']
    for name in sources:
        target=directory/'source'/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(ROOT/name,target)
    save(directory/'source-sha256.json',files(directory/'source'))
    save(directory/'cases.json',LITERAL.cases())
    save(directory/'heap-model.json',[LITERAL.heap_model('after',c) for c in LITERAL.cases()])
    run(directory,['rustc','--version','--verbose'],'rustc.txt')
    run(directory,['dotnet','--info'],'dotnet.txt')
    run(directory,['dotnet','build',ROOT/'benchmarks/string-literal-concat/heap-host/Host.csproj','-c','Release',
        '-p:RestoreLockedMode=true','-o',directory/'heap-host'],'heap-build.log')
    run(directory,['rustc',ROOT/'benchmarks/string-literal-concat/timing/main.rs','--edition=2024',
        '-C','opt-level=2','-C','panic=abort','-C','target-cpu=x86-64',
        f'--emit=link={directory/"host.exe"},llvm-ir={directory/"host.ll"},asm={directory/"host.s"},obj={directory/"host.obj"}'],'host-build.log')
    outputs=[]
    for profile,level in [('dev',0),('release',2)]:
        (directory/profile).mkdir()
        for arm,options in ARMS.items():
            args=['dotnet',directory/'driver'/driver.name,directory/'cli'/cli.name,*options,'--',
                'build-library',ROOT/'benchmarks/string-literal-concat/Kernels.sp','--profile',profile,
                '-o',directory/profile/(arm+'.dll')]
            for export in EXPORTS:args+=['--export',export]
            run(directory,args,profile+'/'+arm+'.log')
        dll=directory/profile/'rust.dll'
        run(directory,['rustc',ROOT/'benchmarks/string-literal-concat/main.rs','--edition=2024','--crate-type=cdylib',
            '--crate-name=rust','-C','opt-level='+str(level),'-C','panic=abort','-C','codegen-units=1',
            '-C','target-cpu=x86-64',f'--emit=link={dll},llvm-ir={dll.with_suffix(".ll")},asm={dll.with_suffix(".s")}'],profile+'/rust.log')
        for arm in [*ARMS,'rust']:
            dll=directory/profile/(arm+'.dll');lib=ctypes.CDLL(str(dll))
            for index,case in enumerate(LITERAL.cases()):
                fn=getattr(lib,case['Export']);fn.argtypes=[ctypes.c_int32,ctypes.c_int32];fn.restype=ctypes.c_int32
                actual=fn(case['First'],case['Second']);outputs.append(dict(profile=profile,arm=arm,case=index,actual=actual))
                require(actual==case['Expected'],'Complete native value '+str(outputs[-1]))
            run(directory,['dotnet',directory/'heap-host/Host.dll',dll,directory/'cases.json'],'heap/'+profile+'-'+arm+'.json')
            run(directory,[dumpbin,'/disasm',dll],profile+'/'+arm+'.disasm.txt')
            run(directory,[dumpbin,'/headers','/exports','/pdata',dll],profile+'/'+arm+'.pe.txt')
    save(directory/'outputs.json',outputs)
    require(files(cli.parent)==plan['compiler'] and files(driver.parent)==plan['driver'],'Actual build inputs unchanged')
    save(directory/'manifest.json',files(directory))


def verify(directory):
    manifest=read(directory/'manifest.json');actual=files(directory);actual.pop('manifest.json',None)
    require(actual==manifest,'Exact prepared file inventory and hashes')
    plan=read(directory/'plan.json')
    require(plan['arms']==ARMS and plan['cases']==LITERAL.cases() and plan['timing_policy']==TIMING.policy(),'Fixed arms, inputs and policy')
    require(files(directory/'source')==read(directory/'source-sha256.json'),'Actually used source inventory')
    for name,digest in read(directory/'source-sha256.json').items():require(sha(ROOT/name)==digest,'Replaying the actual source '+name)
    require(files(directory/'cli')==plan['compiler'] and files(directory/'driver')==plan['driver'],'Complete actual build tools')
    require(read(directory/'cases.json')==LITERAL.cases(),'Complete values')
    model=[LITERAL.heap_model('after',c) for c in LITERAL.cases()]
    require(read(directory/'heap-model.json')==model,'All arms have the same resource contract')
    expected=[];images={};observations=0;pids=[]
    for profile in ['dev','release']:
        images[profile]={}
        for arm in [*ARMS,'rust']:
            dll=directory/profile/(arm+'.dll');images[profile][arm]=LITERAL.image(dll)
            for index,c in enumerate(LITERAL.cases()):expected.append(dict(profile=profile,arm=arm,case=index,actual=c['Expected']))
            heap=read(directory/'heap'/(profile+'-'+arm+'.json'))
            require(heap['SHA256'].lower()==sha(dll) and heap['Runtime']=='10.0.10','Actually observed DLL and heap runtime')
            pids.append(heap['PID']);rows=heap['Rows'];require(len(rows)==len(model),'Complete actual heap cases')
            for index,(row,predicted) in enumerate(zip(rows,model)):
                require(row['Case']==index and row['Input']==LITERAL.cases()[index] and row['Heap']['Output']==LITERAL.cases()[index]['Expected'],'Heap result and identity')
                for key in predicted:
                    calibrated=dict(Allocations=1,Frees=1,TotalRequestedBytes=17,PeakLiveRequestedBytes=17,PeakLiveBlocks=1).get(key,0)
                    require(row['Calibration'][key]==calibrated,'Positive calibration '+key)
                require(row['Calibration']['AllocationHistogram']=={'17/0':1},'Actual calibration hook')
                for key,value in predicted.items():require(row['Heap'][key]==value,'Actual heap '+profile+'/'+arm+'/'+str(index)+'/'+key)
                histogram=Counter()
                for key,count in row['Heap']['AllocationHistogram'].items():histogram[int(key.split('/')[0])]+=count
                require(sum(histogram.values())==predicted['Allocations'] and sum(size*count for size,count in histogram.items())==predicted['TotalRequestedBytes'],'Actual request histogram')
                require(row['Heap']['PeakLiveHeapBytes']>=row['Heap']['PeakLiveRequestedBytes'],'Allocator extent lower bound')
                observations+=1
        if profile=='dev':require(len({v['text_sha256'] for k,v in images[profile].items() if k!='rust'})==1,'LLVM options have no effect at O0')
    require(read(directory/'outputs.json')==expected,'Every actual complete byte, length and hash result')
    require(len(set(pids))==10,'Ten independent calibrated heap processes')
    commands=[json.loads(line) for line in (directory/'commands.jsonl').read_text(encoding='utf-8').splitlines()]
    require(len(commands)==44 and all(c['exit_code']==0 for c in commands),'Every prepared build/heap/disassembly completed')
    return dict(actual_outputs=len(expected),calibrated_heap_observations=observations,images=images,production_changes=[])


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);sub=parser.add_subparsers(dest='command',required=True)
    p=sub.add_parser('prepare')
    for name in ['cli','driver','dumpbin','directory']:p.add_argument('--'+name,type=Path,required=True)
    p=sub.add_parser('verify');p.add_argument('directory',type=Path)
    args=parser.parse_args();folder=args.directory.resolve()
    if args.command=='prepare':prepare(args.cli.resolve(),args.driver.resolve(),args.dumpbin.resolve(),folder)
    else:print(json.dumps(verify(folder),ensure_ascii=False,indent=2))
