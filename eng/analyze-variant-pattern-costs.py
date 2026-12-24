"""Check original DLL outputs, exact paired statistics and native heap observations."""
import argparse
import base64
from collections import Counter
from datetime import datetime
from functools import lru_cache
import gzip
import hashlib
import itertools
import json
import math
from pathlib import Path
import runpy
import statistics
import struct

EXPORTS = ['scalar', 'fields', 'guarded', 'retained']
CASES = {(name, n): (64 if n == 257 else 2) if name == 'retained' else (8192 if n == 257 else 128)
         for name, n in itertools.product(EXPORTS, [257, 65536])}
ROUNDS = [-1, 0, 1, 7, 8, 15, 16, 31, 32, 33, 257, 4096, 65536]
SEEDS = [-2147483648, -17, 0, 7, 2147483647, 65535, 65536]
read = lambda p: json.loads(p.read_text(encoding='utf-8-sig'))
sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest().upper()


def compositions(total, width):
    if width == 1:
        yield (total,)
    else:
        for first in range(total+1):
            for tail in compositions(total-first, width-1):
                yield (first,)+tail


def exact_bounds(logs, family):
    values = []
    for counts in compositions(7, 7):
        weight = math.factorial(7)//math.prod(math.factorial(n) for n in counts)
        value = math.exp(sum(n*value for n, value in zip(counts, logs))/7)
        values.append((value, weight))
    assert len(values) == 1716 and sum(w for _, w in values) == 7**7
    values.sort()
    def at(rank):
        cumulative = 0
        for value, weight in values:
            cumulative += weight
            if cumulative > rank:
                return value
        raise AssertionError('invalid rank')
    return dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
        BonferroniOneSided95Lower=at(math.floor(0.05/family*7**7)),
        BonferroniOneSided95Upper=at(math.ceil((1-0.05/family)*7**7)-1))


def heap_expected(name, n, seed, implementation):
    histogram = Counter()
    events = []
    allocations = total = peak = peak_blocks = 0
    if name == 'retained':
        for step in range(max(0, n)):
            count = 3+((seed+17*step) % 8)
            buffer = allocations+1
            histogram[f'{8*count}/0'] += 1
            histogram['4/'+('8' if implementation == 'Sharpest' else '0')] += count
            if n <= 8:
                events.append(dict(Kind='allocate', Id=buffer, RequestedBytes=8*count))
                events += [dict(Kind='allocate', Id=buffer+j, RequestedBytes=4) for j in range(1, count+1)]
                events += [dict(Kind='free', Id=buffer+j, RequestedBytes=4) for j in range(1, count+1)]
                events.append(dict(Kind='free', Id=buffer, RequestedBytes=8*count))
            allocations += count+1
            total += 12*count
            peak = max(peak, 12*count)
            peak_blocks = max(peak_blocks, count+1)
    return dict(Allocations=allocations, Frees=allocations, Reallocations=0,
        TotalRequestedBytes=total, PeakLiveRequestedBytes=peak, PeakLiveBlocks=peak_blocks,
        RemainingBlocks=0, RemainingRequestedBytes=0, AllocationHistogram=dict(histogram), Events=events)


