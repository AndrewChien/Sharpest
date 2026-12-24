"""Replay production CPU startup, native closure, unchanged objects and Rust timing."""
import argparse
import base64
from datetime import datetime
import gzip
import hashlib
import json
import math
from pathlib import Path
import re
import runpy
import statistics
import struct
import xml.etree.ElementTree as ET

IMPLS = ('Production', 'Previous', 'Rust')
COMPARISONS = (('Production', 'Rust'), ('Production', 'Previous'), ('Previous', 'Rust'))
SCOPE = 'Production on-demand CRT CPU startup; same generated program objects, Rust primary, steady state and warmed DLL/EXE startup reported separately. No cold-start or full memory claim.'


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def coff_references(path):
    data = path.read_bytes()
    machine, _, _, table, count, _, _ = struct.unpack_from('<HHIIIHH', data)
    require(machine == 0x8664, 'COFF machine')
    names, index = set(), 0
    while index < count:
        at = table+18*index
        value, section, _, storage, aux = struct.unpack_from('<IhHBB', data, at+8)
        name = data[at:at+8]
        if name[:4] == bytes(4):
            name = data[table+18*count+struct.unpack_from('<I', name, 4)[0]:]
        name = name.split(b'\0', 1)[0].decode('ascii')
        if value == section == 0 and storage == 2:
            names.add(name)
        index += 1+aux
    return names


