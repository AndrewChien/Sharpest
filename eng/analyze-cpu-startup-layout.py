"""Isolate dispatch on the exact production code/data layout, without native execution."""
import argparse
import base64
from datetime import datetime
import gzip
import json
import math
from pathlib import Path
import runpy
import statistics
import struct


def analyze(root, images_only=False):
    common = runpy.run_path(str(root/'sources/eng/analyze-cpu-startup.py'))
    read, sha, require = (common[k] for k in ('read', 'sha', 'require'))
    parent = read(root/'parent-archive.json')['SHA256']
    dispatch = read(root/'dispatch-archive.json')['SHA256']
    for local, upstream in (('baseline/production.dll', 'native/Production/O2/append.dll'),
                            ('baseline/sharpest.dll', 'native/Previous/O2/append.dll'),
                            ('baseline/rust.dll', 'native/Rust/rust.dll'),
                            ('native/append.obj', 'native/Production/O2/append.dll.obj'),
                            ('native/append.startup.obj', 'native/Production/O2/append.dll.startup.obj'),
                            ('parent-analysis.json', 'analysis.json')):
        require(sha(root/local) == parent[upstream], 'parent input: '+local)
    require(all(sha(p) == dispatch['host/'+p.name] for p in (root/'host').iterdir() if p.is_file()), 'frozen dispatch host')
    require(sha(root/'timing-host/Host.dll') == parent['timing-host/Host.dll'], 'frozen timing host')
    PE = runpy.run_path(str(root/'sources/eng/verify-stack-probes.py'))['PE']
    api = runpy.run_path(str(root/'sources/eng/analyze-string-append-costs.py'))
    actual, diagnostic = PE(root/'baseline/production.dll'), PE(root/'native/diagnostic.dll')
    sections = {}
    for name in ('.text', '.data'):
        a = next(s for s in actual.sections if s[0] == name)
        b = next(s for s in diagnostic.sections if s[0] == name)
        require(a[1:4] == b[1:4] and actual.data[a[4]:a[4]+a[3]] == diagnostic.data[b[4]:b[4]+b[3]], 'production layout: '+name)
        sections[name] = dict(RVA=a[2], VirtualBytes=a[1], RawBytes=a[3])
    require(actual.u32(actual.optional+16) != 0 and diagnostic.u32(diagnostic.optional+16) == 0, 'diagnostic entry')
    require(actual.imports() == diagnostic.imports() == ['KERNEL32.DLL'], 'diagnostic dependencies')
    require(all(actual.export(n) == diagnostic.export(n) for n in api['EXPORTS']), 'production exports')
    if images_only:
        return dict(ProductionSectionsPreserved=sections)
    if (root/'archive.json').exists():
        fingerprints = read(root/'archive.json')['SHA256']
        require(set(fingerprints) == {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'}, 'archive coverage')
        for name, value in fingerprints.items():
            require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/name) == value, 'fingerprint: '+name)
    impls = ('Frozen', 'Default', 'Initialized', 'Rust')
    binaries = dict(Frozen=root/'baseline/sharpest.dll', Default=root/'native/diagnostic.dll',
                    Initialized=root/'native/diagnostic.dll', Rust=root/'baseline/rust.dll')
    initial = dict(IsaAvailable=1, IsaEnabled=2, IsaInverted=2**64-1, Favor=0)
    identities, timeline, clocks, runtimes, states = set(), [], set(), set(), set()

    def load(path, mode, impl, index):
        data = json.loads(gzip.decompress(path.read_bytes()))
        require((data['PrimaryBaseline'], data['FullAcceptance'], data['CompilerChanged']) == ('Rust', False, False), 'diagnostic scope')
        require((data['Mode'], data['Fixture'], data['Implementation'], data['ProcessIndex']) == (mode, 'strings', impl, index), 'worker identity')
        require(data['HostSHA256'] == sha(root/'host/DispatchProbe.dll') and data['BinarySHA256'] == sha(binaries[impl]), 'worker images')
        require(data['HostArchitecture'] == 'X64' and data['TieredCompilation'] == data['TieredPGO'] == '0' and data['ServerGC'] is False, 'worker configuration')
        identity = data['PID'], data['RecordedAt']
        require(type(data['PID']) is int and data['PID'] > 0 and identity not in identities, 'duplicate identity')
        identities.add(identity)
        start, end = (datetime.fromisoformat(data[k]) for k in ('RecordedAt', 'CompletedAt'))
        require(start.tzinfo is not None and end.tzinfo is not None and start < end, 'worker timestamps')
        timeline.append((start, end))
        require(isinstance(data['HostRuntime'], str) and data['HostRuntime'].startswith('.NET '), 'worker runtime')
        runtimes.add(data['HostRuntime'])
        if impl in ('Default', 'Initialized'):
            require(data['Before'] == initial and data['After'] == data['Final'], 'dispatch lifetime')
            if impl == 'Default':
                require(data['After'] == initial and data['InitReturn'] is None, 'default state')
            else:
                state = data['After']
                expected = read(root/'parent-analysis.json')['DetectedState']
                require(data['InitReturn'] == 0 and set(state) == set(initial) and
                        all(type(v) is int for v in state.values()) and
                        all(state[k] == v for k, v in expected.items()), 'initialized state')
                states.add(tuple(state[k] for k in initial))
        else:
            require(all(data[k] is None for k in ('Before', 'After', 'Final', 'InitReturn')), 'control intervention')
        return data

    checked = 0
    for impl in ('Default', 'Initialized'):
        data = load(root/f'checks/{impl}.json.gz', 'check', impl, -1)
        pending = {(name, n, k) for name in api['EXPORTS'] for n in ((*range(13), 16) if name == 'self_append' else
                   (*range(130), 191, 192, 193, 255, 256, 257, 511, 512, 513, 1024, 4096)) for k in range(4)}
        require(data['Observation']['Implementation'] == impl, 'check implementation')
        for row in data['Observation']['Outputs']:
            case = row['Export'], row['Count'], row['Kind']
            require(case in pending and row['Actual'] == api['oracle'](*case), 'checked output')
            pending.remove(case)
            checked += 1
        require(not pending, 'missing check')
    order = []
    for i in range(7):
        sequence = [impls[(i+s) % 4] for s in range(4)]
        if i % 2:
            sequence.reverse()
        order += [dict(ProcessIndex=i, Implementation=impl) for impl in sequence]
    require(read(root/'process-sampling/order.json') == order, 'sampling order')
    cases, medians, timed, allocated, collections, gc_batches = api['CASES'], {}, 0, 0, 0, []
    for item in order:
        i, impl = item['ProcessIndex'], item['Implementation']
        data = load(root/f'process-sampling/{i}-{impl}.json.gz', 'costs', impl, i)
        require(data['TimingHostSHA256'] == sha(root/'timing-host/Host.dll') and data['WarmupsPerCase'] == 10 and data['SamplesPerCase'] == 15, 'timing protocol')
        frequency = data['StopwatchFrequency']
        require(type(frequency) is int and frequency > 0, 'clock')
        clocks.add(frequency)
        pending, times = {(*c, s) for c in cases for s in range(15)}, {}
        for row in data['Samples']:
            case = row['Export'], row['Count'], row['Kind']
            key = (*case, row['Index'])
            require(key in pending, 'sample coverage')
            pending.remove(key)
            calls = 2048 if case[1] in (8, 257) else 8
            raw = base64.b64decode(row['OutputsLittleEndianBase64'], validate=True)
            require(row['Calls'] == calls and len(raw) == calls*4 and all(v[0] == api['oracle'](*case) for v in struct.iter_unpack('<i', raw)), 'timed output')
            require(type(row['ElapsedTicks']) is int and row['ElapsedTicks'] > 0 and type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes'] >= 0 and
                    len(row['ManagedCollections']) == 3 and all(type(v) is int and v >= 0 for v in row['ManagedCollections']), 'timing counters')
            timed += calls
            allocated += row['ManagedAllocatedBytes']
            collections += sum(row['ManagedCollections'])
            if any(row['ManagedCollections']):
                gc_batches.append(dict(**item, Export=case[0], Count=case[1], Kind=case[2], SampleIndex=row['Index'], Collections=row['ManagedCollections']))
            times.setdefault(case, []).append(row['ElapsedTicks']/frequency/calls*1e9)
        require(not pending, 'missing sample')
        for case, values in times.items():
            medians[impl, i, *case] = statistics.median(values)
    require(len(identities) == 30 and len(clocks) == len(runtimes) == len(states) == 1, 'worker coverage')
    require(all(a[1] <= b[0] for a, b in zip(timeline, timeline[1:])), 'overlapping or reordered workers')
    comparisons, family = {}, 4*(len(cases)+1)

    def bounds(logs):
        distribution = sorted((math.exp(sum(n*x for n, x in zip(counts, logs))/7), w) for counts, w in api['weights']())

        def at(rank):
            cumulative = 0
            for value, weight in distribution:
                cumulative += weight
                if cumulative > rank:
                    return value
            raise ValueError('quantile')

        return dict(Estimate=math.exp(statistics.mean(logs)), Lower=at(math.floor(.05/family*7**7)), Upper=at(math.ceil((1-.05/family)*7**7)-1))

    for numerator, denominator in (('Frozen', 'Rust'), ('Default', 'Frozen'), ('Initialized', 'Default'), ('Initialized', 'Rust')):
        rows, logs = [], []
        for case in cases:
            values = [math.log(medians[numerator, i, *case]/medians[denominator, i, *case]) for i in range(7)]
            logs.append(values)
            rows.append(dict(Export=case[0], Count=case[1], Kind=case[2], **bounds(values)))
        comparisons[numerator+'/'+denominator] = dict(Cases=rows, Aggregate=bounds([statistics.mean(v[i] for v in logs) for i in range(7)]))
    result = dict(PrimaryBaseline='Rust', FullAcceptance=False, Scope='Same production code/data and RVAs; noentry diagnostic dispatch intervention only.',
                  ProductionSectionsPreserved=sections, Comparisons=comparisons, BonferroniFamilySize=family, VerifiedNativeOutputs=checked, VerifiedTimedOutputs=timed,
                  ManagedAllocatedBytesInTiming=allocated, ManagedCollectionsInTiming=collections, BatchesWithManagedCollections=gc_batches,
                  DetectedState=dict(zip(initial, next(iter(states)))))
    if (root/'analysis.json').exists():
        require(read(root/'analysis.json') == result, 'stored analysis')
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--images-only', action='store_true')
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    root = args.directory.resolve()
    result = analyze(root, args.images_only)
    common = runpy.run_path(str(root/'sources/eng/analyze-cpu-startup.py'))
    if args.save:
        common['require'](not args.images_only and not (root/'archive.json').exists(), 'archive already sealed')
        (root/'analysis.json').write_text(json.dumps(result, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')
        (root/'archive.json').write_text(json.dumps(dict(SHA256={p.relative_to(root).as_posix(): common['sha'](p) for p in sorted(root.rglob('*')) if p.is_file()}), indent=2)+'\n', encoding='utf-8')
    print(json.dumps(result, ensure_ascii=False, indent=2))
