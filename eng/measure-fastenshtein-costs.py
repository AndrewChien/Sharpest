"""Measure frozen Fastenshtein DLLs against Rust; retain every timed output."""
import argparse
from datetime import datetime, timezone
import gzip
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import struct
import sys

PARENT = 'benchmarks/results/2026-12-25-char-utf16-fastenshtein-win-x64'
SOURCES = ['eng/measure-fastenshtein-costs.py', 'eng/analyze-fastenshtein-costs.py',
    'benchmarks/fastenshtein/cost-host/main.rs', 'benchmarks/fastenshtein/heap-host/Program.cs',
    'benchmarks/fastenshtein/heap-host/Host.csproj', 'benchmarks/fastenshtein/heap-host/packages.lock.json',
    'benchmarks/retained-objects/host/HeapObservation.cs', 'benchmarks/fastenshtein/main.rs',
    'modules/Fastenshtein/StaticLevenshtein.sp', 'third_party/fastenshtein/StaticLevenshtein.cs',
    'third_party/fastenshtein/LICENSE', 'third_party/fastenshtein/upstream.json',
    'global.json', 'Directory.Build.props']


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def corpus():
    rows = []
    for length in (8, 64, 256):
        plain = [97+i % 23 for i in range(length)]
        near = plain.copy()
        near[length//2] = 90
        unicode = ([0x4e2d, 0x6587, 0xd83d, 0xde00, 0x65, 0x301, 0, 0xffff]*length)[:length]
        surrogate = ([0xd800, 65, 0xdfff, 0, 0xdc00, 0xffff, 0xdbff, 66]*length)[:length]
        for name, a, b in [('equal', plain, plain), ('near', plain, near),
                ('different', plain, [0x500+i % 19 for i in range(length)]),
                ('unicode', unicode, unicode[1:]+unicode[:1]),
                ('unpaired', surrogate, [v ^ 1 for v in surrogate])]:
            rows.append(dict(Name=f'{name}-{length}', First=a, Second=b,
                Calls={8:32768, 64:1024, 256:64}[length]))
    edge = [i*257 & 65535 for i in range(257)]
    for name, a, b in [('empty-empty', [], []), ('empty-first', [], edge), ('empty-second', edge, [])]:
        rows.append(dict(Name=name, First=a, Second=b, Calls=32768))
    long = [i*257 & 65535 for i in range(1024)]
    for name, a, b in [('asymmetric-long-first', long, long[:16]), ('asymmetric-long-second', long[:16], long)]:
        rows.append(dict(Name=name, First=a, Second=b, Calls=512))
    return rows


def reference(a, b):
    # Generator convenience only; analyzer independently uses a full matrix.
    row = list(range(len(b)+1))
    for i, x in enumerate(a, 1):
        next_row = [i]
        for j, y in enumerate(b, 1):
            next_row.append(min(row[j]+1, next_row[-1]+1, row[j-1]+(x != y)))
        row = next_row
    return row[-1]


def collect(output):
    repo = Path(__file__).resolve().parent.parent
    output = output.resolve()
    output.mkdir(parents=True, exist_ok=False)
    commands = []
    def save(name, value):
        path = output/name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(value, indent=2, ensure_ascii=False)+'\n', encoding='utf-8')
    def run(args, log):
        args = [str(x) for x in args]
        target = output/log
        target.parent.mkdir(parents=True, exist_ok=True)
        started = datetime.now(timezone.utc).isoformat()
        with target.open('xb') as file:
            process = subprocess.Popen(args, cwd=repo, stdout=file, stderr=subprocess.STDOUT)
            code = process.wait()
        item = dict(Arguments=args, Log=log, PID=process.pid, ExitCode=code, StartedAt=started,
            CompletedAt=datetime.now(timezone.utc).isoformat())
        commands.append(item)
        save('commands.json', commands)
        print(f'{log}: exit {code}', flush=True)
        if code:
            raise RuntimeError(f'{log}: exit {code}; failed batch preserved')
        return target.read_text(encoding='utf-8-sig', errors='replace')

    parent = repo/PARENT
    inherited = json.loads(run([sys.executable, '-X', 'utf8', parent/'sources/eng/verify-fastenshtein.py',
        parent, '--worktree'], 'preflight/parent-verification.json'))
    save('inherited.json', inherited)
    for name in SOURCES:
        target = output/'sources'/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(repo/name, target)
    (output/'native').mkdir()
    for name in ('sharpest', 'rust'):
        shutil.copyfile(parent/f'native/release/{name}.dll', output/f'native/{name}.dll')

    rows = corpus()
    packed = bytearray(struct.pack('<i', len(rows)))
    for row in rows:
        row['Expected'] = reference(row['First'], row['Second'])
        for key in ('First', 'Second'):
            values = row[key]
            packed += struct.pack('<i'+'H'*len(values), len(values), *values)
        packed += struct.pack('<ii', row['Calls'], row['Expected'])
    (output/'inputs.bin').write_bytes(packed)
    save('inputs.json', rows)
    save('plan.json', dict(PrimaryBaseline='Rust', Carrier='Native', Processes=7, Samples=12, Warmups=10,
        Cases=20, OverallCaseIndices=list(range(15))+[18, 19], ComparisonFamily=21,
        ProcessStatistic='median of 12 paired sample log(SharpestTicks/RustTicks)',
        OverallStatistic='equal-weight mean of 17 nonempty case log ratios per process',
        Bootstrap='all 7^7 ordered process resamples; multinomial composition weights',
        Bounds='Bonferroni one-sided 95% lower and upper; family of 20 cases and overall',
        ExploratoryOverallUpperLimit=1.10, ExplainIndividualPointRatioAbove=1.25,
        TimingIncludes='dynamic C ABI call, module checks, algorithm, allocation/free and output store',
        TimingExcludes='startup, loading, decoding, warmup, heap hooks, validation, serialization',
        CPUCounters='Windows 100 ns units, quantized; zeros retained',
        ProcessMemoryMeasured=False, BuildCostsMeasured=False, GCComparisonMeasured=False,
        FullAcceptance=False, FreshFullCompilerRegression=False))
    run(['rustc', '-vV'], 'tools/rust.txt')
    run(['dotnet', '--info'], 'tools/dotnet.txt')
    run(['pwsh', '-NoProfile', '-Command', 'Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors | ConvertTo-Json'], 'tools/cpu.json')
    run(['powercfg', '/getactivescheme'], 'tools/power.txt')
    (output/'host').mkdir()
    run(['rustc', 'benchmarks/fastenshtein/cost-host/main.rs', '--edition=2024', '--target',
        'x86_64-pc-windows-msvc', '-C', 'opt-level=2', '-C', 'target-cpu=x86-64', '-C', 'panic=abort',
        '-C', 'debuginfo=1', '-o', output/'host/paired-host.exe'], 'tools/native-host-build.txt')
    run(['dotnet', 'restore', 'benchmarks/fastenshtein/heap-host', '--locked-mode'], 'tools/heap-restore.txt')
    run(['dotnet', 'build', 'benchmarks/fastenshtein/heap-host', '-c', 'Release', '--no-restore',
        '-o', output/'heap-host'], 'tools/heap-build.txt')
    busy = json.loads(run(['pwsh', '-NoProfile', '-Command',
        '$p=@(Get-Process -Name dotnet,rustc,clang,clang-cl,link,msbuild,testhost,vstest.console -ErrorAction SilentlyContinue | Select-Object ProcessName,Id); ConvertTo-Json -InputObject $p -Compress'],
        'preflight/busy-tools.json'))
    if busy:
        raise RuntimeError('Compiler/test process present; no formal timings collected')
    # This file is written before any timing worker starts. No auto-rerun or selection.
    save('preflight/ready.json', dict(At=datetime.now(timezone.utc).isoformat(),
        InputsSHA256=sha(output/'inputs.bin'), PlanSHA256=sha(output/'plan.json'),
        HostSHA256=sha(output/'host/paired-host.exe'), NativeSHA256={n:sha(output/f'native/{n}.dll') for n in ('sharpest', 'rust')}))
    for index in range(7):
        path = output/f'timing/{index}.bin'
        path.parent.mkdir(exist_ok=True)
        run([output/'host/paired-host.exe', output/'native/sharpest.dll', output/'native/rust.dll',
            output/'inputs.bin', index, index % 2, path], f'timing/{index}.log')
        with path.with_suffix('.bin.gz').open('xb') as file:
            file.write(gzip.compress(path.read_bytes(), compresslevel=9, mtime=0))
        path.unlink()
    for name in ('Sharpest', 'Rust'):
        run(['dotnet', output/'heap-host/Host.dll', output/f'native/{name.lower()}.dll',
            output/'inputs.bin'], f'heap/{name}.json')

    parent_sources = json.loads((parent/'provenance.json').read_text(encoding='utf-8-sig'))['SourceSHA256']
    if any(sha(repo/name) != value for name, value in parent_sources.items() if not name.endswith('.md')):
        raise ValueError('Inherited compiler/module inputs changed during collection')
    if any(sha(repo/name) != sha(output/'sources'/name) for name in SOURCES):
        raise ValueError('Measurement sources changed during collection')
    images = [p for folder in ('native', 'host', 'heap-host') for p in (output/folder).rglob('*') if p.is_file()]
    save('provenance.json', dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False,
        FreshFullCompilerRegression=False, TimingMeasured=True, NativeHeapMeasured=True,
        ProcessMemoryMeasured=False, BuildCostsMeasured=False, GCComparisonMeasured=False,
        ParentArchive=PARENT, ParentManifestSHA256=sha(parent/'archive.json'),
        SourceSHA256={name:sha(output/'sources'/name) for name in SOURCES},
        ImageSHA256={p.relative_to(output).as_posix():sha(p) for p in images},
        RecordedDirectory=str(output), Commands=commands))
    run([sys.executable, '-X', 'utf8', output/'sources/eng/analyze-fastenshtein-costs.py', output,
        '--worktree', '--damage-checks', '--save'], 'verification/ordinary.txt')
    # run() appends its own entry; finalize Commands before the final independent check.
    provenance = json.loads((output/'provenance.json').read_text(encoding='utf-8'))
    provenance['Commands'] = commands
    save('provenance.json', provenance)
    print('Collected one formal batch. Run the independent analyzer again after documentation/sealing.', flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    collect(parser.parse_args().directory)
