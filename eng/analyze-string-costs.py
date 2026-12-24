"""Replay string boundary outputs and paired process timing against Rust."""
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
import statistics
import struct

IMPLS = ('Previous', 'Sharpest', 'Rust')
CASES = [(name, n, kind) for name in ('scan', 'compare') for n in (252, 65532)
         for kind in range(5 if name == 'scan' else 4)]
PREFIXES = (0, 1, 6, 7, 8, 9, 14, 15, 16, 17, 23, 24, 25, 31, 32, 33, 63, 64, 65, 127, 128, 129, 255, 256, 257, 4096)
SEQUENCES = ('', '00', '7F', 'C280', 'DFBF', 'E0A080', 'ED9FBF', 'E4B8AD', 'F0908080', 'F48FBFBF', 'F09F9880',
             '80', 'BF', 'C080', 'C1BF', 'C2', 'C27F', 'E09F80', 'EDA080', 'EDBFBF', 'E0A0', 'F08FBFBF',
             'F4908080', 'F5808080', 'FF', 'F09080', 'F09080C0', '41E4B8', 'C3A980', '414200C2')
read = lambda p: json.loads(p.read_text(encoding='utf-8-sig'))
sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest().upper()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def decode(data):
    try:
        return len(data.decode('utf-8', errors='strict'))
    except UnicodeDecodeError as error:
        return ~error.start


@lru_cache(None)
def expected(name, n, kind):
    if name == 'compare':
        return int(n == 0 or kind == 0)
    chinese, mixed = '中'.encode(), 'A中😀e\u0301\0'.encode()
    data = bytearray(65+(i & 15) if kind in (0, 3) else chinese[i % len(chinese)] if kind == 1
                     else mixed[i % len(mixed)] if kind == 2 else (i*73+19) & 255 for i in range(n))
    if kind == 3 and n:
        data[-1] = 255
    return decode(data)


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
    family = 38  # 18 tasks + aggregate, for current/Rust and current/previous.
    require(len(logs) == 7 and all(math.isfinite(x) for x in logs), 'wrong paired process ratios')
    values = sorted((math.exp(sum(n*x for n, x in zip(counts, logs))/7), weight) for counts, weight in weights())
    def at(rank):
        cumulative = 0
        for value, weight in values:
            cumulative += weight
            if cumulative > rank:
                return value
        raise ValueError('invalid quantile rank')
    return dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
                BonferroniOneSided95Lower=at(math.floor(0.05/family*7**7)),
                BonferroniOneSided95Upper=at(math.ceil((1-0.05/family)*7**7)-1))


