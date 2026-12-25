"""Independently replay UTF-16 inputs, every timed scalar, statistics and heap calls."""
import argparse
from collections import Counter
from datetime import datetime
from functools import cache
import gzip
import hashlib
import json
import math
from pathlib import Path
import statistics
import struct
import xml.etree.ElementTree as ET

PARENT = 'benchmarks/results/2026-12-25-char-utf16-fastenshtein-win-x64'
PARENT_SHA = '851AC5BC449A8D77480786C30C1A206DF15158A579A00BAE4901D97C6EC72E11'
IMAGES = {'sharpest': ('4E84A2C8C7515B936DE2D0D38B72D316102CEC3A55E7AE6E6CFA9B9DDF8FFDA4', 0x1070),
          'rust': ('3D581A7260009F68C8AD8D115C34DEB9C67365FD200B0B2100C9FCF7BA55E7E2', 0x1000)}
ROW = struct.Struct('<iiiiqqqqII')
SOURCE_FILES = {'eng/measure-fastenshtein-costs.py', 'eng/analyze-fastenshtein-costs.py',
    'benchmarks/fastenshtein/cost-host/main.rs', 'benchmarks/fastenshtein/heap-host/Program.cs',
    'benchmarks/fastenshtein/heap-host/Host.csproj', 'benchmarks/fastenshtein/heap-host/packages.lock.json',
    'benchmarks/retained-objects/host/HeapObservation.cs', 'benchmarks/fastenshtein/main.rs',
    'modules/Fastenshtein/StaticLevenshtein.sp', 'third_party/fastenshtein/StaticLevenshtein.cs',
    'third_party/fastenshtein/LICENSE', 'third_party/fastenshtein/upstream.json',
    'global.json', 'Directory.Build.props'}


def require(value, message):
    if not value:
        raise ValueError(message)


def digest(data):
    return hashlib.sha256(data).hexdigest().upper()


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


