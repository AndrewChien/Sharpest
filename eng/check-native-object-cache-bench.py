"""Read-only verification and descriptive summary of native-object-cache-bench.py output."""
from pathlib import Path
import argparse, ctypes, hashlib, json, math, re, runpy, statistics

ROOT = Path(__file__).resolve().parents[1]
TIMINGS = runpy.run_path(str(ROOT / 'eng/check-build-timings.py'))
STATUS = re.compile(r'native-object-cache: ([a-z-]+); hits=(\d); misses=(\d); stored=(True|False); store-failure=([a-z-]+)')


def require(condition, message):
    if not condition:
        raise ValueError(message)


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def smoke(path, task):
    library = ctypes.CDLL(str(path))
    try:
        if task == 'tiny':
            function = library.read
            function.argtypes = [ctypes.c_int32]
            function.restype = ctypes.c_int32
            values = [-2147483648, -1, 0, 22, 2147483647]
            results = [function(value) for value in values]
            require(results == [ctypes.c_int32(value + 1).value for value in values], 'Tiny actual DLL behavior')
            return results
        function = library.csv_scan
        function.argtypes = [ctypes.POINTER(ctypes.c_uint16)] + [ctypes.c_int32] * 10
        function.restype = ctypes.c_int32
        results = []
        for text in ['', 'a,b\r\nc,d\r\n', '"a,b","c""d"\r\nx,y', '中,😀\r\n']:
            raw = text.encode('utf-16-le')
            length = len(raw) // 2
            data = (ctypes.c_uint16 * length).from_buffer_copy(raw)
            for mode in [0, 1]:
                results.append(function(data, length, mode, 44, 34, 34, 0, -1, 1, max(1, length), 0))
        return results
    finally:
        kernel = ctypes.WinDLL('kernel32', use_last_error=True)
        kernel.FreeLibrary.argtypes = [ctypes.c_void_p]
        require(kernel.FreeLibrary(library._handle) != 0, 'Unload smoke DLL')


def verify(root):
    plan = load(root / 'plan.json')
    manifest = load(root / 'manifest.json')
    for name, expected in manifest.items():
        path = (root / name).resolve()
        require(path.is_relative_to(root.resolve()), 'Manifest path scope')
        require(hashlib.sha256(path.read_bytes()).hexdigest().upper() == expected, 'Fingerprint: ' + name)
    records = load(root / 'records.json')
    modes, blocks = plan['Modes'], plan['Blocks']
    require(len(records) == 4 * blocks * len(modes), 'Complete measured matrix')
    identities, results, rows = set(), {}, []
    for task in ['tiny', 'csv']:
        for profile in ['dev', 'release']:
            grouped = {}
            for mode in modes:
                selected = sorted((r for r in records if (r['Task'], r['Profile'], r['Mode']) == (task, profile, mode)), key=lambda r: r['Block'])
                require([r['Block'] for r in selected] == list(range(blocks)), 'Complete independent process blocks')
                grouped[mode] = selected
                for record in selected:
                    index = record['Block']
                    saved = root / 'records' / task / profile / f'{index}-{mode}'
                    require(load(saved / 'build.json') == record, 'Raw record identity')
                    for extension, expected in record['Outputs'].items():
                        require(hashlib.sha256((saved / ('program' + extension)).read_bytes()).hexdigest().upper() == expected, 'Per-build payload')
                    require(record['ExitCode'] == 0 and record['Diagnostic'] is False, 'Successful uninstrumented build')
                    require('--timings' not in record['Arguments'], 'No timings instrumentation')
                    identity = (record['PID'], record['StartedAt'])
                    require(identity not in identities, 'Distinct process identity')
                    identities.add(identity)
                    for metric in ['WallNs', 'MainProcessCpu100ns', 'MainProcessPeakWorkingSetBytes', 'MainProcessPeakPagefileBytes']:
                        require(type(record[metric]) is int and record[metric] > 0, 'Positive process metrics')
                    states = STATUS.findall((root / 'logs' / task / profile / f'{index}-{mode}/build.log').read_text(encoding='utf-8-sig'))
                    if mode in ['miss', 'hit']:
                        expected = ('hit', '1', '0', 'False', 'none') if mode == 'hit' else ('not-found', '0', '1', 'True', 'none')
                        require(states == [expected], 'Actual measured cache branch')
                        state = record['Cache']
                        require((state['Reason'], str(state['Hits']), str(state['Misses']), str(state['Stored']), state['StoreFailure']) == expected, 'Cache record identity')
                    else:
                        require(states == [] and 'Cache' not in record, 'No Sharpest cache for this mode')
                output = root / 'outputs' / task / profile / mode / 'program.dll'
                behavior = smoke(output, task)
                results[(task, profile, mode)] = behavior
                for record in selected:
                    saved = root / 'records' / task / profile / f'{record["Block"]}-{mode}' / 'program.dll'
                    require(smoke(saved, task) == behavior, 'Every measured actual DLL behavior')
            expected = grouped['disabled'][0]['Outputs']
            for mode in [m for m in modes if not m.startswith('rust')]:
                require(all(record['Outputs'] == expected for record in grouped[mode]), 'Parent/disabled/miss/hit exact IR, snapshot, object and DLL')
            baseline = results[(task, profile, 'rust-clean')]
            require(all(results[(task, profile, mode)] == baseline for mode in modes), 'Rust primary behavior comparison')
            medians = {}
            for mode in modes:
                selected = grouped[mode]
                medians[mode] = dict(WallMs=statistics.median(r['WallNs'] / 1e6 for r in selected),
                    MainCpuMs=statistics.median(r['MainProcessCpu100ns'] / 1e4 for r in selected),
                    MainPeakWorkingSetBytes=statistics.median(r['MainProcessPeakWorkingSetBytes'] for r in selected),
                    MainPeakPagefileBytes=statistics.median(r['MainProcessPeakPagefileBytes'] for r in selected))
            pairs = [('hit', 'disabled'), ('miss', 'disabled'), ('disabled', 'rust-clean'), ('hit', 'rust-incremental')]
            if 'parent' in modes:
                pairs.append(('disabled', 'parent'))
            ratios = {a + '/' + b: math.exp(statistics.mean(math.log(x['WallNs'] / y['WallNs']) for x, y in zip(grouped[a], grouped[b]))) for a, b in pairs}
            rows.append(dict(Task=task, Profile=profile, Medians=medians, PairedGeomeanWallRatios=ratios))
    diagnostics = load(root / 'diagnostic-builds.json')
    require(len(diagnostics) == 12, 'Separate diagnostics matrix')
    for record in diagnostics:
        task, profile, mode = (record[k] for k in ['Task', 'Profile', 'Mode'])
        path = root / 'diagnostics' / task / profile / f'{mode}.json'
        TIMINGS['verify'](path)
        cache = load(path)['Cache']
        require(cache['Reason'] == {'disabled': 'disabled', 'miss': 'not-found', 'hit': 'hit'}[mode], 'Diagnostic cache reason')
    return dict(VerifiedFingerprints=len(manifest), MeasuredBuilds=len(records), Diagnostics=12,
                Summary='Descriptive seven-block paired observations; no statistical significance or whole-language build acceptance claim.',
                Metrics=plan['Metrics'], Rows=rows)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--output', type=Path)
    args = parser.parse_args()
    result = json.dumps(verify(args.directory.resolve()), ensure_ascii=False, indent=2) + '\n'
    if args.output:
        args.output.write_text(result, encoding='utf-8')
        print('Verified native object cache build experiment')
    else:
        print(result)
