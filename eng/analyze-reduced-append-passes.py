"""Replay reduced-pass correctness, unchanged runtime images and backend costs."""
import argparse
from datetime import datetime
from functools import lru_cache
import gzip
import hashlib
import json
import math
from pathlib import Path
import re
import runpy
import statistics
import xml.etree.ElementTree as ET

SUITES = ('shared', 'independent')
NAMES = ('Candidate', 'Current', 'NoLate')
MODULES = tuple(f'{kind}-{n}' for kind in ('scalar', 'dynamic') for n in (1, 8, 32))
FAMILY = 32
SCOPE = 'Reduced late append passes versus frozen production pipeline; exact runtime images and separate LLVM backend costs. No new runtime timing or process-memory claim.'


def require(condition, message):
    if not condition: raise ValueError(message)


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def read(path):
    raw = path.read_bytes()
    return json.loads(gzip.decompress(raw) if path.suffix == '.gz' else raw.decode('utf-8-sig'))


@lru_cache(None)
def helper(path): return runpy.run_path(str(path))


def inputs(root, initialize=False):
    baseline = root / 'baselines/backend-inputs'
    source = (baseline / 'dynamic-1.ll').read_text(encoding='utf-8-sig')
    match = re.search(r'^define internal i32 @s4\(i32 %a0, i32 %a1\) \{.*?^\}', source, re.M | re.S)
    require(match is not None and '; LengthKernels.Run' in source[:match.start()][-100:], 'independent input function')
    export = re.search(r'^define i32 @sharpest_export_run0\(.*?^\}\s*$', source, re.M | re.S)
    require(export is not None, 'independent input export')
    result = {}
    for suite in SUITES:
        for key in MODULES:
            data = (baseline / (key + '.ll')).read_bytes()
            if suite == 'independent' and key.startswith('dynamic-'):
                functions = []
                for index in range(int(key.split('-')[1])):
                    function = match[0].replace('@s4(', f'@independent{index}(', 1).replace(') {', ') noinline {', 1)
                    head, body = function.split('entry:', 1)
                    body = body.replace('%a0', '%independent_count')
                    functions.append(head + f'entry:\n  %independent_count = add i32 %a0, {index}' + body)
                    functions.append(f'define i32 @sharpest_export_independent{index}(i32 %a0, i32 %a1) {{\n  %result = call i32 @independent{index}(i32 %a0, i32 %a1)\n  ret i32 %result\n}}')
                data = (source[:export.start()] + '\n'.join(functions) + '\n').encode('utf-8')
            path = root / suite / 'backend-inputs' / (key + '.ll')
            if initialize:
                path.parent.mkdir(parents=True, exist_ok=True)
                require(not path.exists(), 'input already exists'); path.write_bytes(data)
            require(path.read_bytes() == data, 'backend input: ' + suite + '/' + key)
            result[suite, key] = sha(path)
    return result


