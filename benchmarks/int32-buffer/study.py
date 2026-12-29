"""Int32 external buffers vs Rust: prepare <cli.dll> <new-dir>; verify <dir>.

Complete source/output/guard states, ordered copyout, calibrated module heap,
and actual code. No timing, whole-process memory or GC acceptance.
"""
import argparse,ctypes,importlib.util,json,os,re,shutil,struct,subprocess,sys
from pathlib import Path
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[2]

def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module

def require(ok,message):
    if not ok:raise ValueError(message)

def i32(value):return (value+2**31)%2**32-2**31

def matrix():
    lengths=list(range(34))+[63,64,65,127,128,129,255,256,257,4096,4097]
    rows=[(n,c,s,0) for n in lengths for c in sorted({max(0,n-1),n,n+3}) for s in [-2**31,-7,0,2**31-1]]
    return rows+[(n,c,s,a) for n in [0,1,17] for c in sorted({max(0,n-1),n,n+3}) for s in [-2**31,-7,0,2**31-1] for a in [1,2,3,4]]

def initial(n,capacity,seed,alias):
    source=[0x5A5A5A5A]*4+[i32((i+1)*0x3F123457+seed) for i in range(n)]+[0x5A5A5A5A]*4
    return source,[i32(0xA5A5A5A5)]*(capacity+8)

def expected(case):
    n,capacity,seed,alias=case;source,target=initial(*case);success=capacity>=n;checksum=seed
    if success:
        for i in range(n):target[i+4]=i32(source[i+4]*33+seed+i);checksum=i32(checksum+target[i+4])
    written=n if success else 0;first=written;second=checksum
    if alias==1:first=checksum
    if alias in [2,4]:source[4]=written
    if alias==3:target[4]=written
    if alias==4:target[4]=checksum
    return [int(success),first,second,*source,*target]

def observed(function,case):
    n,capacity,seed,alias=case;a,b=initial(*case)
    source=(ctypes.c_int32*len(a))(*a);target=(ctypes.c_int32*len(b))(*b);out=(ctypes.c_int32*2)(67,68)
    p=ctypes.addressof(source)+16;q=ctypes.addressof(target)+16;first=ctypes.addressof(out);second=first+4
    require(p%4==q%4==0,'Aligned caller storage')
    if alias==1:second=first
    if alias in [2,4]:first=p
    if alias==3:first=q
    if alias==4:second=q
    status=function(p if n else None,n,q if capacity else None,capacity,seed,first,second)
    return [status,ctypes.c_int32.from_address(first).value,ctypes.c_int32.from_address(second).value,*source,*target]

def fresh(path):
    dll=ctypes.CDLL(str(path));function=dll.transform
    function.argtypes=[ctypes.c_void_p,ctypes.c_int32,ctypes.c_void_p,ctypes.c_int32,ctypes.c_int32,ctypes.c_void_p,ctypes.c_void_p];function.restype=ctypes.c_int32
    try:return [observed(function,c) for c in matrix()]
    finally:require(ctypes.windll.kernel32.FreeLibrary(ctypes.c_void_p(dll._handle))!=0,'Release module')

def policy():
    return dict(primary='Rust',timed=False,performance_acceptance=False,
        scope='Full external int32 states and module-local HeapAlloc/HeapFree/HeapReAlloc IAT requests; excludes host allocations, stack, process memory, GC and build-time acceptance.')

def check_heap(row,result,calibration=False):
    require(row['Output']==result,'Recorded complete return')
    wanted=1 if calibration else 0;amount=17 if calibration else 0
    for key,value in [('Allocations',wanted),('Frees',wanted),('Reallocations',0),('TotalRequestedBytes',amount),('TotalResizeRequestedBytes',0),('PeakLiveRequestedBytes',amount),('PeakLiveBlocks',wanted),('RemainingBlocks',0),('RemainingRequestedBytes',0)]:
        require(row[key]==value,'Actual module heap '+key)
    require(row['AllocationHistogram']==({'17/0':1} if calibration else {}),'Actual allocation flags/size')
    require(row['PeakLiveHeapBytes']>=amount if calibration else row['PeakLiveHeapBytes']==0,'Actual HeapSize extent')

