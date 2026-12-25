"""Verify dynamic-borrow outputs, native heap observations and paired Rust costs."""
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

EXPORTS = ('scalar', 'fields', 'owned', 'retained')
COUNTS = (-1, 0, 1, 2, 31, 257, 4096, 65536, 262144)
SEEDS = (-2147483648, -17, 0, 7, 2147483647)
CASES = {(name, n): (32 if n == 257 else 1) if name == 'retained' else (8192 if n == 257 else 128)
         for name in EXPORTS for n in (257, 65536)}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def fingerprints(origin):
    # Preserve historical Windows manifests while making replay platform independent.
    normalized = {key.replace('\\', '/'): value for key, value in origin['SHA256'].items()}
    require(len(normalized) == len(origin['SHA256']), 'duplicate normalized fingerprint')
    require(all(not Path(key).is_absolute() and ':' not in key and '..' not in key.split('/')
                for key in normalized), 'invalid fingerprint path')
    return normalized


@cache
def oracle(name, count, seed):
    a, b = seed % 65536, 3
    total = a
    for i in range(max(0, count)):
        if name == 'retained':
            a, b = (seed + 13 * i) % 65536, (seed + 17 * i + 3) % 65536
            if (i + seed) % 2 == 0:
                a = (17 * a + i) % 65536
            else:
                b = (17 * b + i) % 65536
            total = (17 * total + a + 3 * b) % 65536
        elif i % 2 == 0:
            a = (17 * a + i) % 65536
        else:
            b = (17 * b + i) % 65536
    return total if name == 'retained' else a ^ b


def expected_heap(name, count, implementation):
    objects = 2 if name == 'owned' else 2 * max(0, count) if name == 'retained' else 0
    buffers = 2 if name == 'retained' and count > 0 else 0
    requested = 4 * objects + buffers * 8 * max(0, count)
    histogram = {}
    if objects:
        histogram['4/' + ('8' if implementation == 'Sharpest' else '0')] = objects
    if buffers:
        histogram[f'{8 * count}/0'] = buffers
    return dict(Allocations=objects + buffers, Frees=objects + buffers, Reallocations=0,
                TotalRequestedBytes=requested, TotalResizeRequestedBytes=0, PeakLiveRequestedBytes=requested,
                PeakLiveBlocks=objects + buffers, RemainingBlocks=0, RemainingRequestedBytes=0,
                AllocationHistogram=histogram)