def analyze(root, eng=None):
    eng = eng or Path(__file__).resolve().parent
    oracle = lru_cache(None)(runpy.run_path(str(eng/'verify-variant-pattern-codegen.py'))['oracle'])
    host_sha = sha(root/'host/Host.dll')
    identities = set()
    sequence = []
    def load(relative, mode, impl, index):
        data = json.loads(gzip.decompress((root/relative).read_bytes()))
        assert data['PrimaryBaseline'] == 'Rust' and data['FullAcceptance'] is False
        assert (data['Mode'], data['Implementation'], data['ProcessIndex']) == (mode, impl, index)
        assert data['HostArchitecture'] == 'X64' and data['HostSHA256'] == host_sha
        assert data['TieredCompilation'] == data['TieredPGO'] == '0'
        assert data['BinarySHA256'] == (None if impl == 'Empty' else sha(root/f'codegen/native/{impl.lower()}.dll'))
        start, end = (datetime.fromisoformat(data[key]) for key in ['RecordedAt', 'CompletedAt'])
        assert start.tzinfo is not None and start < end
        identity = data['PID'], start
        assert identity not in identities
        identities.add(identity)
        sequence.append((start, end))
        return data

    medians = {}
    checked = 0
    host_allocations = host_collections = 0
    order = [dict(ProcessIndex=i, Implementation=impl) for i in range(7)
             for impl in (['Sharpest', 'Rust'] if i % 2 == 0 else ['Rust', 'Sharpest'])]
    assert read(root/'process-sampling/order.json') == order
    for item in order:
        index, impl = item['ProcessIndex'], item['Implementation']
        data = load(f'process-sampling/{index}-{impl}.json.gz', 'costs', impl, index)
        assert data['Warmups'] == 10 and data['SamplesPerCase'] == 15
        assert isinstance(data['StopwatchFrequency'], int) and data['StopwatchFrequency'] > 0
        pending = {(name, n, sample) for name, n in CASES for sample in range(15)}
        times = {}
        for sample in data['Samples']:
            key = sample['Export'], sample['Rounds'], sample['Index']
            assert key in pending
            pending.remove(key)
            assert sample['Seed'] == 7+13*key[2] and sample['Calls'] == CASES[key[:2]]
            raw = base64.b64decode(sample['OutputsLittleEndianBase64'], validate=True)
            assert len(raw) == 4*sample['Calls']
            expected = oracle(key[0], key[1], sample['Seed'])
            assert all(value[0] == expected for value in struct.iter_unpack('<i', raw)), (impl, index, key)
            assert isinstance(sample['ElapsedTicks'], int) and sample['ElapsedTicks'] > 0
            assert sample['ManagedAllocatedBytes'] >= 0
            assert len(sample['ManagedCollections']) == 3 and all(n >= 0 for n in sample['ManagedCollections'])
            host_allocations += sample['ManagedAllocatedBytes']
            host_collections += sum(sample['ManagedCollections'])
            times.setdefault(key[:2], []).append(sample['ElapsedTicks']*1000/data['StopwatchFrequency'])
            checked += sample['Calls']
        assert not pending
        for key, samples in times.items():
            medians[impl, index, *key] = statistics.median(samples)
    results = []
    logs_by_case = []
    for (name, n), calls in CASES.items():
        logs = [math.log(medians['Sharpest', i, name, n]/medians['Rust', i, name, n]) for i in range(7)]
        logs_by_case.append(logs)
        results.append(dict(Export=name, Rounds=n, CallsPerBatch=calls,
            ProcessMediansMs={impl: [medians[impl, i, name, n] for i in range(7)] for impl in ['Sharpest', 'Rust']},
            SharpestOverRust=exact_bounds(logs, 9)))
    geometric = exact_bounds([statistics.mean(row[i] for row in logs_by_case) for i in range(7)], 9)

    heap = {}
    for impl in ['Sharpest', 'Rust']:
        data = load(f'heap/{impl}.json.gz', 'heap', impl, 0)['Observations']
        assert sorted(data['PatchedImports']) == ['HeapAlloc', 'HeapFree', 'HeapReAlloc']
        pending = set(itertools.product(EXPORTS, ROUNDS, SEEDS))
        for row in data['Rows']:
            key = row['Export'], row['Rounds'], row['Seed']
            assert key in pending
            pending.remove(key)
            assert row['Actual'] == oracle(*key)
            for field, expected in heap_expected(*key, impl).items():
                assert row[field] == expected, (impl, key, field)
            assert row['PeakLiveHeapSizeBytes'] >= row['PeakLiveRequestedBytes']
        assert not pending
        heap[impl] = dict(VerifiedCalls=len(data['Rows']),
            LongRetained=next(row for row in data['Rows'] if (row['Export'], row['Rounds'], row['Seed']) == ('retained', 65536, 7)))

    memory_order = [dict(ProcessIndex=i, Implementation=['Empty', 'Sharpest', 'Rust'][(step+i) % 3])
                    for i in range(7) for step in range(3)]
    assert read(root/'memory/order.json') == memory_order
    memory = {}
    for item in memory_order:
        i, impl = item['ProcessIndex'], item['Implementation']
        observation = load(f'memory/{i}-{impl}.json.gz', 'memory', impl, i)['Observations']
        assert (observation['Export'], observation['Rounds'], observation['Seed'], observation['Warmups']) == ('retained', 65536, 7, 3)
        assert observation['Outputs'] == [7 if impl == 'Empty' else oracle('retained', 65536, 7)]*4
        assert [s['Stage'] for s in observation['Snapshots']] == ['BeforeLoad', 'AfterLoad', 'AfterWarmup', 'AfterWork']
        peak = 0
        for snapshot in observation['Snapshots']:
            assert snapshot['WorkingSet'] > 0 and snapshot['PrivateBytes'] > 0
            assert snapshot['PeakWorkingSet'] >= max(peak, snapshot['WorkingSet'])
            peak = snapshot['PeakWorkingSet']
            for field in ['WorkingSet', 'PeakWorkingSet', 'PrivateBytes']:
                memory.setdefault((impl, snapshot['Stage'], field), []).append(snapshot[field])
    assert all(left[1] <= right[0] for left, right in zip(sequence, sequence[1:])), 'overlapping sample processes'
    return dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False, FreshFullCompilerRegression=False,
        IndependentTimingProcesses=14, CheckedTimedOutputs=checked, ExactBootstrapResamples=7**7,
        WeightedBootstrapCompositions=1716, ComparisonFamily=9,
        Statistics='7 chronological implementation pairs; alternating order. Median of 15 fixed-call batches per case per process. Exact paired process bootstrap with all 823543 ordered resamples represented by multinomial weights. Bonferroni one-sided 95% bounds over eight cases plus their geometric mean.',
        TimingScope='FFI and output capture included; startup, loading, warmup, oracle, encoding and IO excluded. No heap hooks in timing processes.',
        ManagedAllocatedBytesDuringTimedCalls=host_allocations, ManagedCollectionsDuringTimedCalls=host_collections,
        Results=results, GeometricMean=geometric,
        RustExploratoryGeometricGatePassed=geometric['BonferroniOneSided95Upper'] <= 1.10,
        CasesAbove125=[dict(Export=r['Export'], Rounds=r['Rounds']) for r in results if r['SharpestOverRust']['GeometricMeanPairedProcessRatio'] > 1.25],
        Heap=heap, IndependentMemoryProcesses=21, VerifiedMemoryOutputs=84,
        ProcessMemoryMedians={impl: {stage: {field: statistics.median(memory[impl, stage, field])
            for field in ['WorkingSet', 'PeakWorkingSet', 'PrivateBytes']}
            for stage in ['BeforeLoad', 'AfterLoad', 'AfterWarmup', 'AfterWork']} for impl in ['Empty', 'Sharpest', 'Rust']},
        MemoryScope='Heap callbacks measure actual native requests and HeapSize extent, excluding allocator metadata and internal transient footprint. Separate uninstrumented process observations include host, images, allocator caches and OS noise; they do not establish application memory superiority.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    result = analyze(args.directory.resolve())
    text = json.dumps(result, indent=2)
    if args.save:
        with (args.directory/'analysis.json').open('x', encoding='utf-8') as output:
            output.write(text+'\n')
    print(text)