@cache
def cases():
    # Regenerate code units independently of the collector and upstream algorithm.
    result = []
    patterns = [[0x4e2d, 0x6587, 0xd83d, 0xde00, 101, 769, 0, 65535],
                [0xd800, 65, 0xdfff, 0, 0xdc00, 65535, 0xdbff, 66]]
    for n, calls in ((8, 32768), (64, 1024), (256, 64)):
        a = [97+k % 23 for k in range(n)]
        near = [90 if k == n//2 else a[k] for k in range(n)]
        u, s = ([p[k % 8] for k in range(n)] for p in patterns)
        for label, x, y in [('equal', a, a), ('near', a, near),
                ('different', a, [1280+k % 19 for k in range(n)]),
                ('unicode', u, [u[(k+1) % n] for k in range(n)]),
                ('unpaired', s, [v ^ 1 for v in s])]:
            result.append(dict(Name=f'{label}-{n}', First=x, Second=y, Calls=calls))
    short = [k*257 % 65536 for k in range(257)]
    for label, x, y in [('empty-empty', [], []), ('empty-first', [], short), ('empty-second', short, [])]:
        result.append(dict(Name=label, First=x, Second=y, Calls=32768))
    long = [k*257 % 65536 for k in range(1024)]
    for label, x, y in [('asymmetric-long-first', long, long[:16]), ('asymmetric-long-second', long[:16], long)]:
        result.append(dict(Name=label, First=x, Second=y, Calls=512))
    for row in result:
        a, b = row['First'], row['Second']
        matrix = [[0]*(len(b)+1) for _ in range(len(a)+1)]
        for i in range(len(a)+1):
            matrix[i][0] = i
        for j in range(len(b)+1):
            matrix[0][j] = j
        for i, x in enumerate(a, 1):
            for j, y in enumerate(b, 1):
                matrix[i][j] = min(matrix[i-1][j]+1, matrix[i][j-1]+1, matrix[i-1][j-1]+(x != y))
        row['Expected'] = matrix[-1][-1]
    return result


@cache
def bundle():
    data = struct.pack('<i', 20)
    for row in cases():
        for key in ('First', 'Second'):
            data += struct.pack('<i', len(row[key])) + b''.join(struct.pack('<H', v) for v in row[key])
        data += struct.pack('<ii', row['Calls'], row['Expected'])
    return data


def order(index):
    state = (0x5EED7811+index) & 0xffffffff
    def shuffled(n):
        nonlocal state
        values = list(range(n))
        for i in range(n-1, 0, -1):
            state = (1664525*state+1013904223) & 0xffffffff
            j = state % (i+1)
            values[i], values[j] = values[j], values[i]
        return values
    return [(c, sample, impl) for sample in range(12) for c in shuffled(20) for impl in shuffled(2)]


@cache
def weights():
    def parts(n, width):
        if width == 1:
            yield (n,)
        else:
            for first in range(n+1):
                for tail in parts(n-first, width-1):
                    yield (first,)+tail
    values = [(p, math.factorial(7)//math.prod(math.factorial(n) for n in p)) for p in parts(7, 7)]
    require(len(values) == 1716 and sum(w for _, w in values) == 7**7, 'bootstrap enumeration error')
    return values


def bounds(logs):
    require(len(logs) == 7 and all(math.isfinite(x) for x in logs), 'invalid process statistics')
    values = sorted((math.exp(sum(n*x for n, x in zip(p, logs))/7), w) for p, w in weights())
    def quantile(rank):
        cumulative = 0
        for value, weight in values:
            cumulative += weight
            if cumulative > rank:
                return value
        raise ValueError('invalid weighted rank')
    return dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
        BonferroniOneSided95Lower=quantile(math.floor(0.05/21*7**7)),
        BonferroniOneSided95Upper=quantile(math.ceil((1-0.05/21)*7**7)-1))


def executable_ranges(data):
    require(data[:2] == b'MZ', 'not PE')
    pe = struct.unpack_from('<I', data, 0x3c)[0]
    require(data[pe:pe+4] == b'PE\0\0' and struct.unpack_from('<H', data, pe+4)[0] == 0x8664, 'not x64 PE')
    header = pe+24
    require(struct.unpack_from('<H', data, header)[0] == 0x20b and
        struct.unpack_from('<II', data, header+224) == (0, 0), 'CLR or non-native PE')
    count = struct.unpack_from('<H', data, pe+6)[0]
    at = header+struct.unpack_from('<H', data, pe+20)[0]
    ranges = []
    for i in range(count):
        entry = at+40*i
        size, rva = struct.unpack_from('<II', data, entry+8)
        if struct.unpack_from('<I', data, entry+36)[0] & 0x20000000:
            ranges.append((rva, rva+size))
    require(bool(ranges), 'no executable sections')
    return ranges


def verify(root, worktree=False, overlay=None):
    overlay = overlay or {}
    def raw(name):
        return overlay[name] if name in overlay else (root/name).read_bytes()
    def load(name):
        return json.loads(raw(name).decode('utf-8-sig'))
    origin = load('provenance.json')
    expected_scope = dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False,
        FreshFullCompilerRegression=False, TimingMeasured=True, NativeHeapMeasured=True,
        ProcessMemoryMeasured=False, BuildCostsMeasured=False, GCComparisonMeasured=False,
        ParentArchive=PARENT, ParentManifestSHA256=PARENT_SHA)
    require(all(origin[k] == v for k, v in expected_scope.items()), 'wrong evidence scope/parent')
    parent = Path(PARENT)
    require(digest((parent/'archive.json').read_bytes()) == PARENT_SHA, 'changed parent manifest')
    manifest = read(parent/'archive.json')
    require(set(manifest) == {p.relative_to(parent).as_posix() for p in parent.rglob('*') if p.is_file()}-{'archive.json'},
        'incomplete parent archive')
    require(all(digest((parent/n).read_bytes()) == value for n, value in manifest.items()), 'changed parent evidence')
    prior = read(parent/'provenance.json')
    inherited = load('inherited.json')
    require(inherited == load('preflight/parent-verification.json'), 'changed inherited verification')
    require(all(inherited[k] == v for k, v in dict(Tests=6859, FocusedTests=175, NativeExamples=29,
        GateInputs=600, FreshFullCompilerRegression=True, ScalarResults=1314320).items()), 'incomplete inherited gate')
    tests = ET.fromstring((parent/'verification/sharpest.trx').read_bytes()).findall('.//{*}UnitTestResult')
    require(len(tests) == 6859 and all(t.get('outcome') == 'Passed' for t in tests), 'inherited regression failed')
    if worktree:
        for name, value in prior['SourceSHA256'].items():
            if not name.endswith('.md'):
                require(digest(Path(name).read_bytes()) == value, 'inherited source drift: '+name)
    require(set(origin['SourceSHA256']) == SOURCE_FILES ==
        {p.relative_to(root/'sources').as_posix() for p in (root/'sources').rglob('*') if p.is_file()}, 'incomplete source snapshot')
    for name, value in origin['SourceSHA256'].items():
        require(digest(raw('sources/'+name)) == value, 'changed source: '+name)
        if name in prior['SourceSHA256']:
            require(value == prior['SourceSHA256'][name], 'inherited module/helper changed')
        if worktree:
            require(digest(Path(name).read_bytes()) == value, 'measurement source drift: '+name)
    image_names = {p.relative_to(root).as_posix() for folder in ('native', 'host', 'heap-host')
                   for p in (root/folder).rglob('*') if p.is_file()}
    require(image_names == set(origin['ImageSHA256']), 'incomplete image fingerprints')
    for name, value in origin['ImageSHA256'].items():
        require(digest(raw(name)) == value, 'changed image: '+name)
    for name, (value, _) in IMAGES.items():
        require(digest(raw(f'native/{name}.dll')) == value and
            raw(f'native/{name}.dll') == (parent/f'native/release/{name}.dll').read_bytes(), 'wrong frozen DLL')
        executable_ranges(raw(f'native/{name}.dll'))
    host_ranges = executable_ranges(raw('host/paired-host.exe'))
    require(load('heap-host/Host.runtimeconfig.json')['runtimeOptions']['framework'] ==
        {'name':'Microsoft.NETCore.App', 'version':'10.0.10'}, 'wrong heap host runtime')
    require(raw('inputs.bin') == bundle() and load('inputs.json') == cases(), 'wrong regenerated corpus/oracle')
    plan = load('plan.json')
    policy = dict(PrimaryBaseline='Rust', Carrier='Native', Processes=7, Samples=12, Warmups=10,
        Cases=20, OverallCaseIndices=list(range(15))+[18, 19], ComparisonFamily=21,
        ProcessStatistic='median of 12 paired sample log(SharpestTicks/RustTicks)',
        OverallStatistic='equal-weight mean of 17 nonempty case log ratios per process',
        Bootstrap='all 7^7 ordered process resamples; multinomial composition weights',
        Bounds='Bonferroni one-sided 95% lower and upper; family of 20 cases and overall',
        ExploratoryOverallUpperLimit=1.10, ExplainIndividualPointRatioAbove=1.25,
        TimingIncludes='dynamic C ABI call, module checks, algorithm, allocation/free and output store',
        TimingExcludes='startup, loading, decoding, warmup, heap hooks, validation, serialization',
        CPUCounters='Windows 100 ns units, quantized; zeros retained',
        ProcessMemoryMeasured=False, BuildCostsMeasured=False, GCComparisonMeasured=False,
        FullAcceptance=False, FreshFullCompilerRegression=False)
    require(plan == policy, 'changed predeclared policy')
    ready = load('preflight/ready.json')
    require(ready['PlanSHA256'] == digest(raw('plan.json')) and ready['InputsSHA256'] == digest(raw('inputs.bin')) and
        ready['HostSHA256'] == digest(raw('host/paired-host.exe')) and ready['NativeSHA256'] ==
        {n:digest(raw(f'native/{n}.dll')) for n in IMAGES}, 'predeclared input/image drift')
    require(load('preflight/busy-tools.json') == [], 'compiler/test tools overlapped timing preflight')
    commands = load('commands.json')
    require(commands == origin['Commands'], 'command ledger differs')
    require(len({c['Log'] for c in commands}) == len(commands) and all(c['ExitCode'] == 0 for c in commands), 'failed/duplicate commands')
    for c in commands:
        require((root/c['Log']).is_file(), 'missing command log')
        start, end = (datetime.fromisoformat(c[k]) for k in ('StartedAt', 'CompletedAt'))
        require(start.tzinfo is not None and end.tzinfo is not None and start < end, 'invalid command timestamps')
    require(all(datetime.fromisoformat(a['CompletedAt']) <= datetime.fromisoformat(b['StartedAt'])
        for a, b in zip(commands, commands[1:])), 'overlapping command processes')
    timing_commands = [c for c in commands if c['Log'].startswith('timing/')]
    require([c['Log'] for c in timing_commands] == [f'timing/{i}.log' for i in range(7)], 'missing/reordered workers')
    require(datetime.fromisoformat(ready['At']) < datetime.fromisoformat(timing_commands[0]['StartedAt']), 'policy sealed after timing')
    heap_commands = [c for c in commands if c['Log'].startswith('heap/')]
    require([c['Log'] for c in heap_commands] == ['heap/Sharpest.json', 'heap/Rust.json'] and
        datetime.fromisoformat(timing_commands[-1]['CompletedAt']) < datetime.fromisoformat(heap_commands[0]['StartedAt']), 'heap hook/timing overlap')
    require('release: 1.98.1' in raw('tools/rust.txt').decode() and 'LLVM version: 22.1.8' in raw('tools/rust.txt').decode(), 'wrong Rust carrier compiler')
    base = Path(origin['RecordedDirectory'])
    medians, case_logs, identities, durations, cpu_counts, metadata = {}, {}, set(), [], Counter(), []
    checked = 0
    for index, command in enumerate(timing_commands):
        args = [str(base/'host/paired-host.exe'), str(base/'native/sharpest.dll'), str(base/'native/rust.dll'),
            str(base/'inputs.bin'), str(index), str(index % 2), str(base/f'timing/{index}.bin')]
        require(command['Arguments'] == args, 'wrong actual worker invocation')
        data = gzip.decompress(raw(f'timing/{index}.bin.gz'))
        require(data[:8] == b'SPUTF016', 'wrong worker magic')
        n = struct.unpack_from('<I', data, 8)[0]
        meta = json.loads(data[12:12+n])
        require((meta['Carrier'], meta['ProcessIndex'], meta['LoadOrder'], meta['Warmups'], meta['Samples']) ==
            ('Native', index, index % 2, 10, 12), 'wrong worker policy')
        require(meta['PID'] == command['PID'] and meta['PID'] not in identities and meta['TID'] > 0, 'wrong/reused actual PID')
        identities.add(meta['PID'])
        created = meta['ProcessCreationFileTime']/10000000-11644473600
        require(datetime.fromisoformat(command['StartedAt']).timestamp()-0.2 <= created <=
            datetime.fromisoformat(command['CompletedAt']).timestamp(), 'creation time outside invocation')
        require(meta['Host'] == str(base/'host/paired-host.exe') and meta['HostBase'] > 0 and
            any(a <= meta['LoopEntry']-meta['HostBase'] < b for a, b in host_ranges), 'batch address outside actual host')
        require(meta['ClrModuleHandles'] == [0, 0, 0], 'CLR module present in carrier')
        require(meta['Frequency'] > 0 and meta['StartQpc'] > 0, 'invalid QPC')
        require(len(meta['Modules']) == 2, 'missing module metadata')
        for module, (name, (_, rva)) in zip(meta['Modules'], IMAGES.items()):
            require(module['Name'].lower() == name and module['Path'] == str(base/f'native/{name}.dll') and
                module['Base'] > 0 and module['Export']-module['Base'] == rva, 'wrong loaded DLL/address')
        require(meta['Modules'][0]['Base'] != meta['Modules'][1]['Base'], 'modules overlap')
        at, last, times = 12+n, meta['StartQpc'], {}
        for case, sample, impl in order(index):
            row = ROW.unpack_from(data, at)
            c, s, side, count, start, end, tcpu, pcpu, firstcpu, lastcpu = row
            require((c, s, side, count) == (case, sample, impl, cases()[case]['Calls']), 'wrong/missing/duplicate sample order')
            require(last <= start < end and tcpu >= 0 and pcpu >= 0 and firstcpu < 4096 and lastcpu < 4096, 'invalid QPC/CPU sample')
            at += ROW.size
            payload = data[at:at+4*count]
            require(payload == struct.pack('<i', cases()[case]['Expected'])*count, 'wrong full timed scalar outputs')
            at += 4*count
            last = end
            times[case, sample, impl] = end-start
            cpu_counts['ThreadZeroSamples'] += tcpu == 0
            cpu_counts['ProcessZeroSamples'] += pcpu == 0
            cpu_counts['ProcessorChangedSamples'] += firstcpu != lastcpu
            cpu_counts['ThreadCPU100ns'] += tcpu
            cpu_counts['ProcessCPU100ns'] += pcpu
            durations.append((end-start)/meta['Frequency']*1000)
            checked += count
        require(data[at:at+8] == b'SPUTFEND' and len(data) == at+20, 'truncated/trailing/missing footer')
        count, end = struct.unpack_from('<Iq', data, at+8)
        require(count == 480 and end >= last, 'invalid footer count/QPC')
        for case in range(20):
            case_logs[index, case] = statistics.median([math.log(times[case, s, 0]/times[case, s, 1]) for s in range(12)])
            for impl in range(2):
                medians[index, case, impl] = statistics.median([times[case, s, impl]/meta['Frequency']*1000 for s in range(12)])
        metadata.append(meta)
    results = []
    for c, row in enumerate(cases()):
        logs = [case_logs[i, c] for i in range(7)]
        results.append(dict(Case=c, Name=row['Name'], FirstLength=len(row['First']), SecondLength=len(row['Second']),
            Expected=row['Expected'], CallsPerBatch=row['Calls'], PairedProcessLogRatios=logs,
            ProcessBatchMediansMs={name:[medians[i, c, impl] for i in range(7)] for impl, name in enumerate(('Sharpest', 'Rust'))},
            SharpestOverRust=bounds(logs)))
    overall_logs = [statistics.mean(case_logs[i, c] for c in plan['OverallCaseIndices']) for i in range(7)]
    overall = bounds(overall_logs)
    heap = {}
    for name in ('Sharpest', 'Rust'):
        observations = load(f'heap/{name}.json')
        require(len(observations) == 20, 'missing heap observations')
        for c, item in enumerate(observations):
            m = len(cases()[c]['Second'])
            require((item['Case'], item['FirstLength'], item['SecondLength']) ==
                (c, len(cases()[c]['First']), m), 'wrong heap input')
            for field, export, size, requested, output, flag in [('Calibration', 'iat-control', 17, 17, 0, 0),
                    ('Heap', 'distance', m, 4*m, cases()[c]['Expected'], 8 if name == 'Sharpest' else 0)]:
                observed = item[field]
                blocks = int(requested > 0)
                expected = dict(PrimaryBaseline='Rust', Export=export, Count=size, Seed=0, Output=output,
                    Allocations=blocks, Frees=blocks, Reallocations=0, TotalRequestedBytes=requested,
                    TotalResizeRequestedBytes=0, PeakLiveRequestedBytes=requested, PeakLiveBlocks=blocks,
                    RemainingBlocks=0, RemainingRequestedBytes=0,
                    AllocationHistogram={f'{requested}/{flag}':1} if blocks else {})
                require(all(observed[k] == v for k, v in expected.items()), f'wrong calibrated heap: {name}/{c}/{field}')
                require(observed['PeakLiveHeapBytes'] >= requested and
                    (blocks != 0 or observed['PeakLiveHeapBytes'] == 0), 'invalid HeapSize extent')
        heap[name] = observations
    return dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False, FreshFullCompilerRegression=False,
        InheritedTests=6859, InheritedNativeExamples=29, InheritedGateInputs=600,
        NativeTimingProcesses=7, SamplesPerProcess=480, CheckedTimedScalarResults=checked,
        CaseCount=20, PrimaryOverallCases=17, ComparisonFamily=21, ExactOrderedBootstrapResamples=7**7,
        WeightedBootstrapCompositions=1716, OverallPairedProcessLogRatios=overall_logs, OverallSharpestOverRust=overall,
        ExploratoryOverallThresholdPassed=overall['BonferroniOneSided95Upper'] <= 1.10,
        CasesAbovePointRatio125=[r['Name'] for r in results if r['SharpestOverRust']['GeometricMeanPairedProcessRatio'] > 1.25],
        Cases=results, BatchMs=dict(Min=min(durations), Median=statistics.median(durations), Max=max(durations)),
        CPUCounterSummary=dict(cpu_counts), ProcessMetadata=metadata, HeapObservations=heap,
        ProcessMemoryMeasured=False, BuildCostsMeasured=False, GCComparisonMeasured=False,
        SourceFingerprints=len(SOURCE_FILES), ImageFingerprints=len(image_names), ParentCoveredFiles=len(manifest))