def analyze(root):
    origin = read(root/'origin.json')
    require(origin['PrimaryBaseline'] == 'Rust' and origin['FullAcceptance'] is False, 'wrong scope')
    require('release: 1.98.1' in origin['RustVersion'], 'wrong Rust version')
    require(origin['Settings'] == dict(Target='x86_64-pc-windows-msvc', CPU='x86-64', Optimization='O2', SharpestLLVM='20.1.2'), 'wrong settings')
    require(origin['PreviousCompilerSHA256'] == sha(root/'compilers/previous.dll'), 'wrong previous compiler')
    require(origin['CurrentCompilerSHA256'] == sha(root/'compilers/sharpest.dll'), 'wrong current compiler')
    for impl in ('previous', 'sharpest'):
        assembly = (root/f'compilers/{impl}.dll').read_bytes()
        for name in ('Utf8', 'Text'):
            require((root/f'compilers/{impl}-{name}.sp').read_bytes() in assembly, 'wrong embedded runtime source')
    host = sha(root/'host/Host.dll')
    identities, sequence = set(), []
    def load(relative, mode, impl, index):
        data = json.loads(gzip.decompress((root/relative).read_bytes()))
        require(data['PrimaryBaseline'] == 'Rust' and data['FullAcceptance'] is False, 'wrong worker scope')
        require((data['Mode'], data['Implementation'], data['ProcessIndex']) == (mode, impl, index), 'wrong worker identity')
        require(data['HostArchitecture'] == 'X64' and data['HostSHA256'] == host, 'wrong host')
        require(data['TieredCompilation'] == data['TieredPGO'] == '0', 'wrong tiering')
        require(data['BinarySHA256'] == sha(root/f'native/{impl.lower()}.dll'), 'wrong native image')
        start, end = (datetime.fromisoformat(data[key]) for key in ('RecordedAt', 'CompletedAt'))
        require(start.tzinfo is not None and start < end, 'wrong observation time')
        identity = data['PID'], start
        require(identity not in identities, 'duplicate worker')
        identities.add(identity)
        sequence.append((start, end))
        return data

    boundary_expected = {}
    for prefix, hex_sequence, suffix in itertools.product(PREFIXES, SEQUENCES, (0, 1, 8)):
        tail = bytes.fromhex(hex_sequence)
        packed = int.from_bytes(tail.ljust(4, b'\0'), 'little', signed=True)
        data = bytearray(65+(i & 15) for i in range(prefix+len(tail)+suffix))
        data[prefix:prefix+len(tail)] = tail
        value = decode(data)
        for padding in (0, 1, 7, 15):
            boundary_expected['prefix', prefix, packed, len(tail), suffix, padding] = value
        boundary_expected['construct', prefix, packed, len(tail), suffix, 0] = value if value < 0 else len(data)*8+value
    comparisons = {(n, k): int(n == 0 or k == 0) for n in (*range(66), 127, 128, 129, 255, 256, 257, 4096, 65532) for k in range(4)}
    for impl in IMPLS:
        observations = load(f'boundaries/{impl}.json.gz', 'string-boundaries', impl, 0)['Observations']
        pending = dict(boundary_expected)
        for row in observations['Rows']:
            key = tuple(row[k] for k in ('Export', 'Prefix', 'Packed', 'Width', 'Suffix', 'Padding'))
            require(key in pending and row['Actual'] == pending[key], 'wrong/duplicate boundary output')
            del pending[key]
        require(not pending, 'missing boundary output')
        pending = dict(comparisons)
        for row in observations['Comparisons']:
            key = row['Length'], row['Kind']
            require(key in pending and row['Actual'] == pending[key], 'wrong/duplicate comparison output')
            del pending[key]
        require(not pending, 'missing comparison output')

    order = [dict(ProcessIndex=i, Implementation=IMPLS[(i+step) % 3]) for i in range(7) for step in range(3)]
    require(read(root/'process-sampling/order.json') == order, 'wrong worker order')
    medians, checked, allocated, collections = {}, 0, 0, 0
    for item in order:
        index, impl = item['ProcessIndex'], item['Implementation']
        data = load(f'process-sampling/{index}-{impl}.json.gz', 'string-costs', impl, index)
        require(data['Warmups'] == 10 and data['SamplesPerCase'] == 15, 'wrong warmup/samples')
        frequency = data['StopwatchFrequency']
        require(type(frequency) is int and frequency > 0, 'invalid clock')
        pending = {(*case, sample) for case in CASES for sample in range(15)}
        times = {}
        for sample in data['Samples']:
            case = sample['Export'], sample['Length'], sample['Kind']
            key = (*case, sample['Index'])
            require(key in pending, 'unexpected/duplicate timing sample')
            pending.remove(key)
            calls = 4096 if case[1] == 252 else 32
            require(sample['Calls'] == calls, 'wrong call count')
            raw = base64.b64decode(sample['OutputsLittleEndianBase64'], validate=True)
            require(len(raw) == calls*4 and all(v[0] == expected(*case) for v in struct.iter_unpack('<i', raw)), 'wrong timed output')
            ticks = sample['ElapsedTicks']
            require(type(ticks) is int and ticks > 0, 'invalid elapsed time')
            require(type(sample['ManagedAllocatedBytes']) is int and sample['ManagedAllocatedBytes'] >= 0, 'invalid allocation counter')
            require(len(sample['ManagedCollections']) == 3 and all(type(n) is int and n >= 0 for n in sample['ManagedCollections']), 'invalid collection counter')
            times.setdefault(case, []).append(ticks/frequency/calls*1e9)
            checked += calls
            allocated += sample['ManagedAllocatedBytes']
            collections += sum(sample['ManagedCollections'])
        require(not pending, 'missing timing sample')
        for case, values in times.items():
            medians[impl, index, *case] = statistics.median(values)
    require(all(a[1] <= b[0] for a, b in zip(sequence, sequence[1:])), 'overlapping or reordered workers')
    require(len(identities) == 24, 'wrong process count')
    results, aggregates = [], {}
    all_logs = {'Rust': [], 'Previous': []}
    for case in CASES:
        ratios = {}
        for comparator in ('Rust', 'Previous'):
            logs = [math.log(medians['Sharpest', i, *case]/medians[comparator, i, *case]) for i in range(7)]
            all_logs[comparator].append(logs)
            ratios['SharpestOver'+comparator] = bounds(logs)
        results.append(dict(Export=case[0], Length=case[1], Kind=case[2],
                            ProcessMediansNsPerCall={impl: [medians[impl, i, *case] for i in range(7)] for impl in IMPLS}, **ratios))
    for comparator, logs in all_logs.items():
        aggregates['SharpestOver'+comparator] = bounds([statistics.mean(row[i] for row in logs) for i in range(7)])
    return dict(PrimaryBaseline='Rust', FullAcceptance=False, IndependentTimingProcesses=21, IndependentBoundaryProcesses=3,
                BoundaryOutputsPerImplementation=len(boundary_expected)+len(comparisons), CheckedTimedOutputs=checked,
                ManagedAllocatedBytesDuringTimedCalls=allocated, ManagedCollectionsDuringTimedCalls=collections,
                ExactBootstrapResamples=7**7, WeightedBootstrapCompositions=1716, ComparisonFamily=38,
                Statistics='Seven chronological process triples in rotating implementation order; median of 15 fixed-call batches per case. Exact paired process bootstrap with multinomial weights. Bonferroni one-sided 95% bounds over 18 cases plus aggregate for both comparisons.',
                TimingScope=origin['Scope'], Results=results, GeometricMeans=aggregates,
                RustExploratoryGatePassed=aggregates['SharpestOverRust']['BonferroniOneSided95Upper'] <= 1.10,
                RustPerCaseExploratoryGatePassed=all(r['SharpestOverRust']['BonferroniOneSided95Upper'] <= 1.10 for r in results),
                RegressionsAgainstPrevious=[{k: r[k] for k in ('Export', 'Length', 'Kind')} for r in results if r['SharpestOverPrevious']['BonferroniOneSided95Lower'] > 1])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    result = json.dumps(analyze(args.directory.resolve()), ensure_ascii=False, indent=2)
    if args.save:
        with (args.directory/'analysis.json').open('x', encoding='utf-8') as output:
            output.write(result+'\n')
    print(result)
