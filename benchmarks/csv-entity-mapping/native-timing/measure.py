"""Measure real CSV entity mapping DLLs before/after round173 and Rust, or replay every saved timed result."""
from pathlib import Path
from functools import cache
import datetime
import gzip
import hashlib
import importlib.util
import json
import math
import shutil
import statistics
import struct
import subprocess
import sys
import time

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[3]
ROW = struct.Struct('<iiiiqqqqII')
NAMES = ['parent', 'candidate', 'rust']
ORDERS = [[0, 1, 2], [2, 1, 0], [1, 0, 2], [2, 0, 1], [0, 2, 1], [1, 2, 0]]


def require(ok, message):
    if not ok:
        raise ValueError(message)


def load_module(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


REFERENCE = load_module('fastenshtein_cost_oracle', ROOT / 'eng/analyze-fastenshtein-costs.py')


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def save(path, data):
    require(not path.exists(), 'Refuse overwrite ' + str(path))
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')


@cache
def cases():
    rows = []
    for count in [0, 1, 7, 9, 10, 17, 257, 4096]:
        # All-seven decimal input; neither empty nor ten+ digits fit Int32.
        number = int('7' * count) if 0 < count <= 9 else None
        expected = number + 4 if number is not None else 0
        for order in [0, 1]:
            for export in [0, 1]:
                rows.append(dict(Name=f'n={count},order={order},export={export}', Count=count,
                    Order=order, Export=export, Calls=max(1024, min(65536, 4194304 // (count + 4))), Expected=expected))
    return rows


def bundle():
    return struct.pack('<i', 32) + b''.join(struct.pack('<iiiii', row['Count'], row['Order'],
        row['Export'], row['Calls'], row['Expected']) for row in cases())


def policy():
    return dict(processes=7, samples=12, warmups=8, cases=32, family=17,
        exports=['buffer', 'direct_buffer'], load_orders=[ORDERS[i % 6] for i in range(7)],
        statistic='Median of 12 paired sample log ratios within each native process; geometric mean across seven processes. Each export overall equally weights its 16 count/order cases, including count zero.',
        uncertainty='Exact 1716 multinomial bootstrap compositions, total weight 7^7. Each export/comparison has its own family of 16 cases and overall; one-sided lower and upper alpha=0.05/17 separately. No joint coverage claim across families.',
        criteria='After/before every case and overall upper<=1.03. After/Rust every case and overall upper<=1.10. Report evidence of improvement only when its upper<1. Preserve all failures; do not resample to pass.',
        scope='Native C ABI buffer/direct_buffer(count,order), unchanged real CsvRow mapping/direct task, allocation/free and every output store. Excludes startup, loading, warmup, validation and serialization. No owned entity, process-memory, GC, build-time or full-language acceptance claim.')


def image(path):
    data = path.read_bytes()
    ranges = REFERENCE.executable_ranges(data)
    start = struct.unpack_from('<I', data, 0x3c)[0]
    optional = start + 24
    table = optional + struct.unpack_from('<H', data, start + 20)[0]
    sections = [struct.unpack_from('<IIII', data, table + 40 * i + 8)
        for i in range(struct.unpack_from('<H', data, start + 6)[0])]
    def at(rva, n):
        for size, address, raw, offset in sections:
            if address <= rva and rva + n <= address + raw:
                return data[offset + rva - address:offset + rva - address + n]
        raise ValueError('RVA outside raw section')
    exports = {}
    rva = struct.unpack_from('<I', data, optional + 112)[0]
    if rva:
        directory = at(rva, 40)
        count = struct.unpack_from('<I', directory, 24)[0]
        functions, names, ordinals = struct.unpack_from('<III', directory, 28)
        for i in range(count):
            name_rva = struct.unpack('<I', at(names + i * 4, 4))[0]
            name = bytearray()
            while (char := at(name_rva + len(name), 1)) != b'\0':
                name += char
            ordinal = struct.unpack('<H', at(ordinals + i * 2, 2))[0]
            exports[name.decode()] = struct.unpack('<I', at(functions + ordinal * 4, 4))[0]
    return ranges, exports


def order(index):
    state = (0x5EED7811 + index) & 0xffffffff
    def shuffled(n):
        nonlocal state
        values = list(range(n))
        for i in range(n - 1, 0, -1):
            state = (1664525 * state + 1013904223) & 0xffffffff
            j = state % (i + 1)
            values[i], values[j] = values[j], values[i]
        return values
    return [(c, sample, side) for sample in range(12) for c in shuffled(32) for side in shuffled(3)]


def run(parent, candidate, rust, host, output):
    output.mkdir(parents=True, exist_ok=False)
    inputs = output / 'inputs'
    inputs.mkdir()
    for name, path in zip(NAMES + ['host'], [parent, candidate, rust, host]):
        shutil.copyfile(path, inputs / (name + ('.exe' if name == 'host' else '.dll')))
    (inputs / 'inputs.bin').write_bytes(bundle())
    plan = dict(policy=policy(), recorded_directory=str(output), input_sha256={p.name: sha(p) for p in sorted(inputs.iterdir())})
    save(output / 'plan.json', plan)
    launches = []
    for index in range(7):
        raw = output / f'{index}.bin'
        command = [str(inputs / 'host.exe'), *[str(inputs / (n + '.dll')) for n in NAMES],
            str(inputs / 'inputs.bin'), str(index), str(index % 6), str(raw)]
        started = datetime.datetime.now(datetime.timezone.utc).isoformat()
        start = time.perf_counter()
        with (output / f'{index}.log').open('xb') as log:
            process = subprocess.Popen(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
            code = process.wait()
        launches.append(dict(index=index, pid=process.pid, command=command, exit_code=code,
            started_utc=started, completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
            elapsed_seconds=time.perf_counter() - start))
        require(code == 0, 'Native worker failed; batch preserved')
        with raw.open('rb') as source, gzip.open(output / f'{index}.bin.gz', 'wb', compresslevel=6) as target:
            shutil.copyfileobj(source, target)
        raw.unlink()
        print('Completed native process', index, process.pid, flush=True)
    require(all(sha(inputs / n) == d for n, d in plan['input_sha256'].items()), 'Inputs changed during sampling')
    save(output / 'launches.json', dict(plan_sha256=sha(output / 'plan.json'), launches=launches))


def estimate(logs):
    require(len(logs) == 7 and all(math.isfinite(x) for x in logs), 'Seven finite process pairs')
    values = sorted((math.exp(sum(n*x for n, x in zip(c, logs))/7), w) for c, w in REFERENCE.weights())
    def quantile(rank):
        cumulative = 0
        for value, weight in values:
            cumulative += weight
            if cumulative > rank:
                return value
        raise ValueError('Weighted rank')
    return dict(ratio=math.exp(statistics.mean(logs)), lower=quantile(math.floor(0.05/17*7**7)),
        upper=quantile(math.ceil((1-0.05/17)*7**7)-1), process_logs=logs)


def verify(output):
    plan, launches = read(output / 'plan.json'), read(output / 'launches.json')
    require(plan['policy'] == policy(), 'Fixed measurement policy')
    require(set(plan['input_sha256']) == {'parent.dll', 'candidate.dll', 'rust.dll', 'host.exe', 'inputs.bin'}, 'Input inventory')
    for name, digest in plan['input_sha256'].items():
        require(sha(output / 'inputs' / name) == digest, 'Actual input identity ' + name)
    require((output / 'inputs/inputs.bin').read_bytes() == bundle(), 'Independent full-matrix case oracle')
    require(launches['plan_sha256'] == sha(output / 'plan.json') and len(launches['launches']) == 7, 'Launch plan/count')
    base = Path(plan['recorded_directory'])
    images = {n: image(output / 'inputs' / (n + '.dll')) for n in NAMES}
    host_ranges, _ = image(output / 'inputs/host.exe')
    pids, process_times, outputs, durations, metadata = set(), {}, 0, [], []
    prior_end = None
    for index, launch in enumerate(launches['launches']):
        command = [str(base / 'inputs/host.exe'), *[str(base / 'inputs' / (n + '.dll')) for n in NAMES],
            str(base / 'inputs/inputs.bin'), str(index), str(index % 6), str(base / f'{index}.bin')]
        require((launch['index'], launch['command'], launch['exit_code']) == (index, command, 0), 'Actual invocation')
        start, end = (datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc', 'completed_utc'])
        require(start < end and (prior_end is None or prior_end <= start) and launch['elapsed_seconds'] > 0, 'Sequential native processes')
        prior_end = end
        with gzip.open(output / f'{index}.bin.gz', 'rb') as stream:
            require(stream.read(8) == b'SPCSV174', 'Native record magic')
            size = struct.unpack('<I', stream.read(4))[0]
            require(0 < size < 100000, 'Metadata size')
            meta = json.loads(stream.read(size))
            require((meta['Carrier'], meta['ProcessIndex'], meta['LoadOrder'], meta['Warmups'], meta['Samples']) == ('Native', index, index % 6, 8, 12), 'Worker policy')
            require(meta['PID'] == launch['pid'] and meta['PID'] not in pids and meta['TID'] > 0, 'Unique actual process')
            pids.add(meta['PID'])
            created = meta['ProcessCreationFileTime'] / 10000000 - 11644473600
            require(start.timestamp() - 0.2 <= created <= end.timestamp(), 'Actual process creation time')
            require(meta['Host'] == command[0] and meta['HostBase'] > 0 and any(a <= meta['LoopEntry'] - meta['HostBase'] < b for a, b in host_ranges), 'Actual native host')
            require(meta['ClrModuleHandles'] == [0, 0, 0] and meta['Frequency'] > 0 and meta['StartQpc'] > 0, 'Native carrier/clock')
            require(len(meta['Modules']) == 3 and len({m['Base'] for m in meta['Modules']}) == 3, 'Three distinct modules')
            for name, module in zip(NAMES, meta['Modules']):
                require(module['Name'].lower() == name and module['Path'] == str(base / 'inputs' / (name + '.dll')) and module['Base'] > 0 and
                    len(module['Exports']) == 2 and all(address - module['Base'] == images[name][1][export] for address, export in zip(module['Exports'], policy()['exports'])), 'Actual module/export address')
            last, times = meta['StartQpc'], {}
            for case, sample, impl in order(index):
                c, s, side, count, begin, finish, thread_cpu, process_cpu, first_cpu, last_cpu = ROW.unpack(stream.read(ROW.size))
                require((c, s, side, count) == (case, sample, impl, cases()[case]['Calls']), 'Sample shape/order')
                require(last <= begin < finish and thread_cpu >= 0 and process_cpu >= 0 and first_cpu < 4096 and last_cpu < 4096, 'Sample clocks/CPU')
                payload = stream.read(count * 4)
                require(payload == struct.pack('<i', cases()[case]['Expected']) * count, 'Every timed scalar output')
                last = finish
                times[case, sample, impl] = finish - begin
                outputs += count
                durations.append((finish - begin) / meta['Frequency'] * 1000)
            require(stream.read(8) == b'SPCSVEND', 'Native footer')
            count, finish = struct.unpack('<Iq', stream.read(12))
            require(count == 1152 and finish >= last and not stream.read(1), 'Complete native records')
            process_times[index] = times
            metadata.append(meta)
    families, failures = {}, []
    for export, export_name in enumerate(policy()['exports']):
        for numerator, denominator in [('candidate', 'rust'), ('candidate', 'parent'), ('parent', 'rust')]:
            a, b = NAMES.index(numerator), NAMES.index(denominator)
            rows = []
            for case, row in enumerate(cases()):
                if row['Export'] != export:
                    continue
                logs = [statistics.median(math.log(process_times[i][case, s, a] / process_times[i][case, s, b]) for s in range(12)) for i in range(7)]
                rows.append(dict(case=case, name=row['Name'], **estimate(logs)))
            overall = estimate([statistics.mean(row['process_logs'][i] for row in rows) for i in range(7)])
            key = export_name + ':' + numerator + '/' + denominator
            families[key] = dict(cases=rows, overall=overall)
            if numerator == 'candidate':
                limit = 1.10 if denominator == 'rust' else 1.03
                for row in rows + [dict(name='overall', **overall)]:
                    if row['upper'] > limit:
                        failures.append(dict(comparison=key, case=row['name'], criterion=f'upper<={limit}', actual=row['upper']))
    return dict(raw_outputs_verified=outputs, process_ids=sorted(pids), families=families, acceptance_failures=failures,
        batch_ms=dict(min=min(durations), median=statistics.median(durations), max=max(durations)),
        process_metadata=metadata, policy=policy())


if __name__ == '__main__':
    if len(sys.argv) == 7 and sys.argv[1] == 'run':
        run(*(Path(p).resolve() for p in sys.argv[2:]))
    elif len(sys.argv) == 3 and sys.argv[1] == 'verify':
        print(json.dumps(verify(Path(sys.argv[2])), ensure_ascii=False, indent=2))
    else:
        raise SystemExit('measure.py run <parent.dll> <candidate.dll> <rust.dll> <native-host.exe> <new-directory> | verify <directory>')
