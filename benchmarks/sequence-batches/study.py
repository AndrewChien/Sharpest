"""Prepare/verify complete scalar and batched scan results and module heap requests."""
import argparse,datetime,hashlib,importlib.util,json,os,shutil,struct,subprocess,sys
from functools import cache
from pathlib import Path
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[2]
NAMES=['forward','reverse','countdown','span_reverse','span_countdown','control']
METHODS=['Forward','Reverse','Countdown','SpanReverse','SpanCountdown','Control']
LIMIT=64*1024*1024
LIBRARIES=['sharpest-o0','rust_o0','rust_internal_o0','sharpest-o2','rust_o2','rust_internal_o2']


def require(ok,message):
    if not ok:raise ValueError(message)

def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def save(path,value):
    with path.open('x',encoding='utf-8') as file:json.dump(value,file,ensure_ascii=False,indent=2);file.write('\n')

def inventory(folder):
    return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file() and p!=folder/'manifest.json'}

def check_inventory(folder):require(read(folder/'manifest.json')==inventory(folder),'Exact frozen inventory and bytes')
def i32(value):return (value+2**31)%2**32-2**31

def expected(name,length,seed):
    indices=range(length-1,-1,-1) if name in ['reverse','span_reverse'] else range(length)
    result=length
    for i in indices:result=i32(result*31)^((seed+i*31)&65535)
    return result