def analyze(root, worktree=None, prepared=False):
    root = root.resolve()
    require(FAMILY == len(SUITES) * 2 * (len(MODULES) + 2), 'family size')
    if (root / 'archive.json').exists():
        seal = read(root / 'archive.json')['SHA256']
        require(set(seal) == {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()} - {'archive.json'}, 'archive coverage')
        for name, value in seal.items(): require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root / name) == value, 'archive: ' + name)
    origin = read(root / 'origin.json')
    require((origin['PrimaryBaseline'], origin['FullAcceptance'], origin['CompilerChanged'], origin['Scope']) == ('Rust', False, True, SCOPE), 'scope')
    sources = origin['SourcesSHA256']; scoped = read(root / 'baselines/scoped.json')['SHA256']; varied = read(root / 'baselines/varying.json')['SHA256']
    require(sha(root / 'baselines/scoped-origin.json') == scoped['origin.json'], 'toolchain baseline')
    def tools(record): return {Path(row['Path'].replace('\\', '/')).name: row['SHA256'] for row in record['Tools']}
    require(tools(origin) == tools(read(root / 'baselines/scoped-origin.json')), 'toolchain fingerprints')
    required = {'src/Sharpest.Compiler/NativeLlvm.cs', 'eng/analyze-reduced-append-passes.py', 'eng/measure-reduced-append-passes.ps1', 'eng/test-reduced-pass-evidence.py',
                'eng/analyze-string-append-costs.py', 'eng/analyze-small-copy.py', 'eng/analyze-append-lengths.py', 'eng/analyze-varying-append.py', 'eng/verify-stack-probes.py'}
    require(required <= sources.keys(), 'source coverage')
    for name, value in sources.items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root / 'sources' / name) == value, 'source: ' + name)
        if worktree: require(sha(worktree / name) == value, 'worktree: ' + name)
    compiler = {name: value for name, value in sources.items() if name.startswith('src/')}
    require(set(compiler) == {name.removeprefix('sources/') for name in scoped if name.startswith('sources/src/')}, 'compiler source coverage')
    for name, value in compiler.items():
        if name != 'src/Sharpest.Compiler/NativeLlvm.cs': require(value == scoped['sources/' + name], 'unrelated compiler change: ' + name)
    require(sha(root / 'baselines/NativeLlvm.cs') == scoped['sources/src/Sharpest.Compiler/NativeLlvm.cs'], 'baseline native source')
    baseline_native = (root / 'baselines/NativeLlvm.cs').read_bytes()
    require(baseline_native.count(b'function(loop-mssa(simple-loop-unswitch<nontrivial>),instsimplify,correlated-propagation,sccp,simplifycfg,loop(loop-deletion),simplifycfg)') == 1 and
            (root / 'sources/src/Sharpest.Compiler/NativeLlvm.cs').read_bytes() ==
            baseline_native.replace(b'function(loop-mssa(simple-loop-unswitch<nontrivial>),instsimplify,correlated-propagation,sccp,simplifycfg,loop(loop-deletion),simplifycfg)', b'function(loop-mssa(simple-loop-unswitch<nontrivial>),instsimplify,correlated-propagation,simplifycfg,loop(loop-deletion))'), 'only the late pass sequence may change')
    for path in (root / 'baselines/backend-inputs').glob('*'):
        require(sha(path) == varied['backend-inputs/' + path.name], 'baseline input: ' + path.name)
    input_hashes = inputs(root)
    for label, count in (('full', 5619), ('focused', 127)):
        counters = next(x for x in ET.parse(root / f'regression/{label}.trx').iter() if x.tag.endswith('Counters')).attrib
        require(int(counters['total']) == int(counters['passed']) == count and counters['failed'] == counters['notExecuted'] == '0', 'regression: ' + label)
    require('验证通过：构建、回归套件与原生示例。' in (root / 'regression/full.log').read_text(encoding='utf-8-sig') and len(list((root / 'regression/examples').glob('*.exe'))) == 26, 'native examples')
    for path in (root / 'regression/examples').glob('*.exe'):
        require(sha(path) == scoped['regression/examples/' + path.name], 'example image parity: ' + path.name)
    append = helper(root / 'sources/eng/analyze-string-append-costs.py'); guards = helper(root / 'sources/eng/analyze-small-copy.py')
    lengths = helper(root / 'sources/eng/analyze-append-lengths.py'); varying = helper(root / 'sources/eng/analyze-varying-append.py')
    PE = helper(root / 'sources/eng/verify-stack-probes.py')['PE']
    identities, timeline, sampling_timeline, clocks, runtimes = set(), [], [], set(), set()
    candidate_compiler = sha(root / 'shared/host/Candidate/Sharpest.Compiler.dll')
    parent_compiler = sha(root / 'shared/host/Current/Sharpest.Compiler.dll')
    require(parent_compiler == varied['host/current/Sharpest.Compiler.dll'] and candidate_compiler != parent_compiler, 'compiler controls')

    def load(path, mode, name, index, host, candidate=True, passes=None):
        data = read(path)
        require((data['PrimaryBaseline'], data['FullAcceptance'], data['Mode'], data['Implementation'], data['ProcessIndex']) == ('Rust', False, mode, name, index), 'worker identity')
        require(data['HostSHA256'] == sha(host) and data['CompilerSHA256'] == (candidate_compiler if candidate else parent_compiler), 'worker assemblies')
        require(data['TieredCompilation'] == data['TieredPGO'] == '0' and data['ServerGC'] is False and data.get('RequestedPasses') == passes, 'worker configuration')
        identity = data['PID'], data['ProcessStartUtc']; require(type(data['PID']) is int and data['PID'] > 0 and identity not in identities, 'process identity'); identities.add(identity)
        start, recorded, end = (datetime.fromisoformat(data[key]) for key in ('ProcessStartUtc', 'RecordedAt', 'CompletedAt'))
        require(all(t.tzinfo for t in (start, recorded, end)) and start <= recorded < end, 'worker timestamps'); timeline.append((recorded, end))
        require(type(data['StopwatchFrequency']) is int and data['StopwatchFrequency'] > 0 and data['HostRuntime'].startswith('.NET '), 'worker clock/runtime')
        clocks.add(data['StopwatchFrequency']); runtimes.add(data['HostRuntime']); return data

    runtime = {}
    for suite, stem, host in (('fixed', 'append', 'SmallCopyBench.dll'), ('dynamic', 'length', 'LengthBench.dll'), ('varying', 'render', 'VaryingAppendBench.dll')):
        directory = root / 'runtime' / suite
        binary = directory / f'native/Candidate/O2/{stem}.dll'
        require(binary.read_bytes() == (directory / f'native/Current/{stem}.dll').read_bytes(), 'runtime image parity: ' + suite)
        prefix = ('fixed/native/Candidate/O2/append.dll' if suite == 'fixed' else 'dynamic/native/Candidate/O2/length.dll' if suite == 'dynamic' else 'native/Current/O2/render.dll')
        rust_prefix = ('fixed/native/Rust/append.dll' if suite == 'fixed' else 'dynamic/native/Rust/O2/length.dll' if suite == 'dynamic' else 'native/Rust/O2/render.dll')
        baseline = varied if suite == 'varying' else scoped
        require(sha(binary) == baseline[prefix] and sha(directory / f'native/Rust/{stem}.dll') == baseline[rust_prefix], 'runtime controls')
        built = load(directory / 'build.json.gz', 'build', 'Candidate', -1, directory / 'host' / host)
        checked = load(directory / 'check.json.gz', 'check', 'Candidate', -1, directory / 'host' / host)
        outputs = buffers = heaps = 0
        if suite == 'fixed':
            require([r['Level'] for r in built['Builds']] == [r['Level'] for r in checked['Observations']] == ['O0', 'O2'], 'fixed levels')
            for b, observation in zip(built['Builds'], checked['Observations']):
                native_directory = directory / 'native/Candidate' / b['Level']
                require(b['BinarySHA256'] == observation['BinarySHA256'] == sha(native_directory / 'append.dll') and b['ObjectSHA256'] == sha(native_directory / 'append.obj'), 'fixed image')
                require(b['GuardSHA256'] == observation['GuardSHA256'] == sha(native_directory / 'guard.dll'), 'guard image')
                pending = {(name, count, kind) for name in append['EXPORTS'] for count in ((*range(13), 16) if name == 'self_append' else (*range(130), 191, 192, 193, 255, 256, 257, 511, 512, 513, 1024, 4096)) for kind in range(4)}
                for row in observation['Strings']['Outputs']:
                    case = row['Export'], row['Count'], row['Kind']; require(case in pending and row['Actual'] == append['oracle'](*case), 'fixed output'); pending.remove(case); outputs += 1
                require(not pending, 'fixed output coverage')
                report = observation['Buffers']; require(report['PageBytes'] == 4096 and report['NullZeroLengthCalls'] == 1, 'guard protocol')
                pending = {(n, a, b, side, 'separate') for n in guards['LENGTHS'] for a in range(16) for b in range(16) for side in range(2)} | {(n, a, a, side, mode) for n in guards['LENGTHS'] for a in range(16) for side in range(2) for mode in ('following', 'preceding')}
                for row in report['Rows']:
                    case = row['Length'], row['SourceOffset'], row['DestinationOffset'], row['Side'], row['Mode']; require(case in pending and row['SHA256'] == guards['expected_buffer'](*case), 'guard output'); pending.remove(case); buffers += 1
                require(not pending, 'guard coverage')
        else:
            api = lengths if suite == 'dynamic' else varying
            expected = {'O0/' + stem + '.dll', 'O2/' + stem + '.dll'} | ({row[0] + '.exe' for row in lengths['MEMORY']} if suite == 'dynamic' else set())
            require(set(built['Binaries']) == expected, 'build coverage')
            for name, value in built['Binaries'].items(): require(sha(directory / 'native/Candidate' / name) == value, 'build image')
            pending = {(level, count, length) for level in ('O0', 'O2') for count in lengths['COUNTS'] for length in lengths['CHECK_LENGTHS']} if suite == 'dynamic' else {(level, count, profile) for level in ('O0', 'O2') for count in varying['CHECK_COUNTS'] for profile in range(4)}
            for row in checked['Rows']:
                case = row['Level'], row['Count'], row['Length' if suite == 'dynamic' else 'Profile']
                require(case in pending and row['Actual'] == api['oracle'](*case[1:]) and row['BinarySHA256'] == sha(directory / f'native/Candidate/{case[0]}/{stem}.dll'), 'runtime output'); pending.remove(case); outputs += 1
            require(not pending, 'runtime output coverage')
            heap = load(directory / 'heap.json.gz', 'heap', 'Candidate', -1, directory / 'host' / host); require(heap['BinarySHA256'] == sha(binary), 'heap image')
            pending = ({(n, length) for n in (0, 1, 257, 4096) for length in lengths['LENGTHS']} | {(n, length) for _, n, length in lengths['MEMORY'] if n}) if suite == 'dynamic' else {(n, profile) for n in (0, 1, 2, 7, 8, 9, 257, 4096) for profile in range(4)}
            for row in heap['Rows']:
                case = row['Count'], row['Length' if suite == 'dynamic' else 'Profile']; observation = row['Observation']
                require(case in pending and observation['Output'] == api['oracle'](*case), 'heap output'); pending.remove(case); heaps += 1
                for name, value in api['heap_oracle'](*case).items(): require(observation[name] == value, 'heap request: ' + name)
                require(observation['PeakLiveHeapBytes'] >= observation['PeakLiveRequestedBytes'], 'heap extent')
            require(not pending, 'heap coverage')
        image = PE(binary); require(image.imports() == ['KERNEL32.DLL'], 'native imports')
        runtime[suite] = dict(IdenticalToCurrent=True, SHA256=sha(binary), Bytes=len(image.data), VerifiedOutputs=outputs, VerifiedGuardBuffers=buffers, VerifiedHeapObservations=heaps)

    def bounds(logs):
        values = sorted((math.exp(sum(n * x for n, x in zip(counts, logs)) / 7), weight) for counts, weight in append['weights']())
        def at(rank):
            total = 0
            for value, weight in values:
                total += weight
                if total > rank: return value
            raise ValueError('bootstrap rank')
        return dict(Estimate=math.exp(statistics.mean(logs)), Lower=at(math.floor(.05 / FAMILY * 7 ** 7)), Upper=at(math.ceil((1 - .05 / FAMILY) * 7 ** 7) - 1))

    result = dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=True, Scope=SCOPE, BonferroniFamilySize=FAMILY, FullRegressionPassed=5619, FocusedPassed=127, Runtime=runtime, Backend={})
    for suite in SUITES:
        directory = root / suite; hashes = {}; medians = {}; gc = []
        for name in ('Candidate', 'Current'):
            require(sha(directory / f'host/{name}/Sharpest.Compiler.dll') == (candidate_compiler if name == 'Candidate' else parent_compiler), 'suite compiler')
            require(sha(directory / f'host/{name}/VaryingAppendBench.dll') == varied['host/current/VaryingAppendBench.dll'], 'frozen backend host')
        order = []
        for index in range(7):
            sequence = [NAMES[(index + j) % 3] for j in range(3)]
            if index % 2: sequence.reverse()
            order += [dict(ProcessIndex=index, Implementation=name) for name in sequence]
        if not prepared: require(read(directory / 'backend-sampling/order.json') == order, 'backend order')
        workers = [dict(ProcessIndex=-1, Implementation=name) for name in NAMES] + ([] if prepared else order)
        for item in workers:
            index, name = item['ProcessIndex'], item['Implementation']; host_name = 'Current' if name == 'Current' else 'Candidate'
            path = directory / (f'preflight-{name}.json.gz' if index < 0 else f'backend-sampling/{index}-{name}.json.gz')
            data = load(path, 'backend', name, index, directory / f'host/{host_name}/VaryingAppendBench.dll', name != 'Current', 'default<O2>' if name == 'NoLate' else None)
            if index >= 0: sampling_timeline.append(timeline[-1])
            require(data['WarmupsPerCase'] == 2 and data['SamplesPerCase'] == 5, 'backend protocol')
            pending = {(key, sample) for key in MODULES for sample in range(5)}; times = {}
            for row in data['Rows']:
                key, sample = row['Module'], row['Index']; require((key, sample) in pending, 'backend sample coverage'); pending.remove((key, sample))
                codegen = (directory / f'backend/{index}-{name}/{key}.codegen.ll').read_text(encoding='utf-8')
                reference = directory / f'backend/-1-{name}/{key}.codegen.ll'
                require(codegen == reference.read_text(encoding='utf-8'), 'deterministic optimized IR')
                selected = sum('!sharpest.dynamic.append' in f for f in re.findall(r'^define .*?^\}', codegen, re.M | re.S))
                expected = (1 if suite == 'shared' else int(key.split('-')[1])) if key.startswith('dynamic-') else 0
                require(row['SelectedFunctions'] == selected == expected, 'selected function coverage')
                obj = directory / f'backend/{index}-{name}/{key}-{sample}.obj'
                require(row['InputSHA256'] == input_hashes[suite, key] and row['ObjectSHA256'] == sha(obj) and row['ObjectBytes'] == obj.stat().st_size > 0, 'backend artifact')
                require(type(row['ElapsedTicks']) is int and row['ElapsedTicks'] > 0 and type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes'] >= 0 and len(row['ManagedCollections']) == 3 and all(type(n) is int and n >= 0 for n in row['ManagedCollections']), 'backend counters')
                hashes.setdefault((name, key), set()).add(sha(obj)); times.setdefault(key, []).append(row['ElapsedTicks'] / data['StopwatchFrequency'] * 1e3)
                if index >= 0 and any(row['ManagedCollections']): gc.append(dict(**item, Module=key, SampleIndex=sample, Collections=row['ManagedCollections']))
            require(not pending, 'missing backend sample')
            if index >= 0:
                for key, values in times.items(): medians[name, index, key] = statistics.median(values)
        require(all(len(h) == 1 for h in hashes.values()), 'deterministic objects')
        require(all(hashes['Candidate', key] == hashes['Current', key] for key in MODULES), 'backend object parity')
        ir_identical = all((directory / f'backend/-1-Candidate/{key}.codegen.ll').read_bytes() == (directory / f'backend/-1-Current/{key}.codegen.ll').read_bytes() for key in MODULES)
        require(all(hashes['Candidate', key] == hashes['NoLate', key] for key in MODULES if key.startswith('scalar-')), 'scalar object parity')
        outcome = dict(ObjectsIdenticalToCurrent=True, CodegenIdenticalToCurrent=ir_identical, ObjectHashes={name: {key: next(iter(hashes[name, key])) for key in MODULES} for name in NAMES})
        if not prepared:
            comparisons = {}
            for other in ('Current', 'NoLate'):
                logs = {key: [math.log(medians['Candidate', i, key] / medians[other, i, key]) for i in range(7)] for key in MODULES}
                comparisons['Candidate/' + other] = dict(Cases=[dict(Module=key, **bounds(logs[key])) for key in MODULES], Aggregates={kind: bounds([statistics.mean(logs[f'{kind}-{n}'][i] for n in (1, 8, 32)) for i in range(7)]) for kind in ('scalar', 'dynamic')})
            outcome.update(Comparisons=comparisons, BatchesWithManagedCollections=gc, ProcessMediansMs={name: [[medians[name, i, key] for i in range(7)] for key in MODULES] for name in NAMES})
        result['Backend'][suite] = outcome
    require(len(identities) == (14 if prepared else 56) and len(clocks) == len(runtimes) == 1, 'worker coverage')
    timeline.sort(); require(all(a[1] <= b[0] for a, b in zip(timeline, timeline[1:])), 'overlapping workers')
    require(all(a[1] <= b[0] for a, b in zip(sampling_timeline, sampling_timeline[1:])), 'actual sampling order')
    if not prepared and (root / 'analysis.json').exists(): require(read(root / 'analysis.json') == json.loads(json.dumps(result)), 'stored analysis')
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__); parser.add_argument('directory', type=Path); parser.add_argument('--worktree', type=Path)
    parser.add_argument('--prepared', action='store_true'); parser.add_argument('--save', action='store_true'); parser.add_argument('--initialize-inputs', action='store_true'); args = parser.parse_args()
    if args.initialize_inputs: inputs(args.directory.resolve(), initialize=True)
    else:
        require(not (args.prepared and args.save), 'cannot seal partial evidence')
        root = args.directory.resolve(); result = analyze(root, args.worktree.resolve() if args.worktree else None, args.prepared)
        if args.save:
            require(not (root / 'archive.json').exists(), 'archive exists')
            (root / 'analysis.json').write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
            (root / 'archive.json').write_text(json.dumps(dict(SHA256={p.relative_to(root).as_posix(): sha(p) for p in sorted(root.rglob('*')) if p.is_file()}), indent=2) + '\n', encoding='utf-8')
        print(json.dumps(result, ensure_ascii=False, indent=2))
