"""Measure frozen reusable structs against Rust and the prior class; one declared batch."""
import argparse
from datetime import datetime, timezone
import gzip
import hashlib
import json
from pathlib import Path
import runpy
import shutil
import struct
import subprocess
import sys

PARENT='benchmarks/results/2026-12-25-owned-reusable-fastenshtein-win-x64'
SOURCES=['eng/measure-reusable-fastenshtein-costs.py','eng/analyze-reusable-fastenshtein-costs.py',
    'eng/benchmark-tool-state.ps1',
    'benchmarks/fastenshtein/reusable/cost-host/main.rs','eng/measure-fastenshtein-costs.py',
    'eng/analyze-fastenshtein-costs.py','modules/Fastenshtein/ReusableLevenshtein.sp',
    'benchmarks/fastenshtein/reusable/Api.sp','benchmarks/fastenshtein/reusable/kernel.rs',
    'global.json','Directory.Build.props','AGENTS.md','.gitattributes']


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def corpus():
    old=runpy.run_path(str(Path(__file__).with_name('measure-fastenshtein-costs.py')))
    result=[]
    for row in old['corpus']():
        n,m=len(row['First']),len(row['Second'])
        for rounds in (1,16):
            calls=max(1,min(32768,2000000//max(1,rounds*n*(n+m))))
            result.append(dict(Name=row['Name']+f'-r{rounds}',First=row['First'],Second=row['Second'],
                Calls=calls,Expected=old['reference'](row['First'],row['Second']),Rounds=rounds))
    return result


def collect(output):
    repo=Path(__file__).resolve().parent.parent;output=output.resolve()
    output.mkdir(parents=True,exist_ok=False)
    commands=[]
    def save(name,value):
        path=output/name;path.parent.mkdir(parents=True,exist_ok=True)
        path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    def run(args,name):
        args=[str(a) for a in args];path=output/name;path.parent.mkdir(parents=True,exist_ok=True)
        start=datetime.now(timezone.utc).isoformat()
        with path.open('xb') as log:
            process=subprocess.Popen(args,cwd=repo,stdout=log,stderr=subprocess.STDOUT);code=process.wait()
        commands.append(dict(Arguments=args,Log=name,PID=process.pid,ExitCode=code,StartedAt=start,
            CompletedAt=datetime.now(timezone.utc).isoformat()))
        save('commands.json',commands);print(f'{name}: exit {code}',flush=True)
        if code: raise RuntimeError(f'{name}: failed batch preserved')
        return path.read_text(encoding='utf-8-sig')

    parent=repo/PARENT
    inherited=json.loads(run([sys.executable,'-X','utf8',parent/'sources/eng/verify-reusable-fastenshtein.py',parent],
        'preflight/parent-verification.json'))
    save('inherited.json',inherited)
    for name in SOURCES:
        target=output/'sources'/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(repo/name,target)
    (output/'native').mkdir()
    for name,source in [('sharpest','native/release/sharpest.dll'),('rust','native/release/rust.dll'),('old-class','heap/old-class.dll')]:
        shutil.copyfile(parent/source,output/f'native/{name}.dll')
    shutil.copytree(parent/'heap-host',output/'heap-host')
    rows=corpus();timing=bytearray(struct.pack('<i',40));heap=bytearray(struct.pack('<i',40))
    for row in rows:
        for text in (row['First'],row['Second']):
            block=struct.pack('<i'+'H'*len(text),len(text),*text);timing+=block;heap+=block
        timing+=struct.pack('<iii',row['Calls'],row['Expected'],row['Rounds'])
        heap+=struct.pack('<ii',row['Rounds'],row['Expected'])
    (output/'inputs.bin').write_bytes(timing);(output/'heap-inputs.bin').write_bytes(heap);save('inputs.json',rows)
    save('plan.json',dict(PrimaryBaseline='Rust',Carrier='Native',Processes=7,Samples=12,Warmups=10,Cases=40,
        ComparisonFamilyPerBaseline=42,Baselines=['Rust','OldClass'],OverallCaseIndices=list(range(40)),
        NonemptyCaseIndices=[i for i,row in enumerate(rows) if row['First'] and row['Second']],
        ProcessStatistic='median of 12 paired sample log(SharpestTicks/BaselineTicks)',
        OverallStatistic='equal-weight mean of all 40 case log ratios per process',
        DiagnosticStatistic='equal-weight mean of 34 nonempty case log ratios per process',
        Bootstrap='all 7^7 ordered process resamples; multinomial composition weights',
        Bounds='Bonferroni one-sided 95% lower and upper; 40 cases plus two aggregates per baseline',
        ToolPolicy='only existing nodemode tools at preflight; identical identity and CPU counters across workers required for threshold pass',
        ExploratoryOverallUpperLimit=1.10,ExplainIndividualPointRatioAbove=1.25,
        TimingIncludes='C ABI call, creation/copy, three checked queries per round, final release and output store',
        TimingExcludes='startup, loading, decoding, warmup, heap hooks, validation and serialization',
        CPUCounters='Windows 100 ns units; quantized zeros retained',
        FullAcceptance=False,FreshFullCompilerRegression=False,ProcessMemoryMeasured=False,
        BuildCostsMeasured=False,GCComparisonMeasured=False))
    run(['rustc','-vV'],'tools/rust.txt')
    run(['pwsh','-NoProfile','-Command','Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors | ConvertTo-Json'],'tools/cpu.json')
    run(['powercfg','/getactivescheme'],'tools/power.txt')
    (output/'host').mkdir()
    run(['rustc','benchmarks/fastenshtein/reusable/cost-host/main.rs','--edition=2024','--target','x86_64-pc-windows-msvc',
        '-C','opt-level=2','-C','target-cpu=x86-64','-C','panic=abort','-C','debuginfo=1','-o',output/'host/paired-host.exe'],
        'tools/native-host-build.txt')
    before=json.loads(run(['pwsh','-NoProfile','-File','eng/benchmark-tool-state.ps1'],'preflight/tools-before.json'))
    if any(not p['NodeFlag'] for p in before): raise RuntimeError('Non-node compiler/test process present; no timings collected')
    save('preflight/ready.json',dict(At=datetime.now(timezone.utc).isoformat(),InputsSHA256=sha(output/'inputs.bin'),
        PlanSHA256=sha(output/'plan.json'),HostSHA256=sha(output/'host/paired-host.exe'),
        NativeSHA256={n:sha(output/f'native/{n}.dll') for n in ('sharpest','rust','old-class')}))
    for index in range(7):
        path=output/f'timing/{index}.bin';path.parent.mkdir(exist_ok=True)
        run([output/'host/paired-host.exe',*(output/f'native/{n}.dll' for n in ('sharpest','rust','old-class')),
            output/'inputs.bin',index,index%6,path],f'timing/{index}.log')
        path.with_suffix('.bin.gz').write_bytes(gzip.compress(path.read_bytes(),mtime=0));path.unlink()
    run(['pwsh','-NoProfile','-File','eng/benchmark-tool-state.ps1'],'preflight/tools-after.json')
    for name in ('sharpest','rust','old-class'):
        run(['dotnet',output/'heap-host/Host.dll',output/f'native/{name}.dll',output/'heap-inputs.bin'],f'heap/{name}.json')
    prior=json.loads((parent/'provenance.json').read_text(encoding='utf-8-sig'))
    for name,value in prior['SourceSHA256'].items():
        if not name.endswith('.md') and sha(repo/name)!=value: raise ValueError('inherited compiler/module inputs changed: '+name)
    if any(sha(repo/name)!=sha(output/'sources'/name) for name in SOURCES): raise ValueError('measurement sources changed')
    save('provenance.json',dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=False,
        FreshFullCompilerRegression=False,TimingMeasured=True,NativeHeapMeasured=True,ProcessMemoryMeasured=False,
        BuildCostsMeasured=False,GCComparisonMeasured=False,ParentArchive=PARENT,ParentManifestSHA256=sha(parent/'archive.json'),
        SourceSHA256={n:sha(output/'sources'/n) for n in SOURCES},
        ImageSHA256={p.relative_to(output).as_posix():sha(p) for d in ('native','host','heap-host') for p in (output/d).rglob('*') if p.is_file()},
        ToolSnapshotSHA256={n:sha(output/n) for n in ('preflight/tools-before.json','preflight/tools-after.json')},
        RecordedDirectory=str(output),Commands=commands))
    print('Formal batch retained. Independently analyze before sealing.',flush=True)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    collect(parser.parse_args().directory)
