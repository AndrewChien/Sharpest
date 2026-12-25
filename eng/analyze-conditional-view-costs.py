"""Verify frozen conditional-view DLL costs, outputs, heap requests and process peaks."""
import argparse
import base64
from datetime import datetime
from functools import cache
import gzip
import hashlib
import itertools
import json
import math
from pathlib import Path
import runpy
import statistics
import struct

EXPORTS = ('read', 'mutate', 'nested')
SEEDS = (-2147483648, -17, 0, 2, 7, 2147483647)
COUNTS = (-1, 0, 1, 2, 31, 257, 4096, 65536, 1048576)
HEAP_COUNTS = (-1, 0, 1, 257, 65536, 1048576)
CASES = {(name, count, selector): 8192 if count == 257 else 128
         for name, count, selector in itertools.product(EXPORTS, (257, 65536), (0, 2, 7))}
STAGES = ('BeforeLoad', 'AfterLoad', 'AfterWarmup', 'AfterWork')
MEMORY_FIELDS = ('WorkingSet', 'PeakWorkingSet', 'PrivateBytes', 'PeakPrivateCommit')
SOURCE_ORACLE = runpy.run_path(str(Path(__file__).with_name('verify-conditional-views.py')))['oracle']
oracle = cache(SOURCE_ORACLE)
read = lambda path: json.loads(path.read_text(encoding='utf-8-sig'))
sha = lambda path: hashlib.sha256(path.read_bytes()).hexdigest().upper()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def analyze(root, parent=None):
    root = root.resolve()
    origin = read(root / 'provenance.json')
    require(origin['PrimaryBaseline'] == 'Rust' and origin['FullAcceptance'] is False and
            origin['CompilerChanged'] is False and origin['FreshFullCompilerRegression'] is False, 'wrong scope')
    parent = parent or (root / origin['PrimaryArchive']).resolve()
    require(sha(parent / 'archive.json') == origin['ParentArchiveSHA256'], 'wrong parent archive')
    gate = runpy.run_path(str(parent / 'verification/verify.py'))['verify'](parent)
    require(gate['GatePassed'] is True and gate['Tests'] == 6491 and gate['NativeExamples'] == 26, 'wrong parent regression')
    old = read(parent / 'provenance.json')
    expected = {p.relative_to(root).as_posix() for folder in ('sources', 'native', 'host')
                for p in (root / folder).rglob('*') if p.is_file()}
    fingerprints = origin['SHA256']
    require(set(fingerprints) == expected and all('\\' not in k and ':' not in k and
            not k.startswith('/') and '..' not in k.split('/') for k in fingerprints), 'incomplete or invalid provenance')
    required = {'sources/benchmarks/conditional-views/host/' + name for name in ('Program.cs', 'Host.csproj', 'packages.lock.json')}
    required.update('sources/eng/' + name for name in ('measure-conditional-view-costs.ps1', 'analyze-conditional-view-costs.py',
        'check-conditional-view-costs.py', 'analyze-variant-pattern-costs.py'))
    required.update(('sources/benchmarks/retained-objects/host/HeapObservation.cs', 'host/Host.dll',
                     'host/Host.runtimeconfig.json', 'host/Host.deps.json'))
    require(required <= expected, 'missing host or analysis source')
    for name, digest in fingerprints.items():
        require(sha(root / name) == digest, 'changed source or image: ' + name)
    inherited = {name: digest for name, digest in old['SHA256'].items() if name.startswith(('sources/', 'native/'))}
    require(all(fingerprints.get(name) == digest for name, digest in inherited.items()), 'changed parent sources or images')
    matched = sum(name.startswith('sources/src/') for name in inherited)
    exact = runpy.run_path(str(root / 'sources/eng/analyze-variant-pattern-costs.py'))['exact_bounds']
    machine = read(root / 'process-sampling/machine.json')
    overrides = machine['RuntimeOverrides']
    require(overrides.get('DOTNET_TieredCompilation') == overrides.get('DOTNET_TieredPGO') == '0', 'wrong host policy')
    require(machine['CPU'] and machine['PowerScheme'] and machine['OS'], 'missing machine metadata')
    host = sha(root / 'host/Host.dll')
    identities, runtimes, frequencies, intervals = set(), set(), set(), []

    def load(relative, mode, implementation, index, profile='release'):
        data = json.loads(gzip.decompress((root / relative).read_bytes()))
        require((data['PrimaryBaseline'], data['FullAcceptance'], data['Mode'], data['Implementation'], data['ProcessIndex']) ==
                ('Rust', False, mode, implementation, index), 'wrong worker identity')
        require(data['HostSHA256'] == host and data['HostArchitecture'] == 'X64' and data['ServerGC'] is False and
                data['RuntimeOverrides'] == overrides, 'wrong host or runtime policy')
        binary = None if implementation == 'Empty' else fingerprints[f'native/{profile}/{implementation.lower()}.dll']
        require(data['BinarySHA256'] == binary, 'wrong measured image')
        start, end = (datetime.fromisoformat(data[k]) for k in ('RecordedAt', 'CompletedAt'))
        require(start.utcoffset() is not None and end.utcoffset() is not None and start < end, 'invalid timestamps')
        require(type(data['PID']) is int and data['PID'] > 0 and (data['PID'], start) not in identities, 'duplicate process identity')
        identities.add((data['PID'], start)); intervals.append((start, end)); runtimes.add(data['HostRuntime'])
        return data

    def check_rows(data, heap=False):
        pending = set(itertools.product(EXPORTS, HEAP_COUNTS if heap else COUNTS, SEEDS))
        for row in data['Rows']:
            key = row['Export'], row['Count'], row['Seed']
            require(key in pending, 'duplicate or unexpected boundary input'); pending.remove(key)
            require(row['Actual'] == oracle(*key), 'wrong boundary output')
            if not heap:
                require(row['CSharpActual'] == row['Actual'] and row['Heap'] is None, 'wrong shared C# output')
                continue
            observation = row['Heap']
            require(row['CSharpActual'] is None and (observation['PrimaryBaseline'], observation['Export'],
                    observation['Count'], observation['Seed'], observation['Output']) == ('Rust', *key, row['Actual']), 'wrong heap invocation')
            blocks = (3 if key[0] == 'nested' else 2) if key[1] > 0 else 0
            requested = blocks * 4 * max(0, key[1])
            expected_heap = dict(Allocations=blocks, Frees=blocks, Reallocations=0, TotalRequestedBytes=requested,
                TotalResizeRequestedBytes=0, PeakLiveRequestedBytes=requested, PeakLiveBlocks=blocks,
                RemainingBlocks=0, RemainingRequestedBytes=0, AllocationHistogram={f'{4 * key[1]}/8': blocks} if blocks else {})
            require(all(observation[k] == v for k, v in expected_heap.items()), 'unexpected native heap behavior: ' + str(key))
            require(type(observation['PeakLiveHeapBytes']) is int and observation['PeakLiveHeapBytes'] >= requested,
                    'invalid HeapSize extent')
        require(not pending, 'incomplete boundary inputs')

    for profile in ('dev', 'release'):
        for implementation in ('Sharpest', 'Rust'):
            check_rows(load(f'check/{profile}-{implementation}.json.gz', 'check', implementation, 0, profile))
    order = [dict(ProcessIndex=i, Implementation=impl) for i in range(7)
             for impl in (('Sharpest', 'Rust') if i % 2 == 0 else ('Rust', 'Sharpest'))]
    require(read(root / 'process-sampling/order.json') == order, 'wrong timing process order')
    medians, checked, allocations, collections = {}, 0, 0, [0, 0, 0]
    for item in order:
        index, impl = item['ProcessIndex'], item['Implementation']
        data = load(f'process-sampling/{index}-{impl}.json.gz', 'costs', impl, index)
        require(data['WarmupsPerCase'] == 10 and data['SamplesPerCase'] == 15, 'wrong warmup or sample count')
        frequency = data['StopwatchFrequency']
        require(type(frequency) is int and frequency > 0, 'invalid clock'); frequencies.add(frequency)
        pending = {(*case, sample) for case in CASES for sample in range(15)}
        times = {}
        for row in data['Samples']:
            key = row['Export'], row['Count'], row['Selector']
            identity = (*key, row['Index'])
            require(identity in pending, 'duplicate or unexpected sample'); pending.remove(identity)
            require(row['Seed'] == key[2] + 4 * row['Index'] and row['Calls'] == CASES[key], 'wrong timed inputs')
            raw = base64.b64decode(row['OutputsLittleEndianBase64'], validate=True)
            require(len(raw) == 4 * row['Calls'] and
                    all(value[0] == oracle(key[0], key[1], row['Seed']) for value in struct.iter_unpack('<i', raw)), 'wrong timed outputs')
            require(type(row['ElapsedTicks']) is int and row['ElapsedTicks'] > 0, 'invalid duration')
            require(type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes'] >= 0 and
                    len(row['ManagedCollections']) == 3 and all(type(v) is int and v >= 0 for v in row['ManagedCollections']), 'invalid GC record')
            allocations += row['ManagedAllocatedBytes']
            collections = [a + b for a, b in zip(collections, row['ManagedCollections'])]
            checked += row['Calls']
            times.setdefault(key, []).append(row['ElapsedTicks'] * 1000 / frequency)
        require(not pending, 'incomplete samples')
        for key, values in times.items(): medians[impl, index, *key] = statistics.median(values)
    results, logs_by_case = [], []
    for key, calls in CASES.items():
        logs = [math.log(medians['Sharpest', i, *key] / medians['Rust', i, *key]) for i in range(7)]
        logs_by_case.append(logs)
        results.append(dict(Export=key[0], Count=key[1], Selector=key[2], CallsPerBatch=calls,
            ProcessMediansMs={impl: [medians[impl, i, *key] for i in range(7)] for impl in ('Sharpest', 'Rust')},
            SharpestOverRust=exact(logs, 19)))
    geometric = exact([statistics.mean(row[i] for row in logs_by_case) for i in range(7)], 19)
    heaps = {}
    for impl in ('Sharpest', 'Rust'):
        data = load(f'heap/{impl}.json.gz', 'heap', impl, 0)
        check_rows(data, heap=True)
        heaps[impl] = [row['Heap'] for row in data['Rows'] if row['Count'] == 1048576 and row['Seed'] == 2]
    memory_order = [dict(Export=name, ProcessIndex=i, Implementation=('Empty', 'Sharpest', 'Rust')[(i + step) % 3])
                    for name in EXPORTS for i in range(7) for step in range(3)]
    require(read(root / 'memory/order.json') == memory_order, 'wrong memory process order')
    memory = {}
    for item in memory_order:
        name, index, impl = item['Export'], item['ProcessIndex'], item['Implementation']
        observation = load(f'memory/{name}-{index}-{impl}.json.gz', 'memory', impl, index)['Observations']
        require((observation['Export'], observation['Count'], observation['Seed'], observation['Warmups'], observation['Actual']) ==
                (name, 1048576, 2, 1, 7 if impl == 'Empty' else oracle(name, 1048576, 2)), 'wrong memory invocation')
        require([s['Stage'] for s in observation['Snapshots']] == list(STAGES), 'wrong memory stages')
        peak_ws = peak_commit = 0
        for snapshot in observation['Snapshots']:
            require(all(type(snapshot[k]) is int and snapshot[k] > 0 for k in MEMORY_FIELDS), 'invalid process memory')
            require(snapshot['PeakWorkingSet'] >= max(peak_ws, snapshot['WorkingSet']) and
                    snapshot['PeakPrivateCommit'] >= max(peak_commit, snapshot['PrivateBytes']), 'invalid process peak')
            peak_ws, peak_commit = snapshot['PeakWorkingSet'], snapshot['PeakPrivateCommit']
            for field in MEMORY_FIELDS: memory.setdefault((name, impl, snapshot['Stage'], field), []).append(snapshot[field])
    require(len(runtimes) == len(frequencies) == 1 and next(iter(runtimes)).startswith('.NET '), 'mixed runtime or clock')
    require(all(a[1] <= b[0] for a, b in zip(intervals, intervals[1:])), 'overlapping or reordered workers')
    return dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False, FreshFullCompilerRegression=False,
        ParentRegression=dict(Tests=gate['Tests'], NativeExamples=gate['NativeExamples'], MatchedSourceFiles=matched),
        VerifiedFingerprints=len(fingerprints), BoundaryOutputs=648, SharedCSharpOutputs=648,
        IndependentTimingProcesses=14, CheckedTimedOutputs=checked, ComparisonFamily=19, ExactBootstrapResamples=7 ** 7,
        ManagedAllocatedBytesDuringTimedCalls=allocations, ManagedCollectionsDuringTimedCalls=collections,
        Results=results, GeometricMean=geometric,
        RustExploratoryGeometricGatePassed=geometric['BonferroniOneSided95Upper'] <= 1.10,
        HeapObservedCalls=216, LargeBufferHeap=heaps, IndependentMemoryProcesses=63, VerifiedMemoryOutputs=63,
        ProcessMemoryMedians={name: {impl: {stage: {field: statistics.median(memory[name, impl, stage, field])
            for field in MEMORY_FIELDS} for stage in STAGES} for impl in ('Empty', 'Sharpest', 'Rust')} for name in EXPORTS},
        Scope='18 conditional-view cases, one Windows x64 host; FFI/output capture included. Process peaks include host, images and allocator; after-return samples are not live-heap measurements. Heap requests/HeapSize exclude metadata. No GC-speed, build-time or full-language acceptance.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    result = analyze(args.directory)
    if args.save:
        with (args.directory / 'analysis.json').open('x', encoding='utf-8') as file:
            json.dump(result, file, indent=2)
    print(json.dumps(result, indent=2))
