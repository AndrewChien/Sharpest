"""Verify frozen shared-index graph evidence and compare paired processes with Rust."""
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
import random
import statistics
import struct

CASES = {257: 1024, 65536: 16, 1048576: 1}
IMPLEMENTATIONS = ('sharpest', 'rust')
SAMPLER_SOURCES = {'Probe.cs', 'Measure.cs', 'shared-graph-sample.ps1'}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def read_json(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


@cache
def oracle(count, seed):
    checksum = seed & 65535
    for i in range(count):
        left = (i * 17 + (seed & 65535)) % count
        right = (i * 31 + (seed & 65535)) % count
        value = (i * 13 + seed) & 65535
        left_value = (left * 13 + seed) & 65535
        right_value = (right * 13 + seed) & 65535
        checksum = (checksum * 17 + value + left_value * 3 + right_value * 5) & 65535
    return checksum


def verify_provenance(root):
    sampling = root / 'process-sampling'
    provenance = read_json(sampling / 'provenance.json')
    require(provenance['PrimaryBaseline'] == 'Rust' and provenance['FullAcceptance'] is False,
            'Invalid provenance scope')
    baseline = (root / provenance['BaselineDirectory']).resolve()
    require(sha(baseline / 'summary.json') == provenance['BaselineSummarySHA256'],
            'Frozen baseline summary fingerprint mismatch')
    summary = read_json(baseline / 'summary.json')
    require(summary['PrimaryBaseline'] == 'Rust' and summary['FullAcceptance'] is False,
            'Invalid baseline scope')
    for name, expected in summary['SHA256'].items():
        path = baseline / name if name.startswith('native/') or '/' not in name else baseline / 'sources' / name
        require(sha(path) == expected, f'Frozen baseline fingerprint mismatch: {name}')
    sources = provenance['SamplerSHA256']
    require(SAMPLER_SOURCES <= sources.keys(), 'Missing sampler source fingerprint')
    for name, expected in sources.items():
        require(sha(sampling / name) == expected, f'Sampler fingerprint mismatch: {name}')
    require(sources['Probe.cs'] == summary['SHA256']['benchmarks/shared-graph/Probe.cs'],
            'Sampler oracle differs from frozen baseline')
    return baseline, provenance


def analyze(root):
    root = root.resolve()
    sampling = root / 'process-sampling'
    baseline, provenance = verify_provenance(root)
    medians, pids, frequencies, runtimes, timestamps = {}, set(), set(), set(), {}
    checked = 0
    for index, impl in itertools.product(range(7), IMPLEMENTATIONS):
        record = json.loads(gzip.decompress((sampling / f'{index}-{impl}.json.gz').read_bytes()))
        label = f'{index}/{impl}'
        require(record['PrimaryBaseline'] == 'Rust' and record['FullAcceptance'] is False, f'{label}: invalid scope')
        require(record['Implementation'] == impl and record['ProcessIndex'] == index, f'{label}: wrong process identity')
        require(record['BinarySHA256'] == sha(baseline / 'native' / f'{impl}.dll'), f'{label}: wrong DLL fingerprint')
        require(type(record['PID']) is int and record['PID'] > 0 and record['PID'] not in pids, f'{label}: invalid or reused PID')
        pids.add(record['PID'])
        require(record['HostArchitecture'] == 'X64', f'{label}: wrong host architecture')
        require(record['WarmupsPerCase'] == 3, f'{label}: wrong warmup count')
        runtime = record['HostRuntime']
        require(isinstance(runtime, str) and runtime.startswith('.NET '), f'{label}: missing host runtime')
        runtimes.add(runtime)
        timestamp = datetime.fromisoformat(record['RecordedAt'])
        require(timestamp.utcoffset() is not None, f'{label}: timestamp has no timezone')
        timestamps[index, impl] = timestamp
        frequency = record['StopwatchFrequency']
        require(type(frequency) is int and frequency > 0, f'{label}: invalid clock frequency')
        frequencies.add(frequency)
        require(record['SamplesPerCase'] == 12 and len(record['Samples']) == len(CASES) * 12, f'{label}: incomplete samples')
        pending = {(count, sample) for count in CASES for sample in range(12)}
        values = {}
        for sample in record['Samples']:
            key = sample['Count'], sample['Index']
            require(key in pending, f'{label}: unexpected or duplicate sample {key}')
            pending.remove(key)
            count, sample_index = key
            require(sample['Seed'] == 7 + sample_index * 13 and sample['Calls'] == CASES[count], f'{label}: wrong sample inputs')
            raw = base64.b64decode(sample['OutputsLittleEndianBase64'], validate=True)
            expected = oracle(count, sample['Seed'])
            require(len(raw) == sample['Calls'] * 4 and
                    all(value[0] == expected for value in struct.iter_unpack('<i', raw)), f'{label}: output mismatch')
            ticks = sample['ElapsedTicks']
            require(type(ticks) is int and ticks > 0, f'{label}: invalid elapsed time')
            values.setdefault(count, []).append(ticks * 1000 / frequency)
            checked += sample['Calls']
        require(not pending, f'{label}: missing samples')
        for count, times in values.items():
            medians[impl, index, count] = statistics.median(times)
    require(len(pids) == 14 and len(frequencies) == len(runtimes) == 1, 'Inconsistent process hosts')
    expected_order = [{'ProcessIndex': index, 'Implementation': impl} for index in range(7)
                      for impl in (IMPLEMENTATIONS if index % 2 == 0 else IMPLEMENTATIONS[::-1])]
    require(read_json(sampling / 'order.json') == expected_order, 'Wrong process order')
    ends = [timestamps[row['ProcessIndex'], row['Implementation']] for row in expected_order]
    require(all(left < right for left, right in zip(ends, ends[1:])), 'Timestamps disagree with process order')
    rng = random.Random(741123)
    boots = [[rng.randrange(7) for _ in range(7)] for _ in range(20000)]
    rows = []
    for count, calls in CASES.items():
        logs = [math.log(medians['sharpest', i, count] / medians['rust', i, count]) for i in range(7)]
        distribution = sorted(math.exp(sum(logs[j] for j in indices) / 7) for indices in boots)
        rows.append({
            'Count': count, 'CallsPerBatch': calls,
            'SharpestProcessMediansMs': [medians['sharpest', i, count] for i in range(7)],
            'RustProcessMediansMs': [medians['rust', i, count] for i in range(7)],
            'PairedGeometricMeanSharpestOverRust': math.exp(statistics.mean(logs)),
            'PairedProcessBootstrap95PercentUpper': distribution[math.ceil(.95 * len(distribution)) - 1],
        })
    return {
        'PrimaryBaseline': 'Rust', 'FullAcceptance': False,
        'IndependentProcesses': len(pids), 'CheckedTimedOutputs': checked,
        'Statistics': 'Seven paired chronological blocks; 12 samples per case/process; paired process medians; 20000 seeded paired-process bootstrap resamples; one-sided 95% upper bound. Exploratory on this host only. FFI/output capture timed; load, warmup, checks, encoding, IO, startup excluded.',
        'Results': rows,
        'Files': {path.name: sha(path) for path in sorted(sampling.iterdir())
                  if path.is_file() and path.name not in ('analysis.json', 'verification.json', 'provenance.json')},
        'Evidence': {'ProvenanceSHA256': sha(sampling / 'provenance.json'),
                     'BaselineSummarySHA256': provenance['BaselineSummarySHA256'],
                     'VerifiedBaselineFiles': len(read_json(baseline / 'summary.json')['SHA256']),
                     'VerifiedSamplerSources': len(provenance['SamplerSHA256']),
                     'HostRuntime': next(iter(runtimes)), 'HostArchitecture': 'X64'},
    }


def verify_saved(root, result):
    recorded = read_json(root / 'process-sampling' / 'analysis.json')
    # Historical summaries lack Evidence; their metrics and all recorded hashes must still agree.
    require(result.keys() - {'Evidence'} <= recorded.keys(), 'Saved analysis is incomplete')
    for key, value in recorded.items():
        require(key in result and value == result[key], f'Saved analysis mismatch: {key}')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    action = parser.add_mutually_exclusive_group()
    action.add_argument('--save', action='store_true')
    action.add_argument('--verify', action='store_true')
    args = parser.parse_args()
    result = analyze(args.directory)
    if args.verify:
        verify_saved(args.directory, result)
    rendered = json.dumps(result, indent=2) + chr(10)
    if args.save:
        with (args.directory / 'process-sampling' / 'analysis.json').open('x', encoding='utf-8', newline=chr(10)) as output:
            output.write(rendered)
    print(rendered, end='')