def damage_checks(root):
    rejected = []
    def reject(label, overlay):
        try:
            verify(root, overlay=overlay)
        except (ValueError, KeyError, TypeError, OSError, struct.error, IndexError, json.JSONDecodeError):
            rejected.append(label)
        else:
            raise ValueError('damaged evidence accepted: '+label)
    def change(label, name, action):
        data = read(root/name)
        action(data)
        reject(label, {name:json.dumps(data).encode()})
    for key, value in [('PrimaryBaseline', 'NET'), ('FreshFullCompilerRegression', True),
            ('FullAcceptance', True), ('ProcessMemoryMeasured', True), ('GCComparisonMeasured', True)]:
        change('false '+key, 'provenance.json', lambda d, k=key, v=value:d.update({k:v}))
    change('reweighted overall', 'plan.json', lambda d:d.update(OverallCaseIndices=[0]))
    change('missing parent tests', 'inherited.json', lambda d:d.update(Tests=0))
    change('changed heap output', 'heap/Sharpest.json', lambda d:d[0]['Heap'].update(Output=1))
    change('missing heap allocation', 'heap/Rust.json', lambda d:d[0]['Heap'].update(Allocations=0))
    change('failed positive calibration', 'heap/Rust.json', lambda d:d[0]['Calibration'].update(Allocations=0))
    change('live heap block', 'heap/Sharpest.json', lambda d:d[0]['Heap'].update(RemainingBlocks=1))
    change('wrong heap flag', 'heap/Sharpest.json', lambda d:d[0]['Heap'].update(AllocationHistogram={'32/0':1}))
    for name in ('sources/benchmarks/fastenshtein/cost-host/main.rs', 'native/sharpest.dll', 'native/rust.dll'):
        reject('changed '+name, {name:b'changed'})
    name = 'timing/0.bin.gz'
    data = gzip.decompress((root/name).read_bytes())
    n = struct.unpack_from('<I', data, 8)[0]
    at = 12+n
    def packed(label, action):
        changed = bytearray(data)
        action(changed)
        reject(label, {name:gzip.compress(changed, mtime=0)})
    packed('truncated worker', lambda d:d.pop())
    packed('trailing worker bytes', lambda d:d.extend(b'x'))
    packed('reordered sample', lambda d:struct.pack_into('<i', d, at+4, 99))
    packed('zero elapsed QPC', lambda d:struct.pack_into('<q', d, at+24, struct.unpack_from('<q', d, at+16)[0]))
    packed('negative CPU', lambda d:struct.pack_into('<q', d, at+32, -1))
    packed('wrong scalar', lambda d:struct.pack_into('<i', d, at+ROW.size, -1))
    def equal_sum(d):
        value = struct.unpack_from('<i', d, at+ROW.size)[0]
        struct.pack_into('<ii', d, at+ROW.size, value+1, value-1)
    packed('equal-sum wrong scalars', equal_sum)
    def meta_change(label, action):
        meta = json.loads(data[12:at])
        action(meta)
        text = json.dumps(meta).encode()
        reject(label, {name:gzip.compress(data[:8]+struct.pack('<I', len(text))+text+data[at:], mtime=0)})
    meta_change('wrong actual PID', lambda d:d.update(PID=0))
    meta_change('wrong actual export', lambda d:d['Modules'][0].update(Export=0))
    meta_change('wrong actual DLL path', lambda d:d['Modules'][1].update(Path='other.dll'))
    meta_change('CLR carrier', lambda d:d.update(ClrModuleHandles=[1, 0, 0]))
    meta_change('wrong load order', lambda d:d.update(LoadOrder=1))
    meta_change('invalid native batch address', lambda d:d.update(LoopEntry=0))
    return rejected


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--worktree', action='store_true')
    parser.add_argument('--damage-checks', action='store_true')
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    root = args.directory
    if (root/'archive.json').is_file():
        manifest = read(root/'archive.json')
        require(set(manifest) == {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},
            'incomplete sealed archive')
        require(all(digest((root/n).read_bytes()) == v for n, v in manifest.items()), 'sealed archive changed')
    result = verify(root, args.worktree)
    if args.damage_checks:
        result['RejectedDamagedCases'] = damage_checks(root)
    if args.save:
        target = root/'verification/result.json'
        target.parent.mkdir(exist_ok=True)
        with target.open('x', encoding='utf-8') as file:
            json.dump(result, file, indent=2)
    print(json.dumps(result, indent=2))
