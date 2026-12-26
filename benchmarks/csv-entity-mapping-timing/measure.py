"""Run or independently verify paired native CSV buffer measurements."""
from pathlib import Path
import datetime
import gzip
import hashlib
import itertools
import json
import math
import os
import shutil
import statistics
import struct
import subprocess
import sys
import time

sys.dont_write_bytecode = True
COUNTS = [0, 1, 7, 9, 10, 17, 257, 4096]
EXPORTS = ['buffer', 'direct_buffer']
RUNTIME_OVERRIDES = {name: '0' for name in ['DOTNET_TieredCompilation', 'DOTNET_TieredPGO', 'DOTNET_ReadyToRun']}
SEQUENCES = [
    ['parent', 'candidate', 'rust'], ['rust', 'candidate', 'parent'],
    ['candidate', 'parent', 'rust'], ['rust', 'parent', 'candidate'],
    ['parent', 'rust', 'candidate'], ['candidate', 'rust', 'parent'],
    ['parent', 'candidate', 'rust'],
]

def require(ok, message):
    if not ok:
        raise ValueError(message)

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def save(path, value):
    require(not path.exists(), 'Refuse overwrite: ' + str(path))
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')

def compositions(total, parts, prefix=()):
    if parts == 1:
        yield prefix + (total,)
    else:
        for n in range(total + 1):
            yield from compositions(total - n, parts - 1, prefix + (n,))