def analyze(root):
    root = root.resolve()
    origin = read(root / 'provenance.json')
    require(origin['PrimaryBaseline'] == 'Rust' and origin['FullAcceptance'] is False and
            origin['CompilerChanged'] is False, 'invalid scope')
    require((origin['Target'], origin['CPU'], origin['SharpestLLVM']) ==
            ('x86_64-pc-windows-msvc', 'x86-64', '20.1.2'), 'invalid toolchain configuration')
    require('release: 1.98.1' in origin['RustVersion'], 'invalid Rust version')
    for relative, expected in fingerprints(origin).items():
        require(sha(root / relative) == expected, 'fingerprint mismatch: ' + relative)
    eng = root / 'sources/eng'
    exact_bounds = runpy.run_path(str(eng / 'analyze-variant-pattern-costs.py'))['exact_bounds']
    pe = runpy.run_path(str(eng / 'verify-ref-local-codegen.py'))['pe_text']
    images = {}
    for profile in ('dev', 'release'):
        manifest = read(root / f'native/{profile}/codegen/manifest.json')
        require(manifest['PrimaryBaseline'] == 'Rust', 'wrong disassembly baseline')
        require({b['Implementation'] for b in manifest['Binaries']} == {'sharpest', 'rust'}, 'missing disassembly')
        for binary in manifest['Binaries']:
            name = binary['Implementation']
            path = root / f'native/{profile}/{name}.dll'
            require(sha(path) == binary['SHA256'], 'disassembly DLL mismatch')
            images[profile + '/' + name] = pe(path, EXPORTS)[1]

    identities, runtimes, frequencies, intervals = set(), set(), set(), []
    host_sha = sha(root / 'host/Host.dll')

    def load(relative, mode, implementation, index, profile='release'):
        data = json.loads(gzip.decompress((root / relative).read_bytes()))
        require(data['PrimaryBaseline'] == 'Rust' and data['FullAcceptance'] is False, 'wrong worker scope')
        require((data['Mode'], data['Implementation'], data['ProcessIndex']) == (mode, implementation, index),
                'wrong worker identity')
        require(data['HostSHA256'] == host_sha and data['HostArchitecture'] == 'X64', 'wrong host')
        require(data['TieredCompilation'] == data['TieredPGO'] == '0' and data['ServerGC'] is False,
                'wrong host policy')
        expected = None if implementation == 'Empty' else sha(root / f'native/{profile}/{implementation.lower()}.dll')
        require(data['BinarySHA256'] == expected, 'wrong native DLL')
        pid = data['PID']
        require(type(pid) is int and pid > 0 and pid not in identities, 'missing or reused PID')
        identities.add(pid)
        runtimes.add(data['HostRuntime'])
        start, end = (datetime.fromisoformat(data[k]) for k in ('RecordedAt', 'CompletedAt'))
        require(start.utcoffset() is not None and end.utcoffset() is not None and start < end, 'wrong timestamps')
        intervals.append((start, end))
        return data

    def check_rows(data, implementation, heap=False):
        pending = set(itertools.product(EXPORTS, COUNTS, SEEDS))
        for row in data['Rows']:
            key = row['Export'], row['Count'], row['Seed']
            require(key in pending, 'missing, repeated or unexpected boundary case')
            pending.remove(key)
            require(row['Actual'] == oracle(*key), 'wrong boundary output')
            if heap:
                require(row['CSharpActual'] is None, 'heap worker ran managed reference')
                observation = row['Heap']
                require((observation['PrimaryBaseline'], observation['Export'], observation['Count'], observation['Seed'],
                         observation['Output']) == ('Rust', *key, row['Actual']), 'wrong heap invocation')
                for field, expected in expected_heap(*key[:2], implementation).items():
                    require(observation[field] == expected, 'wrong heap ' + field + ': ' + str(key))
                require(observation['PeakLiveHeapBytes'] >= observation['PeakLiveRequestedBytes'], 'invalid heap extent')
            else:
                require(row['CSharpActual'] == row['Actual'] and row['Heap'] is None, 'wrong shared C# reference')
        require(not pending, 'incomplete boundary cases')

    for profile in ('dev', 'release'):
        for implementation in ('Sharpest', 'Rust'):
            check_rows(load(f'check/{profile}-{implementation}.json.gz', 'check', implementation, 0, profile), implementation)

    order = [dict(ProcessIndex=i, Implementation=impl) for i in range(7)
             for impl in (('Sharpest', 'Rust') if i % 2 == 0 else ('Rust', 'Sharpest'))]
    require(read(root / 'process-sampling/order.json') == order, 'wrong timing order')
    medians, checked, allocations, collections = {}, 0, 0, [0, 0, 0]
    for item in order:
        i, impl = item['ProcessIndex'], item['Implementation']
        data = load(f'process-sampling/{i}-{impl}.json.gz', 'costs', impl, i)
        require(data['WarmupsPerCase'] == 10 and data['SamplesPerCase'] == 15, 'wrong warmup/sample count')
        frequency = data['StopwatchFrequency']
        require(type(frequency) is int and frequency > 0, 'invalid clock frequency')
        frequencies.add(frequency)
        pending = {(name, n, sample) for name, n in CASES for sample in range(15)}
        times = {}
        for row in data['Samples']:
            key = row['Export'], row['Count'], row['Index']
            require(key in pending, 'unexpected or repeated timing sample')
            pending.remove(key)
            require(row['Seed'] == 7 + 13 * key[2] and row['Calls'] == CASES[key[:2]], 'wrong sample inputs')
            raw = base64.b64decode(row['OutputsLittleEndianBase64'], validate=True)
            require(len(raw) == 4 * row['Calls'] and
                    all(v[0] == oracle(key[0], key[1], row['Seed']) for v in struct.iter_unpack('<i', raw)), 'wrong timed output')
            require(type(row['ElapsedTicks']) is int and row['ElapsedTicks'] > 0, 'invalid duration')
            require(type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes'] >= 0, 'invalid managed allocation')
            require(len(row['ManagedCollections']) == 3 and all(type(v) is int and v >= 0 for v in row['ManagedCollections']),
                    'invalid managed collections')
            allocations += row['ManagedAllocatedBytes']
            collections = [a + b for a, b in zip(collections, row['ManagedCollections'])]
            times.setdefault(key[:2], []).append(row['ElapsedTicks'] * 1000 / frequency)
            checked += row['Calls']
        require(not pending, 'incomplete timing samples')
        for key, values in times.items():
            medians[impl, i, *key] = statistics.median(values)
    results, logs_by_case = [], []
    for (name, count), calls in CASES.items():
        logs = [math.log(medians['Sharpest', i, name, count] / medians['Rust', i, name, count]) for i in range(7)]
        logs_by_case.append(logs)
        results.append(dict(Export=name, Count=count, CallsPerBatch=calls,
                            ProcessMediansMs={impl: [medians[impl, i, name, count] for i in range(7)] for impl in ('Sharpest', 'Rust')},
                            SharpestOverRust=exact_bounds(logs, 9)))
    geometric = exact_bounds([statistics.mean(row[i] for row in logs_by_case) for i in range(7)], 9)

    heaps = {}
    for impl in ('Sharpest', 'Rust'):
        data = load(f'heap/{impl}.json.gz', 'heap', impl, 0)
        check_rows(data, impl, heap=True)
        heaps[impl] = next(row['Heap'] for row in data['Rows'] if
                           (row['Export'], row['Count'], row['Seed']) == ('retained', 262144, 7))
    memory_order = [dict(ProcessIndex=i, Implementation=('Empty', 'Sharpest', 'Rust')[(i + j) % 3])
                    for i in range(7) for j in range(3)]
    require(read(root / 'memory/order.json') == memory_order, 'wrong memory order')
    memory = {}
    for item in memory_order:
        i, impl = item['ProcessIndex'], item['Implementation']
        observation = load(f'memory/{i}-{impl}.json.gz', 'memory', impl, i)['Observations']
        require((observation['Export'], observation['Count'], observation['Seed'], observation['Warmups'], observation['Actual']) ==
                ('retained', 262144, 7, 1, 7 if impl == 'Empty' else oracle('retained', 262144, 7)), 'wrong memory invocation')
        require([s['Stage'] for s in observation['Snapshots']] == ['BeforeLoad', 'AfterLoad', 'AfterWarmup', 'AfterWork'],
                'wrong memory stages')
        peak_ws = peak_commit = 0
        for snapshot in observation['Snapshots']:
            require(all(type(snapshot[k]) is int and snapshot[k] > 0 for k in
                        ('WorkingSet', 'PeakWorkingSet', 'PrivateBytes', 'PeakPrivateCommit')), 'invalid process memory')
            require(snapshot['PeakWorkingSet'] >= max(peak_ws, snapshot['WorkingSet']) and
                    snapshot['PeakPrivateCommit'] >= max(peak_commit, snapshot['PrivateBytes']), 'invalid process peak')
            peak_ws, peak_commit = snapshot['PeakWorkingSet'], snapshot['PeakPrivateCommit']
            for field in ('WorkingSet', 'PeakWorkingSet', 'PrivateBytes', 'PeakPrivateCommit'):
                memory.setdefault((impl, snapshot['Stage'], field), []).append(snapshot[field])
    require(len(runtimes) == len(frequencies) == 1 and next(iter(runtimes)).startswith('.NET '), 'mixed host runtime or clocks')
    require(all(a[1] <= b[0] for a, b in zip(intervals, intervals[1:])), 'overlapping or reordered workers')
    return dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False, FreshFullCompilerRegression=False,
                VerifiedFingerprints=len(origin['SHA256']), Images=images,
                BoundaryOutputs=720, SharedCSharpOutputs=720, IndependentTimingProcesses=14, CheckedTimedOutputs=checked,
                ExactBootstrapResamples=7 ** 7, ComparisonFamily=9, ManagedAllocatedBytesDuringTimedCalls=allocations,
                ManagedCollectionsDuringTimedCalls=collections, HostRuntime=next(iter(runtimes)), Results=results,
                GeometricMean=geometric, RustExploratoryGeometricGatePassed=geometric['BonferroniOneSided95Upper'] <= 1.10,
                HeapObservedCalls=360, LongRetainedHeap=heaps, IndependentMemoryProcesses=21, VerifiedMemoryOutputs=21,
                ProcessMemoryMedians={impl: {stage: {field: statistics.median(memory[impl, stage, field])
                    for field in ('WorkingSet', 'PeakWorkingSet', 'PrivateBytes', 'PeakPrivateCommit')}
                    for stage in ('BeforeLoad', 'AfterLoad', 'AfterWarmup', 'AfterWork')} for impl in ('Empty', 'Sharpest', 'Rust')},
                Scope='Eight dynamic-selection cases on one Windows x64 host; FFI/output capture included. Independent unhooked process peaks include host, images and allocator. Heap requests/HeapSize exclude metadata and internal transient costs. No full-language, GC-speed or build-time acceptance.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    result = analyze(args.directory)
    if args.save:
        with (args.directory / 'analysis.json').open('x', encoding='utf-8') as file:
            json.dump(result, file, indent=2)
            file.write('\n')
    print(json.dumps(result, indent=2))
