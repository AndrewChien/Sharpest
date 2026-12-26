"""Measure opt-in native object caching on small and actual CsvRow builds (Windows x64).

Use a fresh output directory. No historical benchmark archive is required. A frozen
parent CLI host directory can be supplied separately. Raw outputs stay outside Git.
"""
from pathlib import Path
from datetime import datetime, timezone
import argparse, ctypes, hashlib, json, random, re, shutil, subprocess, time
from ctypes import wintypes

ROOT = Path(__file__).resolve().parents[1]
MODULES = [f'modules/TinyCsvParser/{name}.sp' for name in
           ['CsvMappingError', 'CsvFieldRange', 'CsvOptions', 'CsvTokenizer', 'CsvBufferReader', 'CsvRow']]
CSV = ['lib/Sharpest.Text/Utf16String.sp', *MODULES, 'benchmarks/csv-row-scan/Kernels.sp']
STATUS = re.compile(r'native-object-cache: ([a-z-]+); hits=(\d); misses=(\d); stored=(True|False); store-failure=([a-z-]+)')


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def save(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')


class Memory(ctypes.Structure):
    _fields_ = [('cb', wintypes.DWORD), ('PageFaultCount', wintypes.DWORD)] + [
        (name, ctypes.c_size_t) for name in ['PeakWorkingSetSize', 'WorkingSetSize',
        'QuotaPeakPagedPoolUsage', 'QuotaPagedPoolUsage', 'QuotaPeakNonPagedPoolUsage',
        'QuotaNonPagedPoolUsage', 'PagefileUsage', 'PeakPagefileUsage', 'PrivateUsage']]


def measure(args, log):
    kernel = ctypes.WinDLL('kernel32', use_last_error=True)
    kernel.GetProcessTimes.argtypes = [wintypes.HANDLE] + [ctypes.POINTER(wintypes.FILETIME)] * 4
    kernel.K32GetProcessMemoryInfo.argtypes = [wintypes.HANDLE, ctypes.POINTER(Memory), wintypes.DWORD]
    log.parent.mkdir(parents=True, exist_ok=True)
    started = datetime.now(timezone.utc).isoformat()
    tick = time.perf_counter_ns()
    with log.open('xb') as stream:
        process = subprocess.Popen(list(map(str, args)), cwd=ROOT, stdout=stream, stderr=subprocess.STDOUT)
        try:
            code = process.wait(timeout=120)
        except subprocess.TimeoutExpired:
            subprocess.run(['taskkill', '/PID', str(process.pid), '/T', '/F'], capture_output=True)
            process.wait()
            raise
    elapsed = time.perf_counter_ns() - tick
    stamps = [wintypes.FILETIME() for _ in range(4)]
    memory = Memory()
    memory.cb = ctypes.sizeof(memory)
    if not kernel.GetProcessTimes(int(process._handle), *[ctypes.byref(t) for t in stamps]):
        raise ctypes.WinError(ctypes.get_last_error())
    if not kernel.K32GetProcessMemoryInfo(int(process._handle), ctypes.byref(memory), memory.cb):
        raise ctypes.WinError(ctypes.get_last_error())
    values = [(t.dwHighDateTime << 32) | t.dwLowDateTime for t in stamps]
    record = dict(Arguments=list(map(str, args)), Log=str(log), PID=process.pid, StartedAt=started,
                  WallNs=elapsed, MainProcessCpu100ns=sum(values[2:]),
                  MainProcessPeakWorkingSetBytes=memory.PeakWorkingSetSize,
                  MainProcessPeakPagefileBytes=memory.PeakPagefileUsage, ExitCode=code)
    if code:
        save(log.with_suffix('.failure.json'), record)
        raise RuntimeError(f'Build failed; preserved {log}')
    text = log.read_text(encoding='utf-8-sig', errors='replace')
    states = STATUS.findall(text)
    if states:
        if len(states) != 1:
            raise ValueError('Expected one actual cache status')
        reason, hits, misses, stored, failure = states[0]
        record['Cache'] = dict(Reason=reason, Hits=int(hits), Misses=int(misses), Stored=stored == 'True', StoreFailure=failure)
    return record


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    parser.add_argument('--parent-host', type=Path)
    parser.add_argument('--blocks', type=int, default=7)
    args = parser.parse_args()
    if args.blocks < 3:
        parser.error('At least three independent process blocks are required')
    root = args.output.resolve()
    root.mkdir(parents=True, exist_ok=False)
    if not hasattr(ctypes, 'WinDLL'):
        raise RuntimeError('Windows x64 metrics are required')
    for name in ['SHARPEST_TARGET_CPU', 'SHARPEST_TARGET_FEATURES', 'SHARPEST_LLVM_PASSES']:
        import os
        if name in os.environ:
            raise RuntimeError(f'Unset {name} before measuring the baseline target')
    current = ROOT / 'src/Sharpest.Cli/bin/Release/net10.0'
    shutil.copytree(current, root / 'host/current')
    if args.parent_host:
        shutil.copytree(args.parent_host, root / 'host/parent')
    for name in [*CSV, 'benchmarks/csv-row-scan/main.rs']:
        target = root / 'sources' / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(ROOT / name, target)
    (root / 'sources/tiny.sp').write_text('static class Program {public static int Read(int value)=>value+1;}', encoding='utf-8')
    (root / 'sources/tiny.rs').write_text('#[unsafe(no_mangle)] pub extern "C" fn read(value:i32)->i32 {value.wrapping_add(1)}', encoding='utf-8')
    rustc = subprocess.check_output(['rustup', 'which', 'rustc'], text=True).strip()
    for name, command in [('dotnet', ['dotnet', '--info']), ('rust', [rustc, '-vV']),
                          ('cpu', ['pwsh', '-NoProfile', '-Command', 'Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors | ConvertTo-Json']),
                          ('power', ['powercfg', '/getactivescheme'])]:
        (root / f'{name}.txt').write_bytes(subprocess.check_output(command, stderr=subprocess.STDOUT))
    modes = ['disabled', 'miss', 'hit', 'rust-clean', 'rust-incremental']
    if args.parent_host:
        modes.insert(0, 'parent')
    save(root / 'plan.json', dict(Blocks=args.blocks, Tasks=['tiny', 'csv'], Profiles=['dev', 'release'], Modes=modes,
        Primary='Rust; clean rustc and explicitly enabled incremental rustc reported separately',
        Cache='OS/tool caches warmed; miss uses a fresh compiler cache; hit uses a seeded cache. No OS cache eviction.',
        Includes='Full process startup, source analysis, optimization, linking and sidecar writes; no --timings instrumentation',
        Metrics='Wall covers child-linker waiting. CPU and peak counters cover the main compiler process only, exclude child linkers.',
        Scope='Two workloads on one Windows host; no frontend query-cache, source-change, large-project or overall build acceptance claim',
        RustCache='-C incremental explicitly enabled and seeded; no claim of internal query-hit counts', Seed=158))

    def build(task, profile, mode, index, diagnostic=False):
        directory = root / 'outputs' / task / profile / mode
        directory.mkdir(parents=True, exist_ok=True)
        output = directory / 'program.dll'
        # These paths remain stable between seeding and measurement.
        cache = root / 'cache' / task / profile / mode
        if mode == 'miss':
            cache /= str(index)
        if mode.startswith('rust'):
            source = root / 'sources' / ('tiny.rs' if task == 'tiny' else 'benchmarks/csv-row-scan/main.rs')
            command = [rustc, source, '--edition=2024', '--crate-type=cdylib', '--crate-name', 'cache_probe',
                       '--target=x86_64-pc-windows-msvc', '-C', 'opt-level=' + ('0' if profile == 'dev' else '2'),
                       '-C', 'panic=abort', '-C', 'target-cpu=x86-64', '-C', 'codegen-units=1',
                       '--emit=link=' + str(output) + ',llvm-ir=' + str(output.with_suffix('.ll'))]
            if mode == 'rust-incremental':
                command += ['-C', 'incremental=' + str(cache)]
        else:
            host = root / 'host' / ('parent' if mode == 'parent' else 'current') / 'sharpest.dll'
            sources = [root / 'sources' / name for name in (['tiny.sp'] if task == 'tiny' else CSV)]
            command = ['dotnet', host, 'build-library', *sources, '--export',
                       'read=Program.Read' if task == 'tiny' else 'csv_scan=CsvRowScan.Scan',
                       '--profile', profile, '-o', output]
            if mode in ['miss', 'hit']:
                command += ['--cache-dir', cache]
            if diagnostic:
                command += ['--timings', root / 'diagnostics' / task / profile / f'{mode}.json']
        record = measure(command, root / 'logs' / task / profile / f'{index}-{mode}' / ('trace.log' if diagnostic else 'build.log'))
        record.update(Task=task, Profile=profile, Mode=mode, Block=index, Diagnostic=diagnostic,
                      Outputs={p.name[len('program'):]: sha(p) for p in [output, output.with_suffix('.ll'), output.with_suffix('.obj'), output.with_suffix('.codegen.ll')] if p.exists()})
        if mode in ['hit', 'miss']:
            expected = 'not-found' if index == 'seed' or mode == 'miss' else 'hit'
            if record.get('Cache', {}).get('Reason') != expected or record['Cache']['StoreFailure'] != 'none':
                save(root / 'unexpected-cache.json', record)
                raise ValueError('Unexpected actual cache state')
        record_directory = root / 'records' / task / profile / f'{index}-{mode}'
        record_directory.mkdir(parents=True, exist_ok=True)
        for extension in record['Outputs']:
            shutil.copyfile(output.with_name('program' + extension), record_directory / ('program' + extension))
        save(record_directory / ('trace.json' if diagnostic else 'build.json'), record)
        return record

    # Warm every path and seed both compilers' caches before independent process blocks.
    preparation = [build(task, profile, mode, 'seed') for task in ['tiny', 'csv'] for profile in ['dev', 'release'] for mode in modes]
    save(root / 'preparation.json', preparation)
    randomizer = random.Random(158)
    records = []
    for block in range(args.blocks):
        configurations = [(task, profile) for task in ['tiny', 'csv'] for profile in ['dev', 'release']]
        randomizer.shuffle(configurations)
        for task, profile in configurations:
            order = modes.copy()
            randomizer.shuffle(order)
            for mode in order:
                records.append(build(task, profile, mode, block))
                save(root / 'records.json', records)
                print(block, task, profile, mode, records[-1]['WallNs'] / 1e6, flush=True)
    # Diagnostics are deliberately outside all measured comparisons.
    diagnostics = [build(task, profile, mode, 'diagnostic', diagnostic=True)
                   for task in ['tiny', 'csv'] for profile in ['dev', 'release'] for mode in ['disabled', 'miss', 'hit']]
    save(root / 'diagnostic-builds.json', diagnostics)
    # Hash immutable inputs plus raw logs/records/outputs. Caches remain disposable local data.
    save(root / 'manifest.json', {p.relative_to(root).as_posix(): sha(p) for name in ['sources', 'host', 'logs', 'records', 'outputs', 'diagnostics']
                                for p in sorted((root / name).rglob('*')) if p.is_file()})
    print('Completed independent process builds:', len(records), flush=True)


if __name__ == '__main__':
    main()
