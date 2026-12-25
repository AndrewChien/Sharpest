"""Freeze native Rust-primary and JIT/NativeAOT supplemental Fastenshtein costs."""
import argparse
from datetime import datetime, timezone
import gzip
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

PARENT = 'benchmarks/results/2026-12-25-fastenshtein-costs-win-x64'
PROFILES = ['native', 'jit-fullopt', 'jit-pgo', 'aot']
OPTIONS = {'native':{}, 'aot':{},
    'jit-fullopt':{'DOTNET_TieredCompilation':'0', 'DOTNET_TieredPGO':'0', 'DOTNET_ReadyToRun':'0'},
    'jit-pgo':{'DOTNET_TieredCompilation':'1', 'DOTNET_TieredPGO':'1', 'DOTNET_ReadyToRun':'0',
        'DOTNET_TC_CallCountingDelayMs':'0', 'DOTNET_TC_QuickJit':'1', 'DOTNET_TC_QuickJitForLoops':'1'}}
SOURCES = ['eng/measure-fastenshtein-adoption.py', 'eng/analyze-fastenshtein-adoption.py',
    'benchmarks/fastenshtein/adoption/Program.cs', 'benchmarks/fastenshtein/adoption/jit/Host.csproj',
    'benchmarks/fastenshtein/adoption/jit/packages.lock.json', 'benchmarks/fastenshtein/adoption/aot/Host.csproj',
    'benchmarks/fastenshtein/adoption/aot/packages.lock.json', 'global.json', 'Directory.Build.props',
    'third_party/fastenshtein/StaticLevenshtein.cs', 'third_party/fastenshtein/LICENSE', 'third_party/fastenshtein/upstream.json']


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def collect(output):
    repo = Path(__file__).resolve().parent.parent
    output = output.resolve()
    output.mkdir(parents=True, exist_ok=False)
    commands = []
    def save(name, value):
        path = output/name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(value, indent=2, ensure_ascii=False)+'\n', encoding='utf-8')
    def run(args, log, profile=None):
        args = [str(x) for x in args]
        path = output/log
        path.parent.mkdir(parents=True, exist_ok=True)
        env = os.environ.copy()
        if profile is not None:
            env = {k:v for k, v in env.items() if not k.upper().startswith(('DOTNET_', 'COMPLUS_'))}
            env.update(OPTIONS[profile])
        start = datetime.now(timezone.utc).isoformat()
        with path.open('xb') as file:
            process = subprocess.Popen(args, cwd=repo, env=env, stdout=file, stderr=subprocess.STDOUT)
            code = process.wait()
        commands.append(dict(Arguments=args, Log=log, PID=process.pid, ExitCode=code, StartedAt=start,
            CompletedAt=datetime.now(timezone.utc).isoformat(), RuntimeOverrides=None if profile is None else OPTIONS[profile]))
        save('commands.json', commands)
        print(f'{log}: exit {code}', flush=True)
        if code:
            raise RuntimeError(f'{log}: exit {code}; failed batch preserved')
        return path.read_text(encoding='utf-8-sig', errors='replace')

    parent = repo/PARENT
    inherited = json.loads(run([sys.executable, '-X', 'utf8', parent/'sources/eng/analyze-fastenshtein-costs.py',
        parent, '--worktree'], 'preflight/parent-verification.json'))
    save('inherited.json', inherited)
    for name in SOURCES:
        target = output/'sources'/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(repo/name, target)
    for name in ('inputs.bin', 'inputs.json'):
        shutil.copyfile(parent/name, output/name)
    for name in ('sharpest', 'rust'):
        target = output/f'native/{name}.dll'
        target.parent.mkdir(exist_ok=True)
        shutil.copyfile(parent/f'native/{name}.dll', target)
    (output/'native-host').mkdir()
    shutil.copyfile(parent/'host/paired-host.exe', output/'native-host/paired-host.exe')
    save('plan.json', dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False,
        FreshFullCompilerRegression=False, ProcessMemoryMeasured=False, BuildCostsMeasured=False,
        ProcessesPerProfile=7, Profiles=PROFILES, Samples=12, NativeWarmups=10, DotNetWarmups=2000,
        Inputs='exact previous 20-case UTF-16 corpus and call counts; no case omitted',
        RustOverallCases=list(range(15))+[18, 19], NetOverallCases=list(range(20)),
        RustComparisonFamily=84, NetComparisonFamily=147,
        RustContexts='native, jit-fullopt, jit-pgo, aot: 20 cases and 17-case overall each',
        NetContrasts='native Sharpest vs each of three managed profiles and their per-block faster baseline; each same-carrier Sharpest vs direct C#: 20 cases and 20-case overall each',
        WithinCarrier='median of 12 same-sample log(native Sharpest/native Rust or direct C#) ratios',
        AcrossCarriers='log of per-worker median native Sharpest seconds / per-worker median direct C# seconds',
        FasterNet='minimum direct C# median seconds across all three profiles within chronological process block',
        Overall='equal-weight mean of declared case log ratios per process block',
        Statistics='exact seven-block paired bootstrap; Bonferroni one-sided 95% bounds within each declared family',
        RustOverallUpperLimit=1.10, NetOverallUpperLimit=0.90, NetEveryCaseUpperLimit=1,
        TimingIncludes='dispatch, call boundary, algorithm, native allocation/free or managed allocation/observed GC, output store',
        TimingExcludes='startup, loading, UTF-16 construction/pinning, prewarm, correctness checks, serialization',
        InputOwnership='preconstructed strings pinned throughout; no per-call conversion/copy',
        ManualGC=False, JitPgoTierIndividuallyConfirmed=False, RuntimeOverrides=OPTIONS))
    run(['dotnet', '--info'], 'tools/dotnet.txt')
    run(['pwsh', '-NoProfile', '-Command', 'Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors | ConvertTo-Json'], 'tools/cpu.json')
    run(['powercfg', '/getactivescheme'], 'tools/power.txt')
    for kind in ('jit', 'aot'):
        run(['dotnet', 'restore', f'benchmarks/fastenshtein/adoption/{kind}', '--locked-mode'], f'tools/{kind}-restore.txt')
        run(['dotnet', 'publish' if kind == 'aot' else 'build', f'benchmarks/fastenshtein/adoption/{kind}',
            '-c', 'Release', '--no-restore', '-o', output/kind], f'tools/{kind}-build.txt')
    busy = json.loads(run(['pwsh', '-NoProfile', '-Command',
        '$p=@(Get-Process -Name dotnet,rustc,clang,clang-cl,link,msbuild,testhost,vstest.console,ilc -ErrorAction SilentlyContinue | Select-Object ProcessName,Id); ConvertTo-Json -InputObject $p -Compress'],
        'preflight/busy-tools.json'))
    if busy:
        raise RuntimeError('Compiler/test process present; no timings started')
    order = [dict(ProcessIndex=i, Profile=PROFILES[(step+i) % 4], LoadOrder=i % 2) for i in range(7) for step in range(4)]
    save('order.json', order)
    image_paths = [p for folder in ('native', 'native-host', 'jit', 'aot') for p in (output/folder).rglob('*') if p.is_file()]
    images = {p.relative_to(output).as_posix():sha(p) for p in image_paths}
    save('preflight/ready.json', dict(At=datetime.now(timezone.utc).isoformat(), PlanSHA256=sha(output/'plan.json'),
        InputsSHA256=sha(output/'inputs.bin'), OrderSHA256=sha(output/'order.json'), ImageSHA256=images))
    for row in order:
        index, profile = row['ProcessIndex'], row['Profile']
        path = output/f'timing/{index}-{profile}.bin'
        path.parent.mkdir(exist_ok=True)
        args = [output/'native/sharpest.dll', output/'native/rust.dll', output/'inputs.bin', index, row['LoadOrder'], path]
        if profile == 'native':
            args = [output/'native-host/paired-host.exe', *args]
        else:
            args = [output/('aot' if profile == 'aot' else 'jit')/'Host.exe', profile, *args]
        run(args, f'timing/{index}-{profile}.log', profile)
        with path.with_suffix('.bin.gz').open('xb') as file:
            file.write(gzip.compress(path.read_bytes(), compresslevel=9, mtime=0))
        path.unlink()
    for name in SOURCES:
        if sha(repo/name) != sha(output/'sources'/name):
            raise ValueError('Measurement source changed: '+name)
    for name, value in images.items():
        if sha(output/name) != value:
            raise ValueError('Measured image changed: '+name)
    save('provenance.json', dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False,
        FreshFullCompilerRegression=False, GCComparisonMeasured=True, ProcessMemoryMeasured=False, BuildCostsMeasured=False,
        ParentArchive=PARENT, ParentManifestSHA256=sha(parent/'archive.json'), RecordedDirectory=str(output),
        SourceSHA256={n:sha(output/'sources'/n) for n in SOURCES}, ImageSHA256=images, Commands=commands))
    run([sys.executable, '-X', 'utf8', output/'sources/eng/analyze-fastenshtein-adoption.py', output,
        '--worktree', '--damage-checks', '--save'], 'verification/ordinary.txt')
    provenance = json.loads((output/'provenance.json').read_text(encoding='utf-8'))
    provenance['Commands'] = commands
    save('provenance.json', provenance)
    print('One formal batch collected; preserve all profiles and failures.', flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    collect(parser.parse_args().directory)
