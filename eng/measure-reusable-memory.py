"""Observe frozen reusable Fastenshtein DLLs in independent native processes."""
import argparse
from datetime import datetime,timezone
import hashlib,json,shutil,subprocess,sys
from pathlib import Path

PARENT='benchmarks/results/2026-12-25-nullable-drops-validated-win-x64'
PREPARATIONS=['benchmarks/results/2026-12-25-reusable-memory-win-x64',
    'benchmarks/results/2026-12-25-reusable-memory-verified-win-x64']
SOURCES=['eng/measure-reusable-memory.py','eng/verify-reusable-memory.py',
    'benchmarks/fastenshtein/reusable/memory-host/main.rs','eng/benchmark-tool-state.ps1',
    'modules/Fastenshtein/ReusableLevenshtein.sp','benchmarks/fastenshtein/reusable/Api.sp',
    'global.json','Directory.Build.props','AGENTS.md']
ORDER=[['empty','sharpest','rust'],['empty','rust','sharpest'],['sharpest','empty','rust'],
    ['sharpest','rust','empty'],['rust','empty','sharpest'],['rust','sharpest','empty']]
STAGES=['BeforeRead','AfterRead','AfterLoad','AfterCalibration','AfterWarmup','AfterWork','AfterUnload']
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()
def collect(output):
    repo=Path.cwd();output=output.resolve();output.mkdir(parents=True,exist_ok=False)
    parent=repo/PARENT;commands=[]
    def save(name,value):
        p=output/name;p.parent.mkdir(parents=True,exist_ok=True)
        p.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    def run(args,name):
        p=output/name;p.parent.mkdir(parents=True,exist_ok=True);args=list(map(str,args))
        start=datetime.now(timezone.utc).isoformat()
        with p.open('xb') as f:
            child=subprocess.Popen(args,stdout=f,stderr=subprocess.STDOUT);code=child.wait()
        commands.append(dict(Arguments=args,Log=name,PID=child.pid,ExitCode=code,StartedAt=start,CompletedAt=datetime.now(timezone.utc).isoformat()))
        save('commands.json',commands);print(name,code,flush=True)
        if code:raise ValueError('failed command retained: '+name)
    for n in SOURCES:
        p=output/'sources'/n;p.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(repo/n,p)
    run([sys.executable,'-X','utf8',parent/'sources/eng/verify-nullable-drops.py',parent,'--worktree'],'verification/parent.json')
    for name in ['sharpest','rust']:
        p=output/'native'/f'{name}.dll';p.parent.mkdir(exist_ok=True)
        shutil.copyfile(parent/f'native/release/{name}.dll',p)
    for n in ['inputs.bin','inputs.json']:shutil.copyfile(parent/n,output/n)
    shutil.copytree(repo/'artifacts/reusable-post-cleanup-preparation',output/'rejected-probes',
        ignore=shutil.ignore_patterns('memory-host.exe','memory-host.pdb'))
    run(['rustc','-vV'],'tools/rust.txt')
    run(['pwsh','-NoProfile','-Command','Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors | ConvertTo-Json'],'tools/cpu.json')
    run(['powercfg','/getactivescheme'],'tools/power.txt')
    (output/'host').mkdir()
    run(['rustc','benchmarks/fastenshtein/reusable/memory-host/main.rs','--edition=2024','--target','x86_64-pc-windows-msvc',
        '-C','opt-level=2','-C','target-cpu=x86-64','-C','panic=abort','-C','debuginfo=1','-o',output/'host/memory-host.exe'],'tools/host-build.log')
    manifest=json.loads((parent/'native/release/codegen/manifest.json').read_text(encoding='utf-8-sig'))
    run([manifest['Dumper'],'/nologo','/headers','/exports','/imports','/pdata',output/'host/memory-host.exe'],'tools/host.pe.txt')
    order=[dict(ProcessIndex=i,Implementation=n) for i in range(7) for n in ORDER[i%6]]
    save('plan.json',dict(PrimaryBaseline='RustDefault',FullAcceptance=False,CompilerChanged=False,FreshFullCompilerRegression=False,
        ProcessMemoryMeasured=True,NativeHeapMeasured=False,BuildCostsMeasured=False,GCComparisonMeasured=False,
        ProcessesEach=7,Cases=40,WarmupPasses=1,WorkPasses=5,Stages=STAGES,Order=order,
        InputPolicy='same frozen 40 cases; original calls retained in input but one checker call per case per pass',
        Observation='self snapshots and process high-water counters through AfterUnload; report serialization excluded',
        Summary='per-stage median/min/max by implementation; no baseline subtraction or memory acceptance threshold',
        RejectedProbes='three-process point estimates only; no candidate adopted'))
    run(['pwsh','-NoProfile','-File','eng/benchmark-tool-state.ps1'],'tools/before.json')
    if json.loads((output/'tools/before.json').read_text(encoding='utf-8-sig'))!=[]:raise ValueError('listed tools present')
    save('ready.json',dict(At=datetime.now(timezone.utc).isoformat(),PlanSHA256=sha(output/'plan.json'),InputsSHA256=sha(output/'inputs.bin'),
        Images={n:sha(output/n) for n in ['host/memory-host.exe','native/sharpest.dll','native/rust.dll']}))
    for row in order:
        i=row['ProcessIndex'];n=row['Implementation'];binary='-' if n=='empty' else str(output/f'native/{n}.dll')
        run([output/'host/memory-host.exe',binary,output/'inputs.bin',i,output/f'memory/{i}-{n}.json'],f'memory/{i}-{n}.log')
    run(['pwsh','-NoProfile','-File','eng/benchmark-tool-state.ps1'],'tools/after.json')
    if json.loads((output/'tools/after.json').read_text(encoding='utf-8-sig'))!=[]:raise ValueError('listed tools remain')
    if any(sha(repo/n)!=sha(output/'sources'/n) for n in SOURCES):raise ValueError('source drift')
    save('provenance.json',dict(RecordedDirectory=str(output),Parent=PARENT,ParentSHA256=sha(parent/'archive.json'),
        PreparationArchives={n:sha(repo/n/'archive.json') for n in PREPARATIONS},
        ParentCommit=subprocess.check_output(['git','rev-parse','HEAD'],text=True).strip(),
        SourceSHA256={n:sha(output/'sources'/n) for n in SOURCES},Commands=commands))
    print('Collected 21 independent processes; replay before sealing.',flush=True)
if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    collect(parser.parse_args().directory)
