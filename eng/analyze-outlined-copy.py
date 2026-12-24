"""Replay a shared short-copy candidate against frozen production and Rust controls."""
import argparse
import base64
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
import struct
import xml.etree.ElementTree as ET

IMPLS = ('Candidate', 'Current', 'Rust')
SUITES = ('fixed', 'dynamic', 'varying')
SCOPE = 'Shared noinline short-copy dispatch for unknown suffix lengths; fixed, dynamic and varying Rust controls. No new process-memory claim.'
FAMILY = 166

def require(condition, message):
    if not condition: raise ValueError(message)

def read(path):
    raw = path.read_bytes()
    return json.loads(gzip.decompress(raw) if path.suffix == '.gz' else raw.decode('utf-8-sig'))

def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest().upper()

@lru_cache(None)
def helper(path): return runpy.run_path(str(path))

def analyze(root, worktree=None, prepared=False):
    root = root.resolve()
    if (root / 'archive.json').exists():
        seal = read(root / 'archive.json')['SHA256']
        require(set(seal) == {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()} - {'archive.json'}, 'archive coverage')
        for name, value in seal.items(): require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root / name) == value, 'archive: ' + name)
    origin = read(root / 'origin.json')
    require((origin['PrimaryBaseline'], origin['FullAcceptance'], origin['CompilerChanged'], origin['Scope']) == ('Rust', False, True, SCOPE), 'scope')
    sources = origin['SourcesSHA256']
    require({'src/Sharpest.Compiler/LlvmEmitter.Text.cs', 'src/Sharpest.Compiler/NativeLlvm.cs',
             'tests/Sharpest.Compiler.Tests/SmallStringCopyTests.cs', 'benchmarks/memory-primitives/SmallCopyProbe.cs',
             'benchmarks/strings/AppendKernels.sp', 'benchmarks/strings/AppendProbe.cs', 'benchmarks/strings/host/Program.cs',
             'benchmarks/append-lengths/Kernels.sp', 'benchmarks/append-lengths/kernels.rs', 'benchmarks/append-lengths/Program.cs',
             'benchmarks/varying-append/Kernels.sp', 'benchmarks/varying-append/kernels.rs', 'benchmarks/varying-append/Program.cs',
             'benchmarks/small-copy/Program.cs', 'benchmarks/retained-objects/host/HeapObservation.cs',
             'eng/analyze-string-append-costs.py', 'eng/analyze-append-lengths.py', 'eng/analyze-varying-append.py',
             'eng/analyze-small-copy.py', 'eng/verify-stack-probes.py',
             'eng/analyze-outlined-copy.py', 'eng/measure-outlined-copy.ps1', 'eng/test-outlined-copy-evidence.py'} <= sources.keys(), 'source coverage')
    for name, value in sources.items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root / 'sources' / name) == value, 'source: ' + name)
        if worktree: require(sha(worktree / name) == value, 'worktree: ' + name)
    scoped = read(root / 'baselines/scoped.json')['SHA256']; varying = read(root / 'baselines/varying.json')['SHA256']
    for name in ('benchmarks/strings/AppendKernels.sp', 'benchmarks/strings/AppendProbe.cs', 'benchmarks/strings/host/Program.cs',
                 'benchmarks/append-lengths/Program.cs', 'benchmarks/append-lengths/Kernels.sp', 'benchmarks/append-lengths/kernels.rs'):
        require(sources[name] == scoped['sources/' + name], 'unchanged workload/protocol: ' + name)
    for name in ('benchmarks/varying-append/Program.cs', 'benchmarks/varying-append/Kernels.sp', 'benchmarks/varying-append/kernels.rs'):
        require(sources[name] == varying['sources/' + name], 'unchanged varying protocol: ' + name)
    for short, name in (('SmallCopyProbe', 'benchmarks/memory-primitives/SmallCopyProbe.cs'),
                        ('SmallCopyBench', 'benchmarks/small-copy/Program.cs'),
                        ('SmallStringCopyTests', 'tests/Sharpest.Compiler.Tests/SmallStringCopyTests.cs')):
        require(sha(root / f'baselines/Current.{short}.cs') == scoped['sources/' + name], 'original fixture: ' + name)
    compiler = {name: value for name, value in sources.items() if name.startswith('src/')}
    require(set(compiler) == {name.removeprefix('sources/') for name in scoped if name.startswith('sources/src/')}, 'compiler source coverage')
    for name, value in compiler.items():
        if name != 'src/Sharpest.Compiler/LlvmEmitter.Text.cs': require(value == scoped['sources/' + name], 'unrelated compiler change: ' + name)
    require(sha(root / 'baselines/Current.Text.cs') == scoped['sources/src/Sharpest.Compiler/LlvmEmitter.Text.cs'], 'original text emitter')
    original = (root / 'baselines/Current.Text.cs').read_text(encoding='utf-8')
    anchor = '            define internal void @sharpest_append_string(ptr nocapture %target, %sharpest.string %suffix) alwaysinline {'
    wrapper = '\n'.join(('            define internal void @sharpest_copy_string_bytes_runtime(ptr noalias nocapture writeonly %destination, ptr noalias nocapture readonly %source, i64 %length) noinline {',
                         '            entry:', '              call void @sharpest_copy_string_bytes(ptr %destination, ptr %source, i64 %length)',
                         '              ret void', '            }', ''))
    old_call = 'call void @llvm.memcpy.p0.p0.i64(ptr %end, ptr %bytes, i64 %wide_count, i1 false), !sharpest.dynamic.append !{}'
    new_call = 'call void @sharpest_copy_string_bytes_runtime(ptr %end, ptr %bytes, i64 %wide_count), !sharpest.dynamic.append !{}'
    require(original.count(anchor) == original.count(old_call) == 1 and
            original.replace(anchor, wrapper + anchor).replace(old_call, new_call) == (root / 'sources/src/Sharpest.Compiler/LlvmEmitter.Text.cs').read_text(encoding='utf-8'), 'candidate emitter delta')
    for label, count in (('full', 5621), ('focused', 129)):
        counters = next(x for x in ET.parse(root / f'regression/{label}.trx').iter() if x.tag.endswith('Counters')).attrib
        require(int(counters['total']) == int(counters['passed']) == count and counters['failed'] == counters['notExecuted'] == '0', 'regression: ' + label)
    require('验证通过：构建、回归套件与原生示例。' in (root / 'regression/full.log').read_text(encoding='utf-8-sig'), 'native examples')
    require(len(list((root / 'regression/examples').glob('*.exe'))) == 26, 'example coverage')
    timing = helper(root / 'sources/eng/analyze-string-append-costs.py')
    lengths = helper(root / 'sources/eng/analyze-append-lengths.py')
    varied = helper(root / 'sources/eng/analyze-varying-append.py')
    guards = helper(root / 'sources/eng/analyze-small-copy.py')
    PE = helper(root / 'sources/eng/verify-stack-probes.py')['PE']
    cases = dict(fixed=timing['CASES'], dynamic=lengths['CASES'], varying=varied['CASES'])
    oracles = dict(fixed=timing['oracle'], dynamic=lengths['oracle'], varying=varied['oracle'])
    require(FAMILY == 2 * sum(len(value) + 1 for value in cases.values()), 'family size')
    identities, timeline, sampling_timeline, clocks, runtimes = set(), [], [], set(), set()
    compilers = {sha(root / suite / 'host/Sharpest.Compiler.dll') for suite in SUITES}
    require(len(compilers) == 1, 'mixed candidate compiler')

    def load(suite, relative, mode, name, index):
        data = read(root / suite / relative)
        assembly = dict(fixed='SmallCopyBench.dll', dynamic='LengthBench.dll', varying='VaryingAppendBench.dll')[suite]
        require((data['PrimaryBaseline'], data['FullAcceptance'], data['Mode'], data['Implementation'], data['ProcessIndex']) == ('Rust', False, mode, name, index), 'worker identity')
        require(data['HostSHA256'] == sha(root / suite / 'host' / assembly) and data['CompilerSHA256'] in compilers, 'worker fingerprint')
        require(data['TieredCompilation'] == data['TieredPGO'] == '0' and data['ServerGC'] is False, 'worker configuration')
        identity = data['PID'], data['ProcessStartUtc']
        require(type(data['PID']) is int and data['PID'] > 0 and identity not in identities, 'process identity'); identities.add(identity)
        start, recorded, end = (datetime.fromisoformat(data[key]) for key in ('ProcessStartUtc', 'RecordedAt', 'CompletedAt'))
        require(all(value.tzinfo for value in (start, recorded, end)) and start <= recorded < end, 'worker timestamps'); timeline.append((recorded, end))
        require(type(data['StopwatchFrequency']) is int and data['StopwatchFrequency'] > 0 and data['HostRuntime'].startswith('.NET '), 'worker clock/runtime')
        clocks.add(data['StopwatchFrequency']); runtimes.add(data['HostRuntime'])
        if suite == 'varying': require(data['RequestedPasses'] is None, 'varying passes')
        return data

    def bounds(logs):
        values = sorted((math.exp(sum(n * x for n, x in zip(counts, logs)) / 7), weight) for counts, weight in timing['weights']())
        def at(rank):
            total = 0
            for value, weight in values:
                total += weight
                if total > rank: return value
            raise ValueError('bootstrap rank')
        return dict(Estimate=math.exp(statistics.mean(logs)), Lower=at(math.floor(.05 / FAMILY * 7 ** 7)), Upper=at(math.ceil((1 - .05 / FAMILY) * 7 ** 7) - 1))

    result = dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=True, Scope=SCOPE, BonferroniFamilySize=FAMILY,
                  FullRegressionPassed=5621, FocusedPassed=129, Suites={})
    for suite in SUITES:
        stem = dict(fixed='append', dynamic='length', varying='render')[suite]
        def binary(name): return root / suite / 'native' / name / (('O2/' if name == 'Candidate' or suite != 'fixed' else '') + stem + '.dll')
        for name in IMPLS[1:]:
            source = (f'fixed/native/{"Candidate/O2" if name == "Current" else "Rust"}/append.dll' if suite == 'fixed' else
                      f'dynamic/native/{"Candidate" if name == "Current" else "Rust"}/O2/length.dll' if suite == 'dynamic' else f'native/{name}/O2/render.dll')
            require(sha(binary(name)) == (varying if suite == 'varying' else scoped)[source], 'frozen control: ' + suite + '/' + name)
        build = load(suite, 'build.json.gz', 'build', 'Candidate', -1); check = load(suite, 'check.json.gz', 'check', 'Candidate', -1)
        checked = buffers = heaps = 0
        if suite == 'fixed':
            require([row['Level'] for row in build['Builds']] == [row['Level'] for row in check['Observations']] == ['O0', 'O2'], 'fixed levels')
            for built, observation in zip(build['Builds'], check['Observations']):
                directory = root / suite / 'native/Candidate' / built['Level']
                require(built['BinarySHA256'] == observation['BinarySHA256'] == sha(directory / 'append.dll') and built['ObjectSHA256'] == sha(directory / 'append.obj'), 'fixed build')
                require(observation['Strings']['Implementation'] == 'Candidate', 'fixed check identity')
                pending = {(name, count, kind) for name in timing['EXPORTS'] for count in ((*range(13), 16) if name == 'self_append' else (*range(130), 191, 192, 193, 255, 256, 257, 511, 512, 513, 1024, 4096)) for kind in range(4)}
                for row in observation['Strings']['Outputs']:
                    case = row['Export'], row['Count'], row['Kind']; require(case in pending and row['Actual'] == timing['oracle'](*case), 'fixed output'); pending.remove(case); checked += 1
                require(not pending, 'fixed check coverage')
                for key, report_key, file in (('GuardSHA256', 'Buffers', 'guard.dll'), ('RuntimeGuardSHA256', 'RuntimeBuffers', 'runtime-guard.dll')):
                    require(built[key] == observation[key] == sha(directory / file), 'guard image')
                    report = observation[report_key]; require(report['PageBytes'] == 4096 and report['NullZeroLengthCalls'] == 1, 'guard protocol')
                    pending = {(n, a, b, side, 'separate') for n in guards['LENGTHS'] for a in range(16) for b in range(16) for side in range(2)} | {(n, a, a, side, mode) for n in guards['LENGTHS'] for a in range(16) for side in range(2) for mode in ('following', 'preceding')}
                    for row in report['Rows']:
                        case = row['Length'], row['SourceOffset'], row['DestinationOffset'], row['Side'], row['Mode']; require(case in pending and row['SHA256'] == guards['expected_buffer'](*case), 'guard output'); pending.remove(case); buffers += 1
                    require(not pending, 'guard coverage')
        else:
            expected_binaries = {'O0/' + stem + '.dll', 'O2/' + stem + '.dll'} | ({row[0] + '.exe' for row in lengths['MEMORY']} if suite == 'dynamic' else set())
            require(set(build['Binaries']) == expected_binaries, 'build coverage')
            for name, value in build['Binaries'].items(): require(sha(root / suite / 'native/Candidate' / name) == value, 'build image')
            pending = {(level, count, length) for level in ('O0', 'O2') for count in lengths['COUNTS'] for length in lengths['CHECK_LENGTHS']} if suite == 'dynamic' else {(level, count, profile) for level in ('O0', 'O2') for count in varied['CHECK_COUNTS'] for profile in range(4)}
            for row in check['Rows']:
                case = row['Level'], row['Count'], row['Length' if suite == 'dynamic' else 'Profile']
                require(case in pending and row['Actual'] == oracles[suite](*case[1:]) and row['BinarySHA256'] == sha(root / suite / f'native/Candidate/{case[0]}/{stem}.dll'), 'output'); pending.remove(case); checked += 1
            require(not pending, 'check coverage')
            heap = load(suite, 'heap.json.gz', 'heap', 'Candidate', -1); require(heap['BinarySHA256'] == sha(binary('Candidate')), 'heap image')
            pending = ({(n, length) for n in (0, 1, 257, 4096) for length in lengths['LENGTHS']} | {(n, length) for _, n, length in lengths['MEMORY'] if n}) if suite == 'dynamic' else {(n, profile) for n in (0, 1, 2, 7, 8, 9, 257, 4096) for profile in range(4)}
            for row in heap['Rows']:
                case = row['Count'], row['Length' if suite == 'dynamic' else 'Profile']; observation = row['Observation']
                require(case in pending and (observation['PrimaryBaseline'], observation['Export'], observation['Count'], observation['Seed'], observation['Output']) == ('Rust', 'append_length' if suite == 'dynamic' else 'render', *case, oracles[suite](*case)), 'heap output'); pending.remove(case); heaps += 1
                for key, value in (lengths if suite == 'dynamic' else varied)['heap_oracle'](*case).items(): require(observation[key] == value, 'heap request: ' + key)
                require(observation['PeakLiveHeapBytes'] >= observation['PeakLiveRequestedBytes'], 'heap extent')
            require(not pending, 'heap coverage')
        images = {}
        for name in IMPLS:
            image = PE(binary(name)); exports = timing['EXPORTS'] if suite == 'fixed' else ('append_length' if suite == 'dynamic' else 'render',)
            images[name] = dict(Bytes=len(image.data), Imports=image.imports(), FunctionBytes={export: len(image.function(image.export(export))[1]) for export in exports})
        require(images['Candidate']['Imports'] == ['KERNEL32.DLL'], 'candidate closure')
        outcome = dict(VerifiedOutputs=checked, VerifiedGuardBuffers=buffers, VerifiedHeapObservations=heaps, Images=images,
                       CandidateDllMatchesCurrent=binary('Candidate').read_bytes() == binary('Current').read_bytes())
        codegen = (root / suite / f'native/Candidate/O2/{stem}.codegen.ll').read_text(encoding='utf-8')
        attributes = dict(re.findall(r'^attributes #(\d+) = (.+)$', codegen, re.M))
        shared = re.search(r'^define [^\n]*@sharpest_copy_string_bytes_runtime\(.*?^\}', codegen, re.M | re.S)
        if suite != 'fixed':
            require(shared is not None, 'shared copy definition')
            expanded = re.sub(r'#(\d+)', lambda match: attributes[match[1]], shared[0])
            require('noinline' in expanded and not re.search(r'call [^\n]*@sharpest_copy_string_bytes_runtime\(', shared[0]), 'shared helper attributes/recursion')
            require(re.search(r'call [^\n]*@sharpest_copy_string_bytes_runtime\(', codegen) is not None and '!sharpest.dynamic.append' in codegen, 'shared copy used')
        outcome['SharedCopySurvives'] = shared is not None
        result['Suites'][suite] = outcome
        if prepared: continue
        if suite == 'fixed': require(sha(root / suite / 'timing-host/Host.dll') == scoped['fixed/timing-host/Host.dll'], 'timing host')
        order = []
        for i in range(7):
            sequence = [IMPLS[(i + offset) % 3] for offset in range(3)]
            if i % 2: sequence.reverse()
            order += [dict(ProcessIndex=i, Implementation=name) for name in sequence]
        require(read(root / suite / 'sampling/order.json') == order, 'sampling order')
        medians, gc, timed, allocated = {}, [], 0, 0
        for item in order:
            name, index = item['Implementation'], item['ProcessIndex']; data = load(suite, f'sampling/{index}-{name}.json.gz', 'costs', name, index)
            sampling_timeline.append(timeline[-1])
            require(data['BinarySHA256'] == sha(binary(name)) and data['WarmupsPerCase'] == 10 and data['SamplesPerCase'] == 15, 'timing protocol')
            if suite == 'fixed': require(data['TimingHostSHA256'] == sha(root / suite / 'timing-host/Host.dll'), 'worker timing host')
            pending = {(*case, sample) for case in cases[suite] for sample in range(15)}; times = {}
            for row in data['Samples' if suite == 'fixed' else 'Rows']:
                case = (row['Export'], row['Count'], row['Kind']) if suite == 'fixed' else (row['Count'], row['Length' if suite == 'dynamic' else 'Profile'])
                key = (*case, row['Index']); require(key in pending, 'timing sample coverage'); pending.remove(key)
                calls = (2048 if case[1] in (8, 257) else 8) if suite == 'fixed' else (128 if case[0] == 257 else 8)
                raw = base64.b64decode(row['OutputsLittleEndianBase64'], validate=True)
                require(row['Calls'] == calls and len(raw) == calls * 4 and all(value[0] == oracles[suite](*case) for value in struct.iter_unpack('<i', raw)), 'timed output')
                require(type(row['ElapsedTicks']) is int and row['ElapsedTicks'] > 0 and type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes'] >= 0 and len(row['ManagedCollections']) == 3 and all(type(n) is int and n >= 0 for n in row['ManagedCollections']), 'timing counters')
                times.setdefault(case, []).append(row['ElapsedTicks'] / data['StopwatchFrequency'] / calls * 1e9); timed += calls; allocated += row['ManagedAllocatedBytes']
                if any(row['ManagedCollections']): gc.append(dict(**item, Case=case, SampleIndex=row['Index'], Collections=row['ManagedCollections']))
            require(not pending, 'missing sample')
            for case, values in times.items(): medians[name, index, *case] = statistics.median(values)
        comparisons = {}
        for other in ('Rust', 'Current'):
            logs = [[math.log(medians['Candidate', i, *case] / medians[other, i, *case]) for i in range(7)] for case in cases[suite]]
            comparisons['Candidate/' + other] = dict(Cases=[dict(Case=case, **bounds(value)) for case, value in zip(cases[suite], logs)], Aggregate=bounds([statistics.mean(value[i] for value in logs) for i in range(7)]))
        outcome.update(VerifiedTimedOutputs=timed, Comparisons=comparisons, ManagedAllocatedBytesInTiming=allocated, BatchesWithManagedCollections=gc,
                       ProcessMediansNsPerCall={name: [[medians[name, i, *case] for i in range(7)] for case in cases[suite]] for name in IMPLS})
    require(len(identities) == (8 if prepared else 71) and len(clocks) == len(runtimes) == 1, 'worker coverage')
    timeline.sort(); require(all(a[1] <= b[0] for a, b in zip(timeline, timeline[1:])), 'overlapping workers')
    require(all(a[1] <= b[0] for a, b in zip(sampling_timeline, sampling_timeline[1:])), 'actual sampling order')
    if not prepared and (root / 'analysis.json').exists(): require(read(root / 'analysis.json') == json.loads(json.dumps(result)), 'stored analysis')
    return result

if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__); parser.add_argument('directory', type=Path); parser.add_argument('--worktree', type=Path)
    parser.add_argument('--prepared', action='store_true'); parser.add_argument('--save', action='store_true'); args = parser.parse_args()
    require(not (args.prepared and args.save), 'cannot seal partial evidence')
    root = args.directory.resolve(); result = analyze(root, args.worktree.resolve() if args.worktree else None, args.prepared)
    if args.save:
        require(not (root / 'archive.json').exists(), 'archive exists')
        (root / 'analysis.json').write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
        (root / 'archive.json').write_text(json.dumps(dict(SHA256={p.relative_to(root).as_posix(): sha(p) for p in sorted(root.rglob('*')) if p.is_file()}), indent=2) + '\n', encoding='utf-8')
    print(json.dumps(result, ensure_ascii=False, indent=2))
