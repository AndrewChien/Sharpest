"""Fresh complete-call CSV scan costs; Rust primary, no production compiler changes."""
import argparse,ctypes,gzip,hashlib,json,runpy,shutil,struct,subprocess,sys
from datetime import datetime,timezone
from pathlib import Path
sys.dont_write_bytecode=True
CORPUS=runpy.run_path(str(Path(__file__).with_name('csv-scan-corpus.py')))
PARENT=Path('benchmarks/results/2026-12-26-utf16-string-win-x64')
MODULES=[Path('modules/TinyCsvParser')/(n+'.sp') for n in ['CsvMappingError','CsvFieldRange','CsvOptions','CsvTokenizer','CsvBufferReader','CsvFieldValues']]
LIBRARY=Path('lib/Sharpest.Text/Utf16String.sp')
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()
def save(path,data):
    path.parent.mkdir(parents=True,exist_ok=True);path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
def encode(cases):
    result=bytearray(struct.pack('<i',len(cases)))
    for c in cases:
        result+=struct.pack('<i',len(c['Input']))+struct.pack('<'+'H'*len(c['Input']),*c['Input'])
        result+=struct.pack('<11i',*c['Arguments'],c['Calls'],c['Expected'])
    return result

def collect(root):
    repo=Path.cwd();root=root.resolve();root.mkdir(parents=True,exist_ok=False);commands=[]
    def run(args,name):
        path=root/name;path.parent.mkdir(parents=True,exist_ok=True);start=datetime.now(timezone.utc).isoformat()
        with path.open('xb') as log:
            p=subprocess.Popen(list(map(str,args)),stdout=log,stderr=subprocess.STDOUT);code=p.wait()
        commands.append(dict(Arguments=list(map(str,args)),Log=name,PID=p.pid,ExitCode=code,StartedAt=start,CompletedAt=datetime.now(timezone.utc).isoformat()))
        save(root/'commands.json',commands);print(name,code,flush=True)
        if code:raise RuntimeError('Failed batch preserved: '+name)
        return path
    save(root/'verification/collector-commit.json',dict(Commit=subprocess.check_output(['git','rev-parse','HEAD'],text=True).strip()))
    save(root/'scope.json',dict(Round=145,ParentCommit='1b260dd21451c9ace14d6aac7e99086e4722b4ab',
        PrimaryBaseline='Rust',CompilerChanged=False,FreshFullCompilerRegression=False,TimingCollected=True,
        NativeHeapCollected=True,ProcessMemoryCollected=True,BuildCostCollected=False,GCComparisonCollected=False,CompleteSecondModule=False))
    run([sys.executable,'-X','utf8',PARENT/'verify.py','--rerun-native'],'verification/parent-replay.json')
    shutil.copyfile(PARENT/'archive.json',root/'parent-archive.json')
    shutil.copyfile(PARENT/'verification/full.trx.gz',root/'parent-full.trx.gz')
    shutil.copyfile(PARENT/'original-rows.json',root/'parent-original-rows.json')
    before={n:v for n,v in json.loads((PARENT/'verification/inputs-before.json').read_text(encoding='utf-8')).items() if '/bin/' not in n}
    if any(sha(repo/n)!=v for n,v in before.items()):raise ValueError('Production inputs differ from full tested parent')
    save(root/'verification/inherited-inputs-before.json',before)
    shutil.copytree('src/Sharpest.Cli/bin/Release/net10.0',root/'compiler')
    for path in (PARENT/'assemblies/src/Sharpest.Cli/bin/Release/net10.0').glob('*.dll'):
        shutil.copyfile(path,root/'compiler'/path.name)
    for n in before:
        if '/bin/' not in n:
            dst=root/'sources'/n;dst.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(repo/n,dst)
    paths=subprocess.check_output(['git','ls-files','--cached','--others','--exclude-standard','-z']).decode().split('\0')
    extra=sorted({n for n in paths if n and (n.startswith('benchmarks/csv-scan/') or n in [
        'eng/csv-scan-corpus.py','eng/measure-csv-scan.py','eng/analyze-csv-scan.py','eng/check-csv-scan.py','eng/benchmark-tool-state.ps1'])})
    for n in extra:
        dst=root/'sources'/n;dst.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(repo/n,dst)
    save(root/'verification/measurement-inputs.json',{n:sha(repo/n) for n in extra if not n.endswith('.md')})
    save(root/'datasets.json',CORPUS['datasets']()+CORPUS['datasets'](memory=True))
    run(['dotnet','restore','benchmarks/csv-scan/oracle-host/OracleHost.csproj','--locked-mode'],'verification/oracle-restore.log')
    run(['dotnet','run','--project','benchmarks/csv-scan/oracle-host/OracleHost.csproj','-c','Release','--no-restore','--',root/'datasets.json',root/'original.json'],'verification/original.log')
    cases=json.loads((root/'original.json').read_text(encoding='utf-8'));timing=[];correct=[];memory=[]
    for c in cases:
        if CORPUS['expected'](c['Rows'])!=c['Expected']:raise ValueError('Independent original oracle differs')
        for mode in [0,1]:
            args=CORPUS['configured'](c,mode)
            row=dict(Name=c['Name']+('-borrow' if mode==0 else '-owned'),Input=c['Input'],Arguments=args,Expected=c['Expected'],
                Group=c['Group'],Calls=max(1,min(4096,262144//max(1,len(c['Input'])))))
            correct.append(row)
            if c['Group'] in ['main','empty','error']:timing.append(row)
            if c['Group']=='memory' and mode==1:memory.append(row)
    if (len(cases),len(timing),len(correct),len(memory))!=(174,28,348,1):raise ValueError('Corpus count differs')
    save(root/'cases.json',timing);save(root/'correctness-cases.json',correct);save(root/'memory-cases.json',memory)
    (root/'inputs.bin').write_bytes(encode(timing));(root/'memory-input.bin').write_bytes(encode(memory))
    (root/'heap-inputs.bin').write_bytes(encode(timing+memory))
    save(root/'plan.json',dict(PrimaryBaseline='Rust',Processes=7,Samples=12,Warmups=10,Cases=28,
        MainIndices=list(range(24)),FamilySize=31,Aggregates=['main24','borrow12','owned12'],
        Statistic='median of paired sample log ratios per case and process; equal case weights per aggregate',
        Bootstrap='exact 7^7 ordered process resamples via 1716 weighted compositions',
        Bounds='one-sided 95% Bonferroni lower/upper; 28 cases plus 3 aggregates',
        ExploratoryOverallUpperLimit=1.10,ExplainIndividualPointRatioAbove=1.25,
        Includes='C ABI call, owned input copy, reader/ranges, scratch or retained fields, all field-unit hashing, Reset, cleanup and result store',
        Excludes='host startup/load, input generation, warmup, validation, heap hooks and serialization',
        Hints='range capacity 4 (empty 0); max field length scratch; exact saved-field count reserve; both implementations equal',
        Memory=dict(ProcessesEach=7,Implementations=['empty','sharpest','rust'],WarmupCalls=1,WorkCalls=5,
            Stages=['BeforeRead','AfterRead','AfterLoad','AfterCalibration','AfterWarmup','AfterWork','AfterUnload'],
            Input='escaped-retained-65536 / owned',Summary='per-stage median/min/max, no empty-host subtraction or acceptance threshold'),
        FullAcceptance=False,GCComparison=False,BuildCostMeasured=False))
    run(['dotnet','--info'],'tools/dotnet.txt');run(['rustc','-vV'],'tools/rust.txt')
    run(['pwsh','-NoProfile','-Command','Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors | ConvertTo-Json'],'tools/cpu.json')
    run(['powercfg','/getactivescheme'],'tools/power.txt')
    cli=root/'compiler/sharpest.dll'
    for profile in ['dev','release']:
        directory=root/'native'/profile;directory.mkdir(parents=True)
        run(['dotnet',cli,'build-library',LIBRARY,*MODULES,'benchmarks/csv-scan/Kernels.sp','--export','csv_scan=CsvScan.Scan',
            '--profile',profile,'-o',directory/'sharpest.dll'],f'native/{profile}/sharpest-build.log')
        run(['rustc','benchmarks/csv-scan/main.rs','--edition=2024','--crate-type=cdylib','-C','opt-level='+('2' if profile=='release' else '0'),
            '-C','panic=abort','-C','target-cpu=x86-64','-C','codegen-units=1',
            '--emit=link='+str(directory/'rust.dll')+',llvm-ir='+str(directory/'rust.ll')+',asm='+str(directory/'rust.s')],f'native/{profile}/rust-build.log')
        run(['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',directory],f'native/{profile}/inspect.log')
        outputs=[]
        for impl in ['sharpest','rust']:
            dll=ctypes.CDLL(str(directory/(impl+'.dll')));fn=dll.csv_scan;fn.restype=ctypes.c_int
            fn.argtypes=[ctypes.c_void_p]+[ctypes.c_int]*10
            for i,c in enumerate(correct):
                units=(ctypes.c_uint16*len(c['Input']))(*c['Input']);actual=fn(units,len(units),*c['Arguments'])
                if actual!=c['Expected']:raise ValueError((profile,impl,c['Name'],actual,c['Expected']))
                outputs.append(dict(Case=i,Implementation=impl,Actual=actual,Expected=c['Expected']))
        save(root/f'native/{profile}/outputs.json',outputs)
    host=root/'host';host.mkdir()
    run(['rustc','benchmarks/csv-scan/host/main.rs','--edition=2024','-C','opt-level=2','-C','panic=abort','-C','target-cpu=x86-64',
        '-C','debuginfo=1','-o',host/'host.exe'],'host/build.log')
    run(['dotnet','restore','benchmarks/csv-scan/heap-host/Host.csproj','--locked-mode'],'heap/restore.log')
    run(['dotnet','build','benchmarks/csv-scan/heap-host/Host.csproj','-c','Release','--no-restore'],'heap/build.log')
    shutil.copytree('benchmarks/csv-scan/heap-host/bin/Release/net10.0',root/'heap-host',ignore=shutil.ignore_patterns('*.pdb'))
    for profile in ['dev','release']:
        for impl in ['sharpest','rust']:
            run(['dotnet',root/'heap-host/Host.dll',root/f'native/{profile}/{impl}.dll',root/'heap-inputs.bin'],f'heap/{profile}-{impl}.json')
    run(['pwsh','-NoProfile','-File','eng/benchmark-tool-state.ps1'],'tools/before.json')
    if any(not p['NodeFlag'] for p in json.loads((root/'tools/before.json').read_text(encoding='utf-8-sig'))):raise RuntimeError('Active compiler/test process before timing')
    ready=dict(PlanSHA256=sha(root/'plan.json'),InputsSHA256=sha(root/'inputs.bin'),MemoryInputSHA256=sha(root/'memory-input.bin'),
        HostSHA256=sha(host/'host.exe'),NativeSHA256={n:sha(root/f'native/release/{n}.dll') for n in ['sharpest','rust']})
    save(root/'ready.json',ready)
    for i in range(7):
        target=root/f'timing/{i}.bin';target.parent.mkdir(exist_ok=True)
        run([host/'host.exe','time',root/'native/release/sharpest.dll',root/'native/release/rust.dll',root/'inputs.bin',i,target],f'timing/{i}.log')
        target.with_suffix('.bin.gz').write_bytes(gzip.compress(target.read_bytes(),mtime=0));target.unlink()
    order=[['empty','sharpest','rust'],['empty','rust','sharpest'],['sharpest','empty','rust'],['sharpest','rust','empty'],['rust','empty','sharpest'],['rust','sharpest','empty']]
    for i in range(7):
        for impl in order[i%6]:
            target=root/f'memory/{i}-{impl}.json';target.parent.mkdir(exist_ok=True)
            run([host/'host.exe','memory','-' if impl=='empty' else root/f'native/release/{impl}.dll',root/'memory-input.bin',i,target],f'memory/{i}-{impl}.log')
    run(['pwsh','-NoProfile','-File','eng/benchmark-tool-state.ps1'],'tools/after.json')
    after={n:sha(repo/n) for n in before};save(root/'verification/inherited-inputs-after.json',after)
    if before!=after:raise ValueError('Production input drift')
    for n,v in json.loads((root/'verification/measurement-inputs.json').read_text(encoding='utf-8')).items():
        if sha(repo/n)!=v:raise ValueError('Measurement source drift: '+n)
    save(root/'collected.json',dict(CompletedAt=datetime.now(timezone.utc).isoformat(),NativeCorrectness=1392,HeapRecords=116,TimingProcesses=7,MemoryProcesses=21))
    print('Collection complete; analyze independently before freezing',flush=True)

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path);collect(p.parse_args().directory)