@cache
def cases():
    return [dict(name=f'{name}-{n}',export=export,length=n,seed=seed,
        calls=16777208 if n==0 else min(262144,max(256,8388608//n)),expected=expected(name,n,seed))
        for export,name in enumerate(NAMES) for n in [0,1,7,17,257,4096] for seed in [-2**31 if n%2==0 else 2**31-1]]

def bundle():
    return struct.pack('<i',36)+b''.join(struct.pack('<6i',c['export'],c['length'],c['seed'],0,c['calls'],c['expected']) for c in cases())

def policy():
    return dict(primary='Rust internal functions with inline hints; export reuse also retained',revision=2,timed=False,performance_acceptance=False,cases=36,calls=[0,1,7,64],
        paths=['scalar indirect calls','one batch call with normal optimization'],
        scope='Complete results and eight guards. Module-local IAT heap requests, not host allocations, stack or process memory. Scalar nonempty calls require one balanced allocation each; batch may legally reduce allocations, which must be disclosed. No GC or full-language acceptance.')

def command(folder,args,name,overrides=None,success=True):
    args=list(map(str,args));overrides=overrides or {};started=datetime.datetime.now(datetime.timezone.utc).isoformat()
    with (folder/name).open('xb') as log:
        process=subprocess.Popen(args,cwd=ROOT,env=dict(os.environ,**overrides),stdout=log,stderr=subprocess.STDOUT);code=process.wait()
    record=dict(command=args,overrides=overrides,pid=process.pid,exit_code=code,started_utc=started,
        completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat())
    save(folder/(name+'.command.json'),record)
    if success:require(code==0,'Command failed: '+name)
    return record

def build_args(folder,cli,level,helper):
    args=['dotnet',cli,'build-library',folder/'source/Kernels.sp',folder/'source/Batch.sp']
    for name,method in zip(NAMES,METHODS):args+=['--export',f'{name}=Api.{method}','--export',f'{name}_batch=Batch.{method}']
    return args+['--profile','dev' if level==0 else 'release','-o',folder/f'sharpest-o{level}.dll']

def rust_args(folder,level,helper,internal=False):
    return ['rustc',folder/'source/reference.rs','--edition=2024','--crate-type=cdylib',*(['--cfg','internal_kernels'] if internal else []),'-C',f'opt-level={level}',
        '-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+helper.RUST_FEATURES,
        '-C','save-temps','--emit=link,obj,llvm-ir,asm','--crate-name',f'rust_{"internal_" if internal else ""}o{level}','--out-dir',folder]

def internal_source(original):
    for name in NAMES:
        header=f'#[unsafe(no_mangle)]\npub extern "C" fn {name}('
        require(original.count(header)==1,'Single original Rust export header '+name)
        original=original.replace(header,f'#[inline]\npub fn {name}(')
    return original

def build_contract(folder):
    helper=load('export_helper',folder/'source/export-helper.py');versions=read(folder/'versions.json');recorded=Path(versions['recorded_directory']);reports=[]
    require((folder/'source/internal-kernels.rs').read_text(encoding='utf-8')==internal_source((folder/'source/kernels.rs').read_text(encoding='utf-8')),'Only Rust function boundary and inline hints change')
    for level in [0,2]:
        for name,args,env in [(f'sharpest-o{level}',build_args(recorded,versions['cli'],level,helper),{'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':helper.FEATURES}),
                (f'rust_o{level}',rust_args(recorded,level,helper),{}),
                (f'rust_internal_o{level}',rust_args(recorded,level,helper,True),{})]:
            launch=read(folder/(name+'.log.command.json'))
            require(launch['command']==list(map(str,args)) and launch['overrides']==env,'Explicit actual compilation command')
            require(launch['pid']>0 and launch['exit_code']==0 and launch['started_utc']<launch['completed_utc'],'Actual completed build')
        for internal in [False,True]:
            name=f'rust_{"internal_" if internal else ""}o{level}'
            before=list(folder.glob(name+'.*-cgu.0.rcgu.no-opt.bc'));require(len(before)==1,'One same-build Rust CGU')
            prefix=before[0].name.removesuffix('.no-opt.bc');after=folder/(prefix+'.bc')
            for path in [before[0],after]:require(path.read_bytes().startswith(b'BC\xc0\xde') and path.stat().st_size>100,'LLVM bitcode')
            for suffix in ['.ll','.o','.s']:require((folder/(prefix+suffix)).read_bytes()==(folder/(name+suffix)).read_bytes(),'Same-build optimized output')
            helper.ir_features((folder/(name+'.ll')).read_text(encoding='utf-8'))
            reports.append(dict(name=name,pre_sha256=sha(before[0]),post_sha256=sha(after)))
    return reports

def heap_check(heap,c,calls,mode,sharp):
    allocations=heap['Allocations'];n=c['length'];flags=0 if sharp else 8
    require(heap['PrimaryBaseline']=='Rust' and heap['Output']==(c['expected'] if calls else 0),'Heap return')
    require([heap[k] for k in ['Export','Count','Seed']]==[NAMES[c['export']],calls,c['seed']],'Heap task')
    require(allocations==heap['Frees'] and heap['Reallocations']==heap['TotalResizeRequestedBytes']==0,'Balanced allocation/free, no resize')
    require(heap['RemainingBlocks']==heap['RemainingRequestedBytes']==0,'No live target allocations')
    if mode==0:require(allocations==(calls if n else 0),'Scalar allocation count')
    else:require(0<=allocations<=(calls if n else 0),'Batch allocation count within source calls')
    require(heap['TotalRequestedBytes']==allocations*n*2 and heap['AllocationHistogram']==({f'{n*2}/{flags}':allocations} if allocations else {}),'Actual request size/flags')
    require(heap['PeakLiveBlocks']==int(allocations>0) and heap['PeakLiveRequestedBytes']==(n*2 if allocations else 0),'At most one live array')
    require(heap['PeakLiveHeapBytes']>=heap['PeakLiveRequestedBytes'] if allocations else heap['PeakLiveHeapBytes']==0,'Actual heap extent')

def verify_results(folder,names=LIBRARIES):
    reports=[];recorded=Path(read(folder/'versions.json')['recorded_directory'])
    for name in names:
        report=read(folder/(name+'-heap.json'));require(report['Runtime']=='10.0.10' and report['LibrarySha256']==sha(folder/(name+'.dll')),'Actual runtime/DLL identity')
        control=report['Calibration']
        require([control[k] for k in ['Export','Count','Seed','Output','Allocations','Frees','TotalRequestedBytes','PeakLiveRequestedBytes','PeakLiveBlocks']]==['iat-control',17,0,0,1,1,17,17,1],'Actual 17B IAT positive control')
        require(all(control[k]==0 for k in ['Reallocations','TotalResizeRequestedBytes','RemainingBlocks','RemainingRequestedBytes']) and control['AllocationHistogram']=={'17/0':1} and control['PeakLiveHeapBytes']>=17,'Balanced positive control')
        require(len(report['Rows'])==36*8,'All resource observations');actual=(folder/(name+'-outputs.bin')).read_bytes();wanted=bytearray();batch=[]
        for row,(index,c,calls,mode) in zip(report['Rows'],[(i,c,k,m) for i,c in enumerate(cases()) for k in [0,1,7,64] for m in [0,1]]):
            require([row[k] for k in ['Index','Calls','Mode']]==[index,calls,mode],'Resource row identity')
            heap_check(row['Heap'],c,calls,mode,name.startswith('sharpest'))
            wanted+=struct.pack('<3i',index,calls,mode)+struct.pack('<'+'i'*(calls+8),*([0x5A5A5A5A]*4+[c['expected']]*calls+[0x5A5A5A5A]*4))
            if mode==1 and calls==64:batch.append(dict(name=c['name'],allocations=row['Heap']['Allocations'],requested=row['Heap']['TotalRequestedBytes'],peak=row['Heap']['PeakLiveRequestedBytes']))
        require(actual==wanted,'Every complete actual output and both guards '+name)
        launch=read(folder/(name+'-heap.json.command.json'))
        require(launch['command']==list(map(str,['dotnet',recorded/'host/Host.dll',recorded/(name+'.dll'),recorded/'inputs.bin',recorded/(name+'-outputs.bin')])) and launch['exit_code']==0 and launch['pid']>0,'Actual heap launch')
        reports.append(dict(name=name,observations=len(report['Rows']),logical_results=36*2*(1+7+64),output_sha256=sha(folder/(name+'-outputs.bin')),batch_64=batch))
    return reports

def prepare(cli,folder):
    require(os.name=='nt' and struct.calcsize('P')==8,'Windows x64')
    require(cli.is_file(),'Existing Sharpest CLI assembly required')
    require(not any(os.environ.get(k) for k in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']),'No external target/pass overrides')
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir();here=Path(__file__).parent
    files={n:here/n for n in ['Batch.sp','reference.rs','HeapHost.cs','Host.csproj','packages.lock.json','native-host.rs','study.py','timing.py','test_protocol.py','README.md']}
    files.update({'Kernels.sp':ROOT/'benchmarks/sequence-loop-bounds/Kernels.sp','kernels.rs':ROOT/'benchmarks/sequence-loop-bounds/reference.rs',
        'export-helper.py':ROOT/'benchmarks/writable-exports/study.py','image-helper.py':ROOT/'benchmarks/writable-exports/hot_timing.py',
        'HeapObservation.cs':ROOT/'benchmarks/retained-objects/host/HeapObservation.cs','Directory.Build.props':ROOT/'Directory.Build.props','global.json':ROOT/'global.json'})
    for name,path in files.items():shutil.copy2(path,source/name)
    (source/'internal-kernels.rs').write_text(internal_source((source/'kernels.rs').read_text(encoding='utf-8')),encoding='utf-8',newline='\n')
    tracked=subprocess.check_output(['git','ls-files','src'],cwd=ROOT,encoding='utf-8').splitlines()
    for name in tracked:
        path=source/'compiler-source'/name;path.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(ROOT/name,path)
    shutil.copytree(cli.parent,folder/'compiler');cli=folder/'compiler'/cli.name
    save(folder/'policy.json',policy());save(folder/'cases.json',cases());(folder/'inputs.bin').write_bytes(bundle())
    save(folder/'versions.json',dict(recorded_directory=str(folder),cli=str(cli),git_head=subprocess.check_output(['git','rev-parse','HEAD'],cwd=ROOT,encoding='utf-8').strip(),
        rust=subprocess.check_output(['rustc','-vV'],encoding='utf-8',errors='replace'),dotnet=subprocess.check_output(['dotnet','--info'],encoding='utf-8',errors='replace')))
    command(folder,['dotnet','restore','benchmarks/sequence-batches/Host.csproj','--locked-mode'],'host-restore.log')
    command(folder,['dotnet','build','benchmarks/sequence-batches/Host.csproj','-c','Release','--no-restore'],'host-build.log')
    shutil.copytree(here/'bin/Release/net10.0',folder/'host')
    helper=load('export_helper',source/'export-helper.py')
    for level in [0,2]:
        command(folder,build_args(folder,cli,level,helper),f'sharpest-o{level}.log',{'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':helper.FEATURES})
        command(folder,rust_args(folder,level,helper),f'rust_o{level}.log')
        command(folder,rust_args(folder,level,helper,True),f'rust_internal_o{level}.log')
    command(folder,['rustc',source/'native-host.rs','--edition=2024','-C','opt-level=2','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','--emit=link,asm','--crate-name','scan_host','-o',folder/'native-host.exe'],'native-host-build.log')
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],encoding='utf-8').strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))));dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    save(folder/'dumper.json',dict(path=str(dumpbin),sha256=sha(dumpbin)))
    for name in LIBRARIES:
        command(folder,['dotnet',folder/'host/Host.dll',folder/(name+'.dll'),folder/'inputs.bin',folder/(name+'-outputs.bin')],name+'-heap.json')
        command(folder,[dumpbin,'/nologo','/disasm','/symbols',folder/(name+('.obj' if name.startswith('sharpest') else '.o'))],name+'-object.txt')
        command(folder,[dumpbin,'/nologo','/disasm','/imports','/headers',folder/(name+'.dll')],name+'-image.txt')
    save(folder/'build-contract.json',build_contract(folder));save(folder/'results.json',verify_results(folder))
    save(folder/'manifest.json',inventory(folder))

def verify(folder):
    check_inventory(folder);require(sha(Path(__file__))==sha(folder/'source/study.py'),'Exact study verifier')
    require(read(folder/'policy.json')==policy() and read(folder/'cases.json')==cases() and (folder/'inputs.bin').read_bytes()==bundle(),'Fixed full inputs and policy')
    require(read(folder/'build-contract.json')==build_contract(folder),'Actual target/same-build Rust IR contract')
    reports=verify_results(folder);require(read(folder/'results.json')==reports,'Recomputed full results/resources')
    return dict(policy=policy(),reports=reports,files=len(read(folder/'manifest.json')),manifest_sha256=sha(folder/'manifest.json'))

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==2,'prepare <cli.dll> <new-dir>');prepare(*paths)
    else:require(len(paths)==1,'verify <dir>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