WEIGHTS = [(c, math.factorial(7) // math.prod(math.factorial(n) for n in c)) for c in compositions(7, 7)]
require(len(WEIGHTS) == 1716 and sum(w for _, w in WEIGHTS) == 7**7, 'Bootstrap weights')

def estimate(logs):
    require(len(logs) == 7 and all(math.isfinite(x) for x in logs), 'Seven finite process pairs')
    distribution = sorted((sum(n*x for n, x in zip(c, logs))/7, w) for c, w in WEIGHTS)
    def quantile(numerator):
        target = (7**7 * numerator + 339) // 340  # alpha=0.05 / 17
        cumulative = 0
        for value, weight in distribution:
            cumulative += weight
            if cumulative >= target:
                return math.exp(value)
        raise ValueError('Bootstrap quantile')
    return dict(ratio=math.exp(statistics.mean(logs)), lower=quantile(1), upper=quantile(339), family=17)

def run(parent, candidate, rust, output):
    root = Path(__file__).resolve().parents[2]
    host = root / 'benchmarks/csv-entity-mapping-timing/bin/Release/net10.0/Host.dll'
    require(host.is_file(), 'Build the timing host before sampling')
    output.mkdir(exist_ok=False, parents=True)
    inputs = output / 'inputs'
    inputs.mkdir()
    for name, path in [('parent', parent), ('candidate', candidate), ('rust', rust)]:
        shutil.copyfile(path, inputs / (name + '.dll'))
    # Preserve the exact host and runtime configuration used, so verification is
    # independent of subsequent builds in the working tree.
    for suffix in ['.dll', '.deps.json', '.runtimeconfig.json']:
        shutil.copyfile(host.with_suffix(suffix), inputs / ('Host' + suffix))
    plan = dict(batch=100000, samples=12, warmups=8, counts=COUNTS, exports=EXPORTS,
        sequences=SEQUENCES, runtime_overrides=RUNTIME_OVERRIDES, input_sha256={p.name: sha(p) for p in sorted(inputs.iterdir())},
        method='Per-process median; paired geometric ratios across seven triples; exact empirical process bootstrap. Each path/comparison has its own 17-member family (16 cases and aggregate); one-sided lower and upper alpha=0.05/17 separately. No joint confidence claim across families.',
        criteria='Candidate/parent aggregate and both 4096 cases upper<1; every case candidate/parent upper<=1.03. Candidate/Rust every case and aggregate upper<=1.10. Apply independently to both exports; report all failures.',
        scope='Copy entity buffer task including native allocation, FFI and output capture. Excludes startup, loading, warmup, compression and validation. No owned entity, total process memory, GC or build-speed claim.')
    save(output / 'plan.json', plan)
    launches = []
    for pair, sequence in enumerate(SEQUENCES):
        for position, name in enumerate(sequence):
            prefix = output / f'{pair:02d}-{name}'
            command = ['dotnet', str(inputs / 'Host.dll'), str(inputs / (name + '.dll')),
                str(prefix) + '.json', str(prefix) + '.bin.gz', str(pair), str(position)]
            started = datetime.datetime.now(datetime.timezone.utc).isoformat()
            start = time.perf_counter()
            result = subprocess.run(command, cwd=root, env={**os.environ, **RUNTIME_OVERRIDES}, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
            Path(str(prefix) + '.log').write_bytes(result.stdout)
            result.check_returncode()
            launches.append(dict(pair=pair, position=position, implementation=name, started_utc=started,
                elapsed_seconds=time.perf_counter()-start, command=command))
            print(pair, position, name, flush=True)
    save(output / 'launches.json', dict(plan_sha256=sha(output / 'plan.json'), launches=launches))

def verify(output):
    plan = json.loads((output / 'plan.json').read_text(encoding='utf-8'))
    launches = json.loads((output / 'launches.json').read_text(encoding='utf-8'))
    require((plan['batch'], plan['samples'], plan['warmups'], plan['counts'], plan['exports'], plan['sequences']) ==
        (100000, 12, 8, COUNTS, EXPORTS, SEQUENCES), 'Fixed sampling plan')
    expected_inputs = {'Host.dll', 'Host.deps.json', 'Host.runtimeconfig.json', 'parent.dll', 'candidate.dll', 'rust.dll'}
    require(set(plan['input_sha256']) == expected_inputs, 'Input inventory')
    for name, digest in plan['input_sha256'].items():
        require(sha(output / 'inputs' / name) == digest, 'Input identity ' + name)
    require(plan['runtime_overrides'] == RUNTIME_OVERRIDES, 'Host runtime policy')
    require(launches['plan_sha256'] == sha(output / 'plan.json'), 'Launch plan identity')
    expected_launches = [(p, i, name) for p, seq in enumerate(SEQUENCES) for i, name in enumerate(seq)]
    require(len(launches['launches']) == 21, 'Process count')
    cases = list(itertools.product(COUNTS, [0, 1], EXPORTS))
    medians, pids, outputs = {}, set(), 0
    for launch, expected in zip(launches['launches'], expected_launches):
        pair, position, name = expected
        require((launch['pair'], launch['position'], launch['implementation']) == expected, 'Launch order')
        prefix = output / f'{pair:02d}-{name}'
        report = json.loads(Path(str(prefix) + '.json').read_text(encoding='utf-8-sig'))
        require((report['Runtime'], report['Pair'], report['Position']) == ('10.0.10', pair, position), 'Process metadata')
        require(report['RuntimeOverrides'] == RUNTIME_OVERRIDES, 'Observed host runtime policy')
        require(report['Pid'] > 0 and report['Pid'] not in pids, 'Unique process'); pids.add(report['Pid'])
        require(report['LibrarySha256'] == plan['input_sha256'][name+'.dll'], 'Loaded DLL identity')
        require((report['Batch'], report['Samples'], report['Warmups'], report['Outputs']) == (100000, 12, 8, 38400000), 'Sampling shape')
        require(report['Frequency'] > 0 and len(report['Results']) == 32, 'Clock/case count')
        for (count, order, export), row in zip(cases, report['Results']):
            value = {1: 11, 7: 7777781, 9: 777777781}.get(count, 0)
            require((row['Count'], row['Order'], row['Export'], row['Expected']) == (count, order, export, value), 'Case oracle')
            require(len(row['Ticks']) == 12 and all(isinstance(t, int) and t > 0 for t in row['Ticks']), 'Samples')
            medians[pair, name, count, order, export] = statistics.median(row['Ticks']) / report['Frequency'] / 100000
        raw = Path(str(prefix) + '.bin.gz')
        require(sha(raw) == report['OutputSha256'], 'Raw output identity')
        with gzip.open(raw, 'rb') as stream:
            require(struct.unpack('<4i', stream.read(16)) == (0x31545053, 100000, 12, 32), 'Raw output header')
            for round in range(12):
                for slot in range(32):
                    index = (round*13 + slot) % 32
                    row = report['Results'][index]
                    require(struct.unpack('<iiq', stream.read(16)) == (index, round, row['Ticks'][round]), 'Raw sample order/time')
                    require(all(v == row['Expected'] for v in struct.unpack('<100000i', stream.read(400000))), 'Every timed output')
                    outputs += 100000
            require(not stream.read(1), 'Trailing raw output')
    families, failures = {}, []
    for export in EXPORTS:
        for numerator, denominator in [('candidate', 'rust'), ('candidate', 'parent'), ('parent', 'rust')]:
            rows, all_logs = [], []
            for count, order in itertools.product(COUNTS, [0, 1]):
                logs = [math.log(medians[p, numerator, count, order, export]/medians[p, denominator, count, order, export]) for p in range(7)]
                row = dict(count=count, order=order, **estimate(logs))
                rows.append(row); all_logs.append(logs)
            aggregate = estimate([statistics.mean(v[p] for v in all_logs) for p in range(7)])
            name = f'{export}:{numerator}/{denominator}'
            families[name] = dict(aggregate=aggregate, cases=rows)
            if numerator == 'candidate':
                limit = 1.10 if denominator == 'rust' else 1.03
                for row in rows:
                    if row['upper'] > limit:
                        failures.append(dict(family=name, count=row['count'], order=row['order'], criterion=f'upper<={limit}', actual=row['upper']))
                if denominator == 'parent':
                    for row in [aggregate] + [r for r in rows if r['count'] == 4096]:
                        if row['upper'] >= 1:
                            failures.append(dict(family=name, count=row.get('count', 'aggregate'), order=row.get('order'), criterion='upper<1', actual=row['upper']))
                elif aggregate['upper'] > 1.10:
                    failures.append(dict(family=name, count='aggregate', criterion='upper<=1.10', actual=aggregate['upper']))
    return dict(raw_outputs_verified=outputs, process_ids=sorted(pids), families=families,
        acceptance_failures=failures, method=plan['method'], scope=plan['scope'])

if __name__ == '__main__':
    if len(sys.argv) == 6 and sys.argv[1] == 'run':
        run(*(Path(p).resolve() for p in sys.argv[2:]))
    elif len(sys.argv) == 3 and sys.argv[1] == 'verify':
        print(json.dumps(verify(Path(sys.argv[2])), ensure_ascii=False, indent=2))
    else:
        raise SystemExit('measure.py run <parent.dll> <candidate.dll> <rust.dll> <new-directory> | verify <directory>')
