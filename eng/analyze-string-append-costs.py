"""Verify frozen string append tasks, paired process timing and separate memory observations."""
import argparse
import base64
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

IMPLS = ('Sharpest', 'Rust')
EXPORTS = ('append', 'concat_loop', 'self_append', 'dynamic_append')
CASES = [(name, count, kind) for name in EXPORTS
         for count in ((8, 16) if name == 'self_append' else (257, 4096) if name == 'concat_loop' else (257, 65536))
         for kind in range(4)]
SCOPE = '32 fixed string append/concat tasks; frozen native images, paired process timing and separate uninstrumented process memory. Not full language acceptance.'
SOURCE_PATHS = {'benchmarks/strings/host/Program.cs', 'benchmarks/strings/host/Host.csproj',
                'benchmarks/strings/host/packages.lock.json', 'eng/measure-string-append-costs.ps1',
                'eng/analyze-string-append-costs.py', 'eng/test-string-append-cost-evidence.py'}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


@lru_cache(None)
def oracle(export, count, kind):
    repeats = 2**count if export == 'self_append' else count+1 if export == 'dynamic_append' else count
    data = (('A', '中', '😀', 'e\u0301\0')[kind]*repeats).encode('utf-8')
    value = 17
    for byte in data:
        value = ((value*16777619)^byte)&0xFFFFFFFF
    return (value^len(data))&0x7FFFFFFF


def compositions(total, width):
    if width == 1:
        yield (total,)
    else:
        for first in range(total+1):
            for tail in compositions(total-first, width-1):
                yield (first,)+tail


@lru_cache(None)
def weights():
    result = [(counts, math.factorial(7)//math.prod(math.factorial(n) for n in counts))
              for counts in compositions(7, 7)]
    require(len(result) == 1716 and sum(w for _, w in result) == 7**7, 'wrong exact bootstrap weights')
    return result


def bounds(logs):
    require(len(logs) == 7 and all(math.isfinite(x) for x in logs), 'wrong paired process ratios')
    values = sorted((math.exp(sum(n*x for n, x in zip(counts, logs))/7), weight) for counts, weight in weights())

    def at(rank):
        cumulative = 0
        for value, weight in values:
            cumulative += weight
            if cumulative > rank:
                return value
        raise ValueError('wrong quantile rank')

    family = len(CASES)+1
    return dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
                BonferroniOneSided95Lower=at(math.floor(0.05/family*7**7)),
                BonferroniOneSided95Upper=at(math.ceil((1-0.05/family)*7**7)-1))