def analyze(root, worktree=None):
    if (root/'archive.json').exists():
        fingerprints = read(root/'archive.json')['SHA256']
        require(set(fingerprints) == {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'}, 'archive coverage')
        for name, value in fingerprints.items():
            require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/name) == value, 'archive fingerprint: '+name)
    origin = read(root/'origin.json')
    require(origin['PrimaryBaseline'] == 'Rust' and origin['FullAcceptance'] is False and origin['CompilerChanged'] is True and origin['Scope'] == SCOPE, 'scope')
    require(origin['ParentArchiveSHA256'] == sha(root/'parent-archive.json'), 'parent archive')
    parent = read(root/'parent-archive.json')['SHA256']
    require(origin['PreviousCompilerSHA256'] == parent['host/Sharpest.Compiler.dll'] and origin['RustSHA256'] == parent['baseline/rust.dll'] and
            origin['TimingHostSHA256'] == parent['timing-host/Host.dll'], 'parent inputs')
    require(origin['TimingHostSHA256'] == sha(root/'timing-host/Host.dll') and origin['RustSHA256'] == sha(root/'native/Rust/rust.dll'), 'frozen images')
    sources = origin['SourcesSHA256']
    require({'src/Sharpest.Compiler/NativeCpuStartup.cs', 'src/Sharpest.Compiler/NativeBuild.cs', 'tests/Sharpest.Compiler.Tests/CpuStartupTests.cs',
             'benchmarks/cpu-startup/Program.cs', 'benchmarks/cpu-startup/Scalar.sp', 'benchmarks/cpu-startup/Copy.sp',
             'eng/analyze-cpu-startup.py', 'eng/test-cpu-startup-evidence.py', 'eng/verify-stack-probes.py'} <= sources.keys(), 'source coverage')
    for name, value in sources.items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/'sources'/name) == value, 'source fingerprint')
        if worktree:
            require(sha(worktree/name) == value, 'worktree source: '+name)
    require(sources['benchmarks/strings/host/Program.cs'] == parent['sources/benchmarks/strings/host/Program.cs'], 'timing loop source')
    PE = runpy.run_path(str(root/'sources/eng/verify-stack-probes.py'))['PE']
    timing = runpy.run_path(str(root/'sources/eng/analyze-string-append-costs.py'))
    cases = timing['CASES']
    family = 3*(len(cases)+1)+6
    host_hash = sha(root/'hosts/Production/StartupProbe.dll')
    require(host_hash == sha(root/'hosts/Previous/StartupProbe.dll'), 'measurement hosts differ')
    compilers = {impl: sha(root/f'hosts/{impl}/Sharpest.Compiler.dll') for impl in ('Production', 'Previous')}
    require(compilers['Previous'] == origin['PreviousCompilerSHA256'] and compilers['Production'] != compilers['Previous'], 'compiler controls')
    identities, timeline, clocks, runtimes = set(), [], set(), set()

    def load(path, mode, impl, index=None):
        data = json.loads(gzip.decompress(path.read_bytes()))
        require((data['PrimaryBaseline'], data['FullAcceptance'], data['Mode'], data['Implementation']) == ('Rust', False, mode, impl), 'worker identity')
        require(data.get('ProcessIndex') == index, 'worker index')
        require(data['HostSHA256'] == host_hash and data['CompilerSHA256'] == compilers['Previous' if impl == 'Previous' else 'Production'], 'worker binaries')
        require(data['TieredCompilation'] == data['TieredPGO'] == '0' and data['ServerGC'] is False, 'runtime configuration')
        require(type(data['PID']) is int and data['PID'] > 0, 'PID')
        identity = data['PID'], data['ProcessStartUtc']
        require(identity not in identities, 'duplicate process identity')
        identities.add(identity)
        started, recorded, completed = [datetime.fromisoformat(data[k]) for k in ('ProcessStartUtc', 'RecordedAt', 'CompletedAt')]
        require(all(x.tzinfo is not None for x in (started, recorded, completed)) and started <= recorded < completed, 'worker time')
        timeline.append((recorded, completed))
        require(type(data['StopwatchFrequency']) is int and data['StopwatchFrequency'] > 0, 'clock')
        clocks.add(data['StopwatchFrequency'])
        require(isinstance(data['HostRuntime'], str) and data['HostRuntime'].startswith('.NET '), 'runtime')
        runtimes.add(data['HostRuntime'])
        return data

    images, checks, states, builds = [], 0, set(), {}
    for impl in ('Previous', 'Production'):
        data = load(root/f'build-{impl}.json.gz', 'build', impl)
        pending = {(level, fixture, kind) for level in ('O0', 'O2') for fixture in ('scalar', 'copy', 'append', 'fill')
                   for kind in (('DLL', 'EXE') if fixture in ('scalar', 'copy') else ('DLL',))}
        for row in data['Builds']:
            key = row['Level'], row['Fixture'], row['Kind']
            require(key in pending, 'build coverage')
            pending.remove(key)
            level, fixture, kind = key
            path = root/f'native/{impl}/{level}/{fixture}.{kind.lower()}'
            pe = PE(path)
            # DLL and EXE share a basename; each EXE build overwrites the same-name .obj, so use the DLL companion's saved object for DLLs below.
            require(row['BinarySHA256'] == sha(path) and row['Bytes'] == len(pe.data) and row['ElapsedTicks'] > 0, 'build image')
            require(set(pe.imports()) <= {'KERNEL32.DLL'}, 'native deployment closure')
            builds[impl, *key] = row
            images.append(dict(Implementation=impl, Level=level, Fixture=fixture, Kind=kind, Bytes=len(pe.data),
                EntryRVA=pe.u32(pe.optional+16), Imports=pe.imports(), BuildMilliseconds=row['ElapsedTicks']/data['StopwatchFrequency']*1000))
        require(not pending, 'missing builds')
        observation = load(root/f'check-{impl}.json.gz', 'check', impl)
        require([o['Level'] for o in observation['Observations']] == ['O0', 'O2'], 'check levels')
        for item in observation['Observations']:
            path = root/f'native/{impl}/{item["Level"]}/append.dll'
            require(item['BinarySHA256'] == sha(path), 'checked image')
            state = item['Before']
            require(state == item['After'], 'dispatch changed')
            if impl == 'Previous':
                require(state == dict(IsaAvailable=1, Favor=0), 'previous dispatch')
            else:
                require(set(state) == {'IsaAvailable', 'Favor'} and type(state['IsaAvailable']) is int and 1 <= state['IsaAvailable'] <= 6 and
                        type(state['Favor']) is int and 0 <= state['Favor'] <= 3, 'production dispatch')
                states.add(tuple(state[k] for k in ('IsaAvailable', 'Favor')))
            expected = {(name, n, k) for name in timing['EXPORTS'] for n in ((*range(13), 16) if name == 'self_append' else
                        (*range(130), 191, 192, 193, 255, 256, 257, 511, 512, 513, 1024, 4096)) for k in range(4)}
            for row in item['Outputs']['Outputs']:
                key = row['Export'], row['Count'], row['Kind']
                require(key in expected and row['Actual'] == timing['oracle'](*key), 'checked output')
                expected.remove(key)
                checks += 1
            require(not expected, 'missing checks')
    for level in ('O0', 'O2'):
        for fixture in ('scalar', 'copy', 'append', 'fill'):
            for kind in (('DLL', 'EXE') if fixture in ('scalar', 'copy') else ('DLL',)):
                a, b = (builds[impl, level, fixture, kind] for impl in ('Production', 'Previous'))
                require(a['ObjectSHA256'] == b['ObjectSHA256'], 'program object changed')
                extension = kind.lower()
                current = PE(root/f'native/Production/{level}/{fixture}.{extension}')
                previous = PE(root/f'native/Previous/{level}/{fixture}.{extension}')
                require(current.imports() == previous.imports(), 'new DLL dependency')
                obj = root/f'native/Production/{level}/{fixture}.{extension}.obj'
                require(sha(obj) == a['ObjectSHA256'], 'saved program object')
                needs = bool(coff_references(obj) & {'memcpy', 'memmove', 'memset'})
                require((current.u32(current.optional+16) != 0) == (kind == 'EXE' or needs), 'on-demand entry')
                if fixture == 'scalar':
                    for name in ('.text', '.pdata'):
                        old = next((s for s in previous.sections if s[0] == name), None)
                        new = next((s for s in current.sections if s[0] == name), None)
                        require((old is None) == (new is None) and (old is None or old[:4] == new[:4] and
                                previous.data[old[4]:old[4]+old[3]] == current.data[new[4]:new[4]+new[3]]), 'scalar code changed')
            if fixture in ('copy', 'append') or fixture == 'fill' and level == 'O2':
                for impl in ('Production', 'Previous'):
                    main = PE(root/f'native/{impl}/{level}/{fixture}.dll')
                    companion = PE(root/f'native/{impl}/{level}/{fixture}-symbols.dll')
                    require(main.u32(main.optional+16) == companion.u32(companion.optional+16), 'companion entry')
                    for name in ('.text', '.data'):
                        a, b = (next(s for s in image.sections if s[0] == name) for image in (main, companion))
                        require(a[:4] == b[:4] and main.data[a[4]:a[4]+a[3]] == companion.data[b[4]:b[4]+b[3]], 'companion mapping differs')
    codegen = {}
    for impl in IMPLS:
        binary = root/'native/Rust/rust.dll' if impl == 'Rust' else root/f'native/{impl}/O2/append.dll'
        pe = PE(binary)
        functions = {}
        for name in timing['EXPORTS']:
            rva, code = pe.function(pe.export(name))
            functions[name] = dict(RVA=rva, Bytes=len(code), SHA256=hashlib.sha256(code).hexdigest().upper())
        codegen[impl] = dict(Functions=functions, Bytes=len(pe.data), EntryRVA=pe.u32(pe.optional+16), Imports=pe.imports())
    for name, passed in (('full', 5612), ('focused', 26)):
        trx = ET.parse(root/f'regression/{name}.trx')
        counter = next(e for e in trx.iter() if e.tag.endswith('Counters'))
        require(int(counter.attrib['total']) == int(counter.attrib['passed']) == passed and int(counter.attrib['failed']) == 0, 'regression coverage')
    require('验证通过：构建、回归套件与原生示例。' in (root/'regression/full.log').read_text(encoding='utf-8-sig'), 'native examples')
    order = [dict(Mode=mode, ProcessIndex=i, Implementation=impls[(i+step) % len(impls)])
             for mode, impls in (('costs', IMPLS), ('startup', IMPLS[:2])) for i in range(7) for step in range(len(impls))]
    require(read(root/'sampling/order.json') == order, 'sampling order')
    medians, startup, child_ids, timed, allocated, collections, gc_batches = {}, {}, set(), 0, 0, 0, []
    for launch in order:
        mode, i, impl = launch['Mode'], launch['ProcessIndex'], launch['Implementation']
        data = load(root/f'sampling/{mode}-{i}-{impl}.json.gz', mode, impl, i)
        frequency = data['StopwatchFrequency']
        if mode == 'costs':
            binary = root/'native/Rust/rust.dll' if impl == 'Rust' else root/f'native/{impl}/O2/append.dll'
            require(data['BinarySHA256'] == sha(binary) and data['TimingHostSHA256'] == origin['TimingHostSHA256'] and
                    data['WarmupsPerCase'] == 10 and data['SamplesPerCase'] == 15, 'timing protocol')
            pending = {(*c, s) for c in cases for s in range(15)}
            times = {}
            for row in data['Samples']:
                case = row['Export'], row['Count'], row['Kind']
                key = (*case, row['Index'])
                require(key in pending, 'sample coverage')
                pending.remove(key)
                calls = 2048 if case[1] in (8, 257) else 8
                raw = base64.b64decode(row['OutputsLittleEndianBase64'], validate=True)
                require(row['Calls'] == calls and len(raw) == calls*4 and all(v[0] == timing['oracle'](*case) for v in struct.iter_unpack('<i', raw)), 'timed output')
                require(type(row['ElapsedTicks']) is int and row['ElapsedTicks'] > 0, 'elapsed ticks')
                require(type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes'] >= 0 and len(row['ManagedCollections']) == 3 and
                        all(type(v) is int and v >= 0 for v in row['ManagedCollections']), 'managed counters')
                allocated += row['ManagedAllocatedBytes']
                collections += sum(row['ManagedCollections'])
                if any(row['ManagedCollections']):
                    gc_batches.append(dict(Implementation=impl, ProcessIndex=i, Export=case[0], Count=case[1], Kind=case[2],
                                           SampleIndex=row['Index'], Collections=row['ManagedCollections']))
                timed += calls
                times.setdefault(case, []).append(row['ElapsedTicks']/frequency/calls*1e9)
            require(not pending, 'missing samples')
            for case, values in times.items():
                medians[impl, i, *case] = statistics.median(values)
        else:
            require(data['WarmupsPerFixture'] == 3 and data['SamplesPerFixture'] == 32, 'startup protocol')
            pending = {(f, s) for f in ('scalar', 'copy') for s in range(32)}
            times = {}
            for row in data['Samples']:
                fixture, sample = row['Fixture'], row['Index']
                require((fixture, sample) in pending, 'startup sample coverage')
                pending.remove((fixture, sample))
                base = root/f'native/{impl}/O2/{fixture}'
                require(row['DllSHA256'] == sha(base.with_suffix('.dll')) and row['ExeSHA256'] == sha(base.with_suffix('.exe')), 'startup images')
                require(row['ExitCode'] == 0 and row['Actual'] == (1 if fixture == 'scalar' else 0), 'startup output')
                child = row['ChildPID'], row['ChildStartUtc']
                require(type(child[0]) is int and child[0] > 0 and child not in child_ids, 'child identity')
                child_ids.add(child)
                if fixture == 'copy':
                    expected = dict(zip(('IsaAvailable', 'Favor'), next(iter(states)))) if impl == 'Production' else dict(IsaAvailable=1, Favor=0)
                    require(row['State'] == expected, 'startup dispatch')
                else:
                    require(row['State'] is None, 'scalar dispatch')
                for field in ('LoadTicks', 'FirstCallTicks', 'ExeTicks'):
                    value = row[field]
                    require(type(value) is int and value >= (0 if field == 'FirstCallTicks' else 1), 'startup ticks')
                    times.setdefault((fixture, field), []).append(value/frequency*1e9)
            require(not pending, 'missing startup samples')
            for case, values in times.items():
                startup[impl, i, *case] = statistics.median(values)
    require(len(identities) == 39 and len(states) == len(clocks) == len(runtimes) == 1 and len(child_ids) == 896, 'worker coverage')
    require(all(a[1] <= b[0] for a, b in zip(timeline, timeline[1:])), 'overlapping or reordered workers')

    def bounds(values, logarithmic):
        transformed = lambda x: math.exp(x) if logarithmic else x
        distribution = sorted((transformed(sum(n*x for n, x in zip(counts, values))/7), weight) for counts, weight in timing['weights']())

        def at(rank):
            total = 0
            for value, weight in distribution:
                total += weight
                if total > rank:
                    return value
            raise ValueError('quantile')

        return dict(Estimate=transformed(statistics.mean(values)), Lower=at(math.floor(.05/family*7**7)),
                    Upper=at(math.ceil((1-.05/family)*7**7)-1))

    comparisons = {}
    for numerator, denominator in COMPARISONS:
        rows, logs = [], []
        for case in cases:
            values = [math.log(medians[numerator, i, *case]/medians[denominator, i, *case]) for i in range(7)]
            logs.append(values)
            rows.append(dict(Export=case[0], Count=case[1], Kind=case[2], **bounds(values, True)))
        comparisons[numerator+'/'+denominator] = dict(Cases=rows, Aggregate=bounds([statistics.mean(v[i] for v in logs) for i in range(7)], True))
    startups = []
    for fixture in ('scalar', 'copy'):
        for field in ('LoadTicks', 'FirstCallTicks', 'ExeTicks'):
            values = {impl: [startup[impl, i, fixture, field] for i in range(7)] for impl in IMPLS[:2]}
            startups.append(dict(Fixture=fixture, Metric=field, ProcessMediansNs=values,
                ProductionMinusPreviousNs=bounds([a-b for a, b in zip(values['Production'], values['Previous'])], False)))
    result = dict(PrimaryBaseline='Rust', FullAcceptance=False, FullRegressionPassed=5612, FocusedPassed=26,
        VerifiedNativeOutputs=checks, VerifiedTimedOutputs=timed, IndependentTimingProcesses=21, IndependentStartupWorkers=14,
        VerifiedStartupDLLCalls=896, VerifiedNativeEXEStarts=896, DetectedState=dict(zip(('IsaAvailable', 'Favor'), next(iter(states)))),
        Images=images, Codegen=codegen, Comparisons=comparisons, Startup=startups, BonferroniFamilySize=family, CompilerSHA256=compilers,
        ManagedAllocatedBytesInTiming=allocated, ManagedCollectionsInTiming=collections,
        BatchesWithManagedCollections=gc_batches,
        ProcessMediansNsPerCall={impl: [[medians[impl, i, *case] for i in range(7)] for case in cases] for impl in IMPLS},
        StartupScope='DLL pages and filesystem are warmed, each DLL is unloaded after its first call. EXE time includes process creation/wait and observer bookkeeping. Not cold boot or pure detector latency.')
    if (root/'analysis.json').exists():
        require(read(root/'analysis.json') == result, 'stored analysis')
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--worktree', type=Path)
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    root = args.directory.resolve()
    result = analyze(root, args.worktree.resolve() if args.worktree else None)
    if args.save:
        require(not (root/'archive.json').exists(), 'archive already sealed')
        (root/'analysis.json').write_text(json.dumps(result, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')
        (root/'archive.json').write_text(json.dumps(dict(SHA256={p.relative_to(root).as_posix(): sha(p) for p in sorted(root.rglob('*')) if p.is_file()}), indent=2)+'\n', encoding='utf-8')
    print(json.dumps(result, ensure_ascii=False, indent=2))
