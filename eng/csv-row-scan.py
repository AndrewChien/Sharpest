"""Collect actual CsvRow complete-call costs against Rust, current reader API and pre-EOF history."""
from pathlib import Path
from datetime import datetime,timezone
import argparse,ctypes,gzip,hashlib,json,runpy,shutil,subprocess,sys,time
sys.dont_write_bytecode=True
CORPUS=runpy.run_path(str(Path(__file__).with_name('csv-scan-corpus.py')))
PREVIOUS=Path('benchmarks/results/2026-12-26-csv-row-win-x64-accepted')
HISTORY=Path('benchmarks/results/2026-12-26-csv-scan-costs-measured-win-x64')
MODULES=[str(Path('modules/TinyCsvParser')/(n+'.sp')) for n in ['CsvMappingError','CsvFieldRange','CsvOptions','CsvTokenizer','CsvBufferReader','CsvRow']]
LIB='lib/Sharpest.Text/Utf16String.sp'

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest().upper()
def save(p,v):p.parent.mkdir(parents=True,exist_ok=True);p.write_text(json.dumps(v,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
def raw(p):return p.read_bytes() if p.exists() else gzip.decompress(p.with_suffix(p.suffix+'.gz').read_bytes())
def encode(cases):
    result=bytearray(len(cases).to_bytes(4,'little',signed=True))
    import struct
    for c in cases:result+=struct.pack('<i',len(c['Input']))+struct.pack('<'+'H'*len(c['Input']),*c['Input'])+struct.pack('<11i',*c['Arguments'],c['Calls'],c['Expected'])
    return result
def command(root,args,name):
    p=root/name;p.parent.mkdir(parents=True,exist_ok=True);start=datetime.now(timezone.utc).isoformat();tick=time.perf_counter_ns()
    with p.open('xb') as log:process=subprocess.Popen(list(map(str,args)),stdout=log,stderr=subprocess.STDOUT);code=process.wait()
    elapsed=time.perf_counter_ns()-tick
    entries=json.loads((root/'commands.json').read_text(encoding='utf-8')) if (root/'commands.json').exists() else []
    entries.append(dict(Arguments=list(map(str,args)),Log=name,PID=process.pid,ExitCode=code,StartedAt=start,CompletedAt=datetime.now(timezone.utc).isoformat(),WallNs=elapsed))
    save(root/'commands.json',entries);print(name,code,flush=True)
    if code:raise RuntimeError('Failed batch preserved: '+name)
    return entries[-1]
def build(root,profile,side,output=None,log=None):
    directory=root/f'native/{profile}';directory.mkdir(parents=True,exist_ok=True)
    target=output or directory/(side+'.dll')
    if side=='rust':
        args=['rustc','benchmarks/csv-row-scan/main.rs','--edition=2024','--crate-type=cdylib','--crate-name','rust',
            '--target=x86_64-pc-windows-msvc','-C','opt-level='+('2' if profile=='release' else '0'),'-C','panic=abort',
            '-C','target-cpu=x86-64','-C','codegen-units=1','--emit=link='+str(target)+',llvm-ir='+str(target.with_suffix('.ll'))+',asm='+str(target.with_suffix('.s'))]
    else:
        modules=MODULES if side=='sharpest' else [n for n in MODULES if not n.endswith('/CsvRow.sp')]+['modules/TinyCsvParser/CsvFieldValues.sp']
        kernel='benchmarks/csv-row-scan/Kernels.sp' if side=='sharpest' else 'benchmarks/csv-scan/Kernels.sp'
        method='CsvRowScan.Scan' if side=='sharpest' else 'CsvScan.Scan'
        args=['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library',LIB,*modules,kernel,'--export','csv_scan='+method,'--profile',profile,'-o',target]
    return command(root,args,log or f'native/{profile}/{side}-build.log')

def prepare(root):
    root=root.resolve();root.mkdir(parents=True,exist_ok=False)
    save(root/'scope.json',dict(Round=152,PrimaryBaseline='Rust',CompilerChanged=False,ProductionLibraryChanged=False,
        FreshFullGateRequired=True,FullAcceptance=False,GCComparison=False,BuildCostScope='Seven warm-cache independent process builds of this workload; no incremental/large-project claim'))
    for source,name in [(PREVIOUS,'parent'),(HISTORY,'historical')]:shutil.copyfile(source/'archive.json',root/(name+'-archive.json'))
    shutil.copyfile(HISTORY/'original.json.gz',root/'historical-original.json.gz')
    save(root/'datasets.json',CORPUS['datasets']()+CORPUS['datasets'](memory=True))
    command(root,['dotnet','run','--project','benchmarks/csv-row-scan/oracle-host/OracleHost.csproj','-c','Release','-p:RestoreLockedMode=true','--',root/'datasets.json',root/'original.json'],'oracle/build-run.log')
    original=json.loads((root/'original.json').read_text(encoding='utf-8'));cases=[];correct=[];memory=[]
    for c in original:
        if CORPUS['expected'](c['Rows'])!=c['Expected']:raise ValueError('Independent original mismatch')
        for mode in [0,1]:
            row=dict(Name=c['Name']+('-borrow' if mode==0 else '-owned'),Input=c['Input'],Arguments=CORPUS['configured'](c,mode),Expected=c['Expected'],
                Group=c['Group'],Calls=max(1,min(4096,262144//max(1,len(c['Input'])))))
            correct.append(row)
            if c['Group'] in ['main','empty','error']:cases.append(row)
            if c['Group']=='memory' and mode==1:memory.append(row)
    if (len(original),len(correct),len(cases),len(memory))!=(174,348,28,1):raise ValueError('Corpus count')
    save(root/'cases.json',cases);save(root/'correctness-cases.json',correct);save(root/'memory-cases.json',memory)
    for name,value in [('inputs.bin',cases),('memory-input.bin',memory),('heap-inputs.bin',cases+memory)]:
        (root/name).write_bytes(encode(value))
    save(root/'plan.json',dict(Primary='candidate/Rust',Comparisons=['rust','reader','historical'],ProcessesEach=7,Samples=12,Warmups=10,
        Cases=28,FamilyEach=31,MainIndices=list(range(24)),Aggregates=['main24','borrow12','owned12'],
        Bounds='one-sided Bonferroni95% each family separately; exact7^7 process bootstrap using1716weighted compositions',
        Decision='main24 candidate/Rust upper<=1.10; explain any case ratio>1.25; disclose every reader/historical regression. No API replacement inferred.',
        RoleMap='Host slots Sharpest/Rust mean candidate/comparison. Exact file name, hash and RVA identify actual module.',
        Task='Input copy, complete reader parse, row construction, every field unit, retaining owned fields through EOF/Reset, all cleanup inside call',
        Excludes='Host startup/load, warmup, validation, output serialization and heap hooks',
        TimingOrder='Rotate comparison order by process index; same fixed within-process random case/side order',
        Memory=dict(ProcessesEach=7,Implementations=['empty','sharpest','rust','reader'],WarmupCalls=1,WorkCalls=5,
            Stages=['BeforeRead','AfterRead','AfterLoad','AfterCalibration','AfterWarmup','AfterWork','AfterUnload']),
        Build=dict(ProcessesEach=7,Implementations=['sharpest','rust'],Profile='release',Cache='OS/tool caches already warmed by preparation; no cache eviction',
            Includes='Process startup, Sharpest .NET host/JIT or rustc startup, source analysis, optimization, native linking, emitted IR/assembly',
            Excludes='Dependency restore and original-oracle/full-gate work; source/tool architecture differs',Acceptance=False),
        FullAcceptance=False,GCComparison=False))
    for args,name in [(['dotnet','--info'],'tools/dotnet.txt'),(['rustc','-vV'],'tools/rust.txt'),
        (['pwsh','-NoProfile','-Command','Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors | ConvertTo-Json'],'tools/cpu.json'),
        (['powercfg','/getactivescheme'],'tools/power.txt')]:command(root,args,name)
    for profile in ['dev','release']:
        for side in ['sharpest','rust','reader']:build(root,profile,side)
        command(root,['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',root/f'native/{profile}'],f'native/{profile}/inspect.log')
        outputs=[]
        for side in ['sharpest','rust','reader']:
            dll=ctypes.CDLL(str(root/f'native/{profile}/{side}.dll'));fn=dll.csv_scan;fn.restype=ctypes.c_int;fn.argtypes=[ctypes.c_void_p]+[ctypes.c_int]*10
            for i,c in enumerate(correct):
                units=(ctypes.c_uint16*len(c['Input']))(*c['Input']);actual=fn(units,len(units),*c['Arguments'])
                if actual!=c['Expected']:raise ValueError((profile,side,i,actual,c['Expected']))
                outputs.append(dict(Case=i,Implementation=side,Actual=actual))
        save(root/f'native/{profile}/outputs.json',outputs)
    historical=root/'native/release/historical.dll';historical.write_bytes(raw(HISTORY/'native/release/sharpest.dll'))
    hist=json.loads((HISTORY/'archive.json').read_text(encoding='utf-8'))
    if sha(historical)!=hist['Files']['native/release/sharpest.dll']:raise ValueError('Historical image binding')
    command(root,['rustc','benchmarks/csv-scan/host/main.rs','--edition=2024','-C','opt-level=2','-C','panic=abort','-C','target-cpu=x86-64','-C','debuginfo=1','-o',root/'host/host.exe'],'host/build.log')
    command(root,['dotnet','build','benchmarks/csv-scan/heap-host/Host.csproj','-c','Release','-p:RestoreLockedMode=true','-o',root/'heap-host'],'heap/build.log')
    for profile in ['dev','release']:
        for side in ['sharpest','rust','reader']:
            command(root,['dotnet',root/'heap-host/Host.dll',root/f'native/{profile}/{side}.dll',root/'heap-inputs.bin'],f'heap/{profile}-{side}.json')
    save(root/'prepared.json',dict(OriginalCases=174,NativeCorrectness=2088,HeapRecords=174))
    print('Preparation complete; full gate must pass before measurement',flush=True)

def measure(root):
    root=root.resolve()
    if not (root/'gate/complete.json').is_file():raise ValueError('Fresh full gate required before measurement')
    # Build cost is a separate, interleaved set of independent processes.
    builds=[]
    for index in range(7):
        for side in (['sharpest','rust'] if index%2==0 else ['rust','sharpest']):
            target=root/f'build-cost/{index}/{side}.dll';target.parent.mkdir(parents=True,exist_ok=True)
            record=build(root,'release',side,target,f'build-cost/{index}-{side}.log')
            builds.append(dict(Index=index,Side=side,WallNs=record['WallNs'],PID=record['PID'],DLLSHA256=sha(target)))
    save(root/'build-cost/records.json',builds)
    command(root,['pwsh','-NoProfile','-File','eng/benchmark-tool-state.ps1'],'tools/before.json')
    if any(not p['NodeFlag'] for p in json.loads((root/'tools/before.json').read_text(encoding='utf-8-sig'))):raise RuntimeError('Active tool process before sampling')
    ready={p.relative_to(root).as_posix():sha(p) for p in [root/'plan.json',root/'inputs.bin',root/'memory-input.bin',root/'host/host.exe',
        *[root/f'native/release/{side}.dll' for side in ['sharpest','rust','reader','historical']]]}
    save(root/'ready.json',ready)
    for index in range(7):
        sides=['rust','reader','historical'];sides=sides[index%3:]+sides[:index%3]
        for side in sides:
            target=root/f'timing/{side}/{index}.bin';target.parent.mkdir(parents=True,exist_ok=True)
            command(root,[root/'host/host.exe','time',root/'native/release/sharpest.dll',root/f'native/release/{side}.dll',root/'inputs.bin',index,target],f'timing/{side}/{index}.log')
            target.with_suffix('.bin.gz').write_bytes(gzip.compress(target.read_bytes(),mtime=0));target.unlink()
    order=['empty','sharpest','rust','reader']
    for index in range(7):
        for side in order[index%4:]+order[:index%4]:
            target=root/f'memory/{index}-{side}.json';target.parent.mkdir(exist_ok=True)
            command(root,[root/'host/host.exe','memory','-' if side=='empty' else root/f'native/release/{side}.dll',root/'memory-input.bin',index,target],f'memory/{index}-{side}.log')
    command(root,['pwsh','-NoProfile','-File','eng/benchmark-tool-state.ps1'],'tools/after.json')
    save(root/'collected.json',dict(TimingProcesses=21,MemoryProcesses=28,BuildProcesses=14,CompletedAt=datetime.now(timezone.utc).isoformat()))
    print('Measurements complete; independently analyze before freezing',flush=True)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path);parser.add_argument('--measure',action='store_true')
    args=parser.parse_args();(measure if args.measure else prepare)(args.directory)