def build_contract(folder,helper):
    versions=helper.read(folder/'versions.json');recorded=Path(versions['recorded_directory']);reports=[]
    for level,profile in [(0,'dev'),(2,'release')]:
        sharp=helper.read(folder/f'sharpest-o{level}.log.command.json');rust=helper.read(folder/f'rust_o{level}.log.command.json')
        expected=['dotnet',versions['cli'],'build-library',str(recorded/'source/Api.sp'),str(recorded/'source/HeapControl.sp'),'--export','transform=Sharpest.Numerics.Native.Api.Transform','--export','heap_control=HeapControl.Run','--profile',profile,'-o',str(recorded/f'sharpest-o{level}.dll')]
        require(sharp['command']==expected and sharp['overrides']=={'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':helper.FEATURES},'Actual Sharpest build target')
        expected=['rustc',str(recorded/'source/reference.rs'),'--edition=2024','--crate-type=cdylib','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+helper.RUST_FEATURES,'-C','save-temps','--emit=link,obj,llvm-ir,asm','--crate-name',f'rust_o{level}','--out-dir',str(recorded)]
        require(rust['command']==expected and rust['overrides']=={},'Actual Rust build target')
        for build in [sharp,rust]:require(build['pid']>0 and build['exit_code']==0 and build['started_utc']<build['completed_utc'],'Actual completed build')
        before=list(folder.glob(f'rust_o{level}.*-cgu.0.rcgu.no-opt.bc'));require(len(before)==1,'Single same-build Rust CGU')
        prefix=before[0].name.removesuffix('.no-opt.bc');after=folder/(prefix+'.bc')
        for path in [before[0],after]:require(path.read_bytes().startswith(b'BC\xc0\xde') and path.stat().st_size>100,'Actual LLVM bitcode')
        for suffix in ['.ll','.o','.s']:require((folder/(prefix+suffix)).read_bytes()==(folder/f'rust_o{level}{suffix}').read_bytes(),'Same CGU optimized output')
        helper.ir_features((folder/f'rust_o{level}.ll').read_text(encoding='utf-8'))
        reports.append(dict(level=level,preoptimization_sha256=helper.sha(before[0]),optimized_sha256=helper.sha(after)))
    return reports

def prepare(cli,folder):
    require(os.name=='nt' and struct.calcsize('P')==8,'Windows x64')
    require(not any(os.environ.get(n) for n in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']),'No external target overrides')
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    files={'Api.sp':ROOT/'examples/int32-buffer/Api.sp','HeapControl.sp':Path(__file__).with_name('HeapControl.sp'),
        'reference.rs':Path(__file__).with_name('reference.rs'),'study.py':Path(__file__),
        'export-helper.py':ROOT/'benchmarks/writable-exports/study.py','verify-helper.py':ROOT/'benchmarks/instance-generic-methods/verify.py',
        'Program.cs':Path(__file__).with_name('Program.cs'),'Host.csproj':Path(__file__).with_name('Host.csproj'),
        'packages.lock.json':Path(__file__).with_name('packages.lock.json'),'HeapObservation.cs':ROOT/'benchmarks/retained-objects/host/HeapObservation.cs',
        'NativeLlvm.cs':ROOT/'src/Sharpest.Compiler/NativeLlvm.cs'}
    for name,path in files.items():shutil.copy2(path,source/name)
    helper=load('export_helper',source/'export-helper.py');helper.ROOT=ROOT;save=helper.save
    shutil.copytree(cli.parent,folder/'compiler');cli=folder/'compiler'/cli.name
    save(folder/'policy.json',policy());save(folder/'cases.json',matrix())
    save(folder/'versions.json',dict(rust=subprocess.check_output(['rustc','-vV'],encoding='utf-8',errors='replace'),dotnet=subprocess.check_output(['dotnet','--info'],encoding='utf-8',errors='replace'),recorded_directory=str(folder),cli=str(cli)))
    command=lambda args,name,overrides=None:helper.command(folder,args,name,overrides)
    command(['dotnet','restore','benchmarks/int32-buffer/Host.csproj','--locked-mode'],'host-restore.log')
    command(['dotnet','build','benchmarks/int32-buffer/Host.csproj','-c','Release','--no-restore'],'host-build.log')
    shutil.copytree(ROOT/'benchmarks/int32-buffer/bin/Release/net10.0',folder/'host')
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],encoding='utf-8',errors='replace').strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))));dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    save(folder/'dumper.json',dict(path=str(dumpbin),sha256=helper.sha(dumpbin)))
    (folder/'inputs.bin').write_bytes(struct.pack('<i',len(matrix()))+b''.join(struct.pack('<iiii',*c) for c in matrix()))
    for level,profile in [(0,'dev'),(2,'release')]:
        name=f'sharpest-o{level}'
        command(['dotnet',cli,'build-library',source/'Api.sp',source/'HeapControl.sp','--export','transform=Sharpest.Numerics.Native.Api.Transform','--export','heap_control=HeapControl.Run','--profile',profile,'-o',folder/(name+'.dll')],name+'.log',{'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':helper.FEATURES})
        command(['rustc',source/'reference.rs','--edition=2024','--crate-type=cdylib','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+helper.RUST_FEATURES,'-C','save-temps','--emit=link,obj,llvm-ir,asm','--crate-name',f'rust_o{level}','--out-dir',folder],f'rust_o{level}.log')
    save(folder/'build-contract.json',build_contract(folder,helper))
    for name in ['sharpest-o0','rust_o0','sharpest-o2','rust_o2']:
        command(['dotnet',folder/'host/Host.dll',folder/(name+'.dll'),folder/'inputs.bin',folder/(name+'-outputs.bin')],name+'-heap.json')
        helper.save(folder/(name+'-fresh.json'),fresh(folder/(name+'.dll')))
        command([dumpbin,'/disasm',folder/(name+('.obj' if name.startswith('sharpest') else '.o'))],name+'-disasm.txt')
        command([dumpbin,'/imports',folder/(name+'.dll')],name+'-imports.txt')
    save(folder/'manifest.json',{p.relative_to(folder).as_posix():helper.sha(p) for p in sorted(folder.rglob('*')) if p.is_file()})

def verify(folder):
    helper=load('export_helper',folder/'source/export-helper.py');base=load('verify_helper',folder/'source/verify-helper.py');read=helper.read
    inventory=read(folder/'manifest.json')
    require(set(inventory)=={p.relative_to(folder).as_posix() for p in folder.rglob('*') if p.is_file() and p!=folder/'manifest.json'},'Exact frozen inventory')
    for name,digest in inventory.items():require(helper.sha(folder/name)==digest,'Frozen bytes '+name)
    require(helper.sha(Path(__file__))==helper.sha(folder/'source/study.py'),'Exact verifier source')
    require(read(folder/'policy.json')==policy() and read(folder/'cases.json')==[list(c) for c in matrix()],'Fixed policy and complete cases')
    require((folder/'inputs.bin').read_bytes()==struct.pack('<i',len(matrix()))+b''.join(struct.pack('<iiii',*c) for c in matrix()),'Full raw inputs')
    require(read(folder/'build-contract.json')==build_contract(folder,helper),'Same-build target and IR contract')
    wanted=[expected(c) for c in matrix()];packed=b''.join(struct.pack('<'+'i'*len(row),*row) for row in wanted);reports=[]
    for name in ['sharpest-o0','rust_o0','sharpest-o2','rust_o2']:
        require((folder/(name+'-outputs.bin')).read_bytes()==packed,'Full recorded source/output/guards/copyout '+name)
        require(read(folder/(name+'-fresh.json'))==wanted and fresh(folder/(name+'.dll'))==wanted,'Full fresh states '+name)
        report=read(folder/(name+'-heap.json'))
        require(report['PrimaryBaseline']=='Rust' and report['Runtime']=='10.0.10' and report['LibrarySha256']==helper.sha(folder/(name+'.dll')),'Actual library/runtime identity')
        require(report['Cases']==len(matrix()) and len(report['Rows'])==len(matrix()),'Full heap observation count')
        check_heap(report['Calibration'],0,True)
        require([report['Calibration'][k] for k in ['Export','Count','Seed']]==['iat-control',17,0],'Actual positive control identity')
        for index,(row,case) in enumerate(zip(report['Rows'],matrix())):
            n,c,s,a=case;require([row[k] for k in ['Index','Length','Capacity','Seed','Alias']]==[index,n,c,s,a],'Actual task identity')
            require([row['Heap'][k] for k in ['Export','Count','Seed']]==['transform',n,s],'Actual heap task identity')
            check_heap(row['Heap'],int(c>=n))
        launch=read(folder/(name+'-heap.json.command.json'));recorded=Path(read(folder/'versions.json')['recorded_directory'])
        require(launch['command']==list(map(str,['dotnet',recorded/'host/Host.dll',recorded/(name+'.dll'),recorded/'inputs.bin',recorded/(name+'-outputs.bin')])) and launch['overrides']=={} and launch['exit_code']==0 and launch['pid']>0,'Actual resource launch')
        sharp=name.startswith('sharpest');ir=(folder/(name+('.codegen.ll' if sharp else '.ll'))).read_text(encoding='utf-8-sig')
        if not sharp:helper.ir_features(ir)
        functions=base.coff_functions(folder/(name+('.obj' if sharp else '.o')))
        symbol='sharpest_export_transform' if sharp else 'transform';require(symbol in functions,'Actual export symbol')
        require((folder/(name+'-disasm.txt')).stat().st_size>100 and (folder/(name+'-imports.txt')).stat().st_size>100,'Actual machine code/imports')
        reports.append(dict(name=name,library_sha256=helper.sha(folder/(name+'.dll')),complete_states=len(wanted),fresh_states=len(wanted),state_i32_values=sum(map(len,wanted)),heap_observations=len(wanted)+1,transform_object_extent=len(functions[symbol])))
    return dict(**policy(),cases=len(matrix()),reports=reports)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==2,'prepare <cli.dll> <new-dir>');prepare(*paths)
    else:require(len(paths)==1,'verify <dir>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