def analyze(root, worktree=None):
    if (root/'archive.json').exists():
        fingerprints = read(root/'archive.json')['SHA256']
        actual = {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'}
        require(actual == set(fingerprints), 'missing or unhashed archive files')
        for name, expected in fingerprints.items():
            relative = Path(name)
            require(not relative.is_absolute() and '..' not in relative.parts, 'invalid archive path')
            require(sha(root/relative) == expected, 'archive fingerprint mismatch: '+name)
    origin = read(root/'origin.json')
    require(origin['PrimaryBaseline'] == 'Rust' and origin['FullAcceptance'] is False and origin['Scope'] == SCOPE, 'wrong scope')
    require(origin['CompilerChanged'] is False and origin['FreshFullCompilerRegression'] is False, 'wrong compiler scope')
    baseline = root/'baseline'
    require(sha(baseline/'summary.json') == origin['BaselineSummarySHA256'], 'wrong frozen baseline')
    baseline_api = runpy.run_path(str(baseline/'verify.py'))
    baseline_result = baseline_api['verify'](baseline)
    require(baseline_result['NativeOutputs'] == 3496 and baseline_result['HeapObservations'] == 128, 'wrong baseline coverage')
    sources = origin['SourcesSHA256']
    require(SOURCE_PATHS <= sources.keys(), 'missing sampler source')
    for name, expected in sources.items():
        relative = Path(name)
        require(not relative.is_absolute() and '..' not in relative.parts, 'invalid source path')
        require(sha(root/'sources'/relative) == expected, 'sampler source mismatch')
        if worktree:
            require(sha(worktree/relative) == expected, 'worktree source mismatch: '+name)
    host = sha(root/'host/Host.dll')
    require(host == origin['HostSHA256'], 'wrong host image')
    require(origin['HostRuntimeConfigSHA256'] == sha(root/'host/Host.runtimeconfig.json') and
            origin['HostDepsSHA256'] == sha(root/'host/Host.deps.json'), 'wrong host runtime files')
    require(origin['ObserverLaunchProfile'] == 'dotnet exec with measurement host runtimeconfig and depsfile', 'wrong observer launch profile')
    pids, runtimes, frequencies, timeline = set(), set(), set(), []

    def load(relative, mode, impl, index):
        data = json.loads(gzip.decompress((root/relative).read_bytes()))
        require(data['PrimaryBaseline'] == 'Rust' and data['FullAcceptance'] is False, 'wrong worker scope')
        require((data['Mode'], data['Implementation'], data['ProcessIndex']) == (mode, impl, index), 'wrong worker identity')
        require(type(data['PID']) is int and data['PID'] > 0 and data['PID'] not in pids, 'duplicate or invalid PID')
        pids.add(data['PID'])
        require(data['HostArchitecture'] == 'X64' and data['HostSHA256'] == host, 'wrong worker host')
        require(data['ServerGC'] is False and data['TieredCompilation'] == data['TieredPGO'] == '0', 'wrong host configuration')
        runtime = data['HostRuntime']
        require(isinstance(runtime, str) and runtime.startswith('.NET '), 'invalid runtime')
        runtimes.add(runtime)
        expected_binary = None if impl == 'Empty' else sha(baseline/f'native/{impl.lower()}.dll')
        require(data['BinarySHA256'] == expected_binary, 'wrong worker native image')
        start, end = (datetime.fromisoformat(data[k]) for k in ('RecordedAt', 'CompletedAt'))
        require(start.tzinfo is not None and end.tzinfo is not None and start < end, 'invalid worker time')
        timeline.append((start, end))
        return data

    order = [dict(ProcessIndex=i, Implementation=impl) for i in range(7)
             for impl in (IMPLS if i % 2 == 0 else IMPLS[::-1])]
    require(read(root/'process-sampling/order.json') == order, 'wrong timing process order')
    medians, checked, allocated, collections, batch_times = {}, 0, 0, 0, []
    for item in order:
        index, impl = item['ProcessIndex'], item['Implementation']
        data = load(f'process-sampling/{index}-{impl}.json.gz', 'costs', impl, index)
        require(data['WarmupsPerCase'] == 10 and data['SamplesPerCase'] == 15, 'wrong warmup/sample count')
        frequency = data['StopwatchFrequency']
        require(type(frequency) is int and frequency > 0, 'invalid clock')
        frequencies.add(frequency)
        pending = {(*case, sample) for case in CASES for sample in range(15)}
        times = {}
        for row in data['Samples']:
            case = row['Export'], row['Count'], row['Kind']
            key = (*case, row['Index'])
            require(key in pending, 'unexpected or duplicate timing sample')
            pending.remove(key)
            calls = 2048 if case[1] in (8, 257) else 8
            require(row['Calls'] == calls, 'wrong call count')
            raw = base64.b64decode(row['OutputsLittleEndianBase64'], validate=True)
            require(len(raw) == calls*4 and all(v[0] == oracle(*case) for v in struct.iter_unpack('<i', raw)), 'wrong timed output')
            ticks = row['ElapsedTicks']
            require(type(ticks) is int and ticks > 0, 'invalid elapsed ticks')
            allocation = row['ManagedAllocatedBytes']
            require(type(allocation) is int and allocation >= 0, 'invalid managed allocation')
            gc = row['ManagedCollections']
            require(len(gc) == 3 and all(type(n) is int and n >= 0 for n in gc), 'invalid collection count')
            allocated += allocation
            collections += sum(gc)
            checked += calls
            batch_times.append(ticks/frequency*1000)
            times.setdefault(case, []).append(ticks/frequency/calls*1e9)
        require(not pending, 'missing timing sample')
        for case, values in times.items():
            medians[impl, index, *case] = statistics.median(values)
    rows, logs_by_case = [], []
    for case in CASES:
        logs = [math.log(medians['Sharpest', i, *case]/medians['Rust', i, *case]) for i in range(7)]
        logs_by_case.append(logs)
        rows.append(dict(Export=case[0], Count=case[1], Kind=case[2],
            ProcessMediansNsPerCall={impl: [medians[impl, i, *case] for i in range(7)] for impl in IMPLS}, SharpestOverRust=bounds(logs)))
    aggregate = bounds([statistics.mean(logs[i] for logs in logs_by_case) for i in range(7)])
    memory_order = [dict(ProcessIndex=i, Implementation=('Empty', *IMPLS)[(i+step) % 3]) for i in range(7) for step in range(3)]
    require(read(root/'memory/order.json') == memory_order, 'wrong memory process order')
    memory, memory_outputs = {}, 0
    for item in memory_order:
        index, impl = item['ProcessIndex'], item['Implementation']
        observation = load(f'memory/{index}-{impl}.json.gz', 'memory', impl, index)['Observations']
        require((observation['Export'], observation['Count'], observation['Kind'], observation['Warmups']) == ('append', 1048576, 2, 3), 'wrong memory workload')
        outputs = observation['Outputs']
        expected = 0 if impl == 'Empty' else oracle('append', 1048576, 2)
        require(len(outputs) == 4 and all(v == expected for v in outputs), 'wrong memory output')
        memory_outputs += len(outputs)
        snapshots = observation['Snapshots']
        require([s['Stage'] for s in snapshots] == ['BeforeLoad', 'AfterLoad', 'AfterWarmup', 'AfterWork'], 'wrong memory stages')
        previous_peak = 0
        for snapshot in snapshots:
            require(all(type(snapshot[k]) is int and snapshot[k] > 0 for k in ('WorkingSet', 'PeakWorkingSet', 'PrivateBytes')), 'invalid process memory')
            require(snapshot['PeakWorkingSet'] >= max(snapshot['WorkingSet'], previous_peak), 'invalid process peak')
            previous_peak = snapshot['PeakWorkingSet']
            for field in ('WorkingSet', 'PeakWorkingSet', 'PrivateBytes'):
                memory.setdefault((impl, snapshot['Stage'], field), []).append(snapshot[field])
    require(len(pids) == 35 and len(runtimes) == len(frequencies) == 1, 'wrong process/runtime/clock coverage')
    require(all(a[1] <= b[0] for a, b in zip(timeline, timeline[1:])), 'overlapping or reordered workers')
    heap = read(root/'heap/observations.json')
    require(len(heap) == 2 and {r['Implementation'] for r in heap} == {'sharpest', 'rust'}, 'wrong heap coverage')
    wanted = baseline_api['heap_oracle']('append', 1048576, 2)
    for row in heap:
        require(row['PrimaryBaseline'] == 'Rust' and (row['Export'], row['Count'], row['Seed']) == ('append', 1048576, 2), 'wrong heap workload')
        require(row['Output'] == oracle('append', 1048576, 2), 'wrong heap output')
        require(all(row[name] == value for name, value in wanted.items()), 'wrong actual heap behavior')
        require(row['PeakLiveHeapBytes'] >= row['PeakLiveRequestedBytes'], 'wrong heap extent')
    result = dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False, WorktreeMatched=bool(worktree),
        IndependentTimingProcesses=14, VerifiedTimedOutputs=checked, Cases=rows, AggregateSharpestOverRust=aggregate,
        RustExploratoryGatePassed=aggregate['BonferroniOneSided95Upper'] <= 1.10,
        RustPerCaseExploratoryGatePassed=all(r['SharpestOverRust']['BonferroniOneSided95Upper'] <= 1.10 for r in rows),
        ManagedAllocatedBytesInTiming=allocated, ManagedCollectionsInTiming=collections, BatchMillisecondsRange=[min(batch_times), max(batch_times)],
        HostRuntime=next(iter(runtimes)), StopwatchFrequency=next(iter(frequencies)), BonferroniFamilySize=len(CASES)+1,
        IndependentMemoryProcesses=21, VerifiedMemoryOutputs=memory_outputs,
        ProcessMemoryMedians={impl: {stage: {field: statistics.median(memory[impl, stage, field])
            for field in ('WorkingSet', 'PeakWorkingSet', 'PrivateBytes')}
            for stage in ('BeforeLoad', 'AfterLoad', 'AfterWarmup', 'AfterWork')} for impl in ('Empty', *IMPLS)},
        HeapObservations=heap, Baseline=baseline_result,
        MemoryScope='Requested heap excludes allocator metadata and realloc internal transient peaks. Uninstrumented process metrics include host, images and allocator caches; AfterWork is after native cleanup, and process peaks span all prior stages. Not live-buffer or full memory superiority.')
    if (root/'analysis.json').exists():
        stored = read(root/'analysis.json')
        comparison = dict(result)
        stored.pop('WorktreeMatched', None)
        comparison.pop('WorktreeMatched')
        require(stored == comparison, 'stored analysis differs from raw evidence')
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--worktree', type=Path)
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    result = analyze(args.directory.resolve(), args.worktree.resolve() if args.worktree else None)
    payload = json.dumps(result, ensure_ascii=False, indent=2)+'\n'
    if args.save:
        (args.directory/'analysis.json').write_text(payload, encoding='utf-8')
    print(payload)
