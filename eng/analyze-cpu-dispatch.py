"""Replay the isolated CRT dispatch intervention without executing native code."""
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

IMPLS = ('Frozen', 'Default', 'Initialized', 'Rust')
COMPARISONS = (('Frozen', 'Rust'), ('Default', 'Frozen'), ('Initialized', 'Default'), ('Initialized', 'Rust'))
SCOPE = 'CPU dispatch intervention only; identical diagnostic DLL, explicit MSVC detection outside timing. Frozen Sharpest and Rust remain controls. No production, allocation or memory superiority claim.'
INITIAL = dict(IsaAvailable=1, IsaEnabled=2, IsaInverted=2**64-1, Favor=0)


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def analyze(root, worktree=None):
    if (root/'archive.json').exists():
        fingerprints = read(root/'archive.json')['SHA256']
        require(set(fingerprints) == {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'}, 'archive coverage')
        for name, value in fingerprints.items():
            require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/name) == value, 'archive fingerprint: '+name)
    origin = read(root/'origin.json')
    require(origin['PrimaryBaseline'] == 'Rust' and origin['FullAcceptance'] is False and origin['Scope'] == SCOPE, 'scope')
    require(all(origin[k] is False for k in ('CompilerChanged', 'ProductionInitializationChanged', 'FullCompilerRegressionRerun')), 'production scope')
    require(sha(root/'baseline/source-manifest.json') == origin['InputManifestSHA256'] and
            sha(root/'baseline/timing-origin.json') == origin['TimingOriginSHA256'], 'input manifests')
    baseline, timing = read(root/'baseline/source-manifest.json'), read(root/'baseline/timing-origin.json')
    require(timing['BaselineSummarySHA256'] == origin['InputManifestSHA256'], 'parent archive relationship')
    for name in ('sharpest.obj', 'sharpest.dll', 'rust.dll'):
        require(sha(root/'baseline'/name) == baseline['SHA256']['native/'+name], 'frozen binary or object')
    for name, field in (('Host.dll', 'HostSHA256'), ('Host.deps.json', 'HostDepsSHA256'), ('Host.runtimeconfig.json', 'HostRuntimeConfigSHA256')):
        require(sha(root/'timing-host'/name) == timing[field], 'frozen timing host')
    sources = origin['SourcesSHA256']
    required_sources = {'benchmarks/cpu-dispatch/Program.cs', 'benchmarks/cpu-dispatch/DispatchProbe.csproj',
        'benchmarks/cpu-dispatch/packages.lock.json', 'benchmarks/strings/host/Program.cs', 'benchmarks/memory-primitives/Probe.cs',
        'benchmarks/memory-primitives/intrinsics.ll', 'eng/analyze-cpu-dispatch.py', 'eng/measure-cpu-dispatch.ps1',
        'eng/test-cpu-dispatch-evidence.py', 'eng/verify-cpu-dispatch.py', 'eng/analyze-string-append-costs.py', 'eng/verify-memory-primitives.py',
        'eng/verify-stack-probes.py', 'eng/verify-ref-local-codegen.py'}
    require(required_sources <= sources.keys(), 'source coverage')
    for name, value in sources.items():
        source = root/'sources'/name
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(source) == value, 'source fingerprint')
        if worktree:
            require(sha(source) == sha(worktree/name), 'worktree source: '+name)
    require(origin['TimingHostSourceSHA256'] == sha(root/'sources/benchmarks/strings/host/Program.cs') ==
            timing['SourcesSHA256']['benchmarks/strings/host/Program.cs'], 'timing loop source')
    eng = root/'sources/eng'
    api = runpy.run_path(str(eng/'analyze-string-append-costs.py'))
    memory = runpy.run_path(str(eng/'verify-memory-primitives.py'))
    PE, cases = memory['PE'], api['CASES']
    images = {}
    for name in ('diagnostic', 'O0', 'O2'):
        pe = PE(root/f'native/{name}.dll')
        require(pe.u32(pe.optional+16) == 0 and pe.imports() == (['KERNEL32.DLL'] if name == 'diagnostic' else []), 'diagnostic deployment closure')
        mapping = (root/f'native/{name}.map').read_text(encoding='utf-8-sig')
        symbols = {}
        for symbol in ('__isa_available_init', 'memcpy', 'memmove', '__isa_available', '__isa_enabled', '__isa_inverted', '__favor'):
            match = re.search(r'^\s+\w+:\w+\s+'+re.escape(symbol)+r'\s+([0-9a-fA-F]{16})\s+(?:f\s+)?(\S+)', mapping, re.M)
            require(match is not None, 'missing runtime symbol')
            require(match[2].startswith('libvcruntime:' if symbol in ('memcpy', 'memmove') else 'libcmt:'), 'runtime provider')
            symbols[symbol] = int(match[1], 16)-struct.unpack_from('<Q', pe.data, pe.optional+24)[0]
        for alias, symbol in (('cpu_init', '__isa_available_init'), ('isa_available', '__isa_available'), ('isa_enabled', '__isa_enabled'),
                              ('isa_inverted', '__isa_inverted'), ('favor', '__favor')):
            require(pe.export(alias) == symbols[symbol], 'dispatch export binding')
        require(symbols['memcpy'] == symbols['memmove'], 'copy/move alias')
        defaults = {field: int.from_bytes(pe.data[pe.offset(symbols[symbol]):pe.offset(symbols[symbol])+width], 'little')
                    for field, symbol, width in (('IsaAvailable', '__isa_available', 4), ('IsaEnabled', '__isa_enabled', 4),
                                                ('IsaInverted', '__isa_inverted', 8), ('Favor', '__favor', 4))}
        require(defaults == INITIAL, 'PE dispatch defaults')
        init_match = re.search(r'^\s+(\w+:\w+)\s+__isa_available_init\s', mapping, re.M)
        section = re.search(r'^\s+'+re.escape(init_match[1])+r'\s+([0-9a-fA-F]+)H\s+[.]text\$mn\s+CODE\s*$', mapping, re.M)
        require(section is not None, 'CPU initializer code section')
        # MSVC splits this function across several .pdata fragments; the first range is only its prologue.
        init_size = int(section[1], 16)
        at = pe.offset(symbols['__isa_available_init'])
        init = pe.data[at:at+init_size]
        require(b'\x0f\xa2' in init and b'\x0f\x01\xd0' in init, 'missing real CPUID/XGETBV detection')
        copy_rva, copy = pe.function(symbols['memcpy'])
        images[name] = dict(Bytes=len(pe.data), Symbols=symbols, InitBytes=len(init), CopyBytes=len(copy), Imports=pe.imports())
    # The relink moves memcpy; all other bytes of the four measured Sharpest functions must stay identical.
    frozen = PE(root/'baseline/sharpest.dll')
    diagnostic = PE(root/'native/diagnostic.dll')
    kernels, frozen_targets = {}, set()
    for name in api['EXPORTS']:
        old_rva, old_code = frozen.function(frozen.export(name))
        new_rva, new_code = diagnostic.function(diagnostic.export(name))
        require(old_rva == new_rva and len(old_code) == len(new_code), 'kernel layout changed')
        old, new = bytearray(old_code), bytearray(new_code)
        calls = []
        for at in range(len(new)-4):
            if new[at] == 0xE8 and new_rva+at+5+struct.unpack_from('<i', new, at+1)[0] == images['diagnostic']['Symbols']['memcpy']:
                require(old[at] == 0xE8, 'copy call removed')
                target = old_rva+at+5+struct.unpack_from('<i', old, at+1)[0]
                frozen_targets.add(target)
                calls.append(dict(CallRVA=new_rva+at, FrozenTarget=target, DiagnosticTarget=images['diagnostic']['Symbols']['memcpy']))
                old[at+1:at+5] = new[at+1:at+5] = bytes(4)
        require(len(calls) == 2 and old == new, 'kernel differs beyond copy target relocation')
        kernels[name] = dict(RVA=old_rva, Bytes=len(old_code), CopyCalls=calls, NormalizedSHA256=hashlib.sha256(new).hexdigest().upper())
    require(len(frozen_targets) == 1 and len(frozen.function(next(iter(frozen_targets)))[1]) == images['diagnostic']['CopyBytes'], 'frozen memcpy target')
    build = read(root/'build.json')
    require([r['Name'] for r in build['Links']] == ['diagnostic', 'O0', 'O2'], 'build coverage')
    for row in build['Links']:
        name = row['Name']
        require(row['BinarySHA256'] == sha(root/f'native/{name}.dll'), 'linked image')
        obj = root/'baseline/sharpest.obj' if name == 'diagnostic' else root/f'native/{name}.obj'
        require(row['ObjectSHA256'] == sha(obj), 'linked object')
        require(all(flag in row['Arguments'] for flag in ('/noentry', '/nodefaultlib', '/opt:ref', '/opt:icf', '/Brepro')), 'link contract')
    binaries = {'Frozen': root/'baseline/sharpest.dll', 'Rust': root/'baseline/rust.dll',
                'Default': root/'native/diagnostic.dll', 'Initialized': root/'native/diagnostic.dll'}
    identities, pids, timeline, states, runtimes, frequencies = set(), [], [], set(), set(), set()

    def load(path, mode, fixture, implementation, index):
        data = json.loads(gzip.decompress(path.read_bytes()))
        require(data['PrimaryBaseline'] == 'Rust' and data['FullAcceptance'] is False and data['CompilerChanged'] is False, 'worker scope')
        require((data['Mode'], data['Fixture'], data['Implementation'], data['ProcessIndex']) == (mode, fixture, implementation, index), 'worker identity')
        identity = data['PID'], data['RecordedAt']
        require(type(data['PID']) is int and data['PID'] > 0 and identity not in identities, 'worker process identity')
        identities.add(identity)
        pids.append(data['PID'])
        require(data['HostSHA256'] == sha(root/'host/DispatchProbe.dll') and data['HostArchitecture'] == 'X64', 'worker host')
        require(data['TieredCompilation'] == data['TieredPGO'] == '0' and data['ServerGC'] is False, 'host configuration')
        require(isinstance(data['HostRuntime'], str) and data['HostRuntime'].startswith('.NET '), 'runtime format')
        runtimes.add(data['HostRuntime'])
        binary = binaries[implementation] if fixture == 'strings' else root/f'native/{fixture}.dll'
        require(data['BinarySHA256'] == sha(binary), 'worker binary')
        if implementation in ('Default', 'Initialized'):
            require(data['Before'] == INITIAL and data['Final'] == data['After'], 'dispatch lifetime')
            if implementation == 'Default':
                require(data['After'] == INITIAL and data['InitReturn'] is None, 'default intervention')
            else:
                state = data['After']
                require(data['InitReturn'] == 0 and set(state) == set(INITIAL) and all(type(v) is int for v in state.values()), 'initialization result')
                require(1 <= state['IsaAvailable'] <= 6 and state['IsaEnabled'] & (1 << state['IsaAvailable']) and
                        0 <= state['IsaInverted'] < 2**64 and 0 <= state['Favor'] <= 3, 'detected capabilities')
                states.add(tuple(state[k] for k in INITIAL))
        else:
            require(all(data[k] is None for k in ('Before', 'After', 'Final', 'InitReturn')), 'control intervention')
        start, end = [datetime.fromisoformat(data[k]) for k in ('RecordedAt', 'CompletedAt')]
        require(start.tzinfo is not None and end.tzinfo is not None and start < end, 'worker timestamps')
        timeline.append((start, end))
        return data

    check_order = [dict(Fixture=f, Implementation=i) for f in ('strings', 'O0', 'O2') for i in ('Default', 'Initialized')]
    require(read(root/'checks/order.json') == check_order, 'check order')
    guard_cases = string_outputs = 0
    for item in check_order:
        f, impl = item['Fixture'], item['Implementation']
        observation = load(root/f'checks/{f}-{impl}.json.gz', 'check', f, impl, -1)['Observation']
        if f == 'strings':
            expected = {(name, n, k) for name in api['EXPORTS'] for n in ((*range(13), 16) if name == 'self_append' else
                        (*range(130), 191, 192, 193, 255, 256, 257, 511, 512, 513, 1024, 4096)) for k in range(4)}
            require(observation['Implementation'] == impl, 'check implementation')
            for row in observation['Outputs']:
                key = row['Export'], row['Count'], row['Kind']
                require(key in expected and row['Actual'] == api['oracle'](*key), 'string check output')
                expected.remove(key)
                string_outputs += 1
            require(not expected, 'missing string check')
        else:
            require(observation['PageSize'] == 4096 and observation['NullZeroLengthCalls'] == 3, 'guard protocol')
            expected = {(op, n, offset, side) for op in memory['OPERATIONS'] for n in memory['LENGTHS'] for offset in range(32) for side in range(2)}
            for row in observation['Rows']:
                key = row['Operation'], row['Length'], row['Offset'], row['Side']
                require(key in expected, 'duplicate guard case')
                expected.remove(key)
                value, shift, digest = memory['expected'](*key)
                require((row['Value'], row['Shift'], row['SHA256']) == (value, shift, digest), 'guard buffer or sentinel')
                guard_cases += 1
            require(not expected, 'missing guard case')
    order = []
    for i in range(7):
        sequence = [IMPLS[(i+s) % 4] for s in range(4)]
        if i % 2:
            sequence.reverse()
        order += [dict(ProcessIndex=i, Implementation=impl) for impl in sequence]
    require(read(root/'process-sampling/order.json') == order, 'timing order')
    medians, checked, allocated, collected, gc_batches = {}, 0, 0, 0, []
    for item in order:
        i, impl = item['ProcessIndex'], item['Implementation']
        data = load(root/f'process-sampling/{i}-{impl}.json.gz', 'costs', 'strings', impl, i)
        require(data['TimingHostSHA256'] == sha(root/'timing-host/Host.dll') and data['WarmupsPerCase'] == 10 and data['SamplesPerCase'] == 15, 'timing protocol')
        frequency = data['StopwatchFrequency']
        require(type(frequency) is int and frequency > 0, 'clock')
        frequencies.add(frequency)
        pending = {(*c, s) for c in cases for s in range(15)}
        times = {}
        for row in data['Samples']:
            case = row['Export'], row['Count'], row['Kind']
            key = (*case, row['Index'])
            require(key in pending, 'timing case coverage')
            pending.remove(key)
            calls = 2048 if case[1] in (8, 257) else 8
            require(row['Calls'] == calls, 'call count')
            raw = base64.b64decode(row['OutputsLittleEndianBase64'], validate=True)
            require(len(raw) == calls*4 and all(x[0] == api['oracle'](*case) for x in struct.iter_unpack('<i', raw)), 'timed output')
            require(type(row['ElapsedTicks']) is int and row['ElapsedTicks'] > 0, 'elapsed ticks')
            require(type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes'] >= 0 and len(row['ManagedCollections']) == 3 and
                    all(type(x) is int and x >= 0 for x in row['ManagedCollections']), 'host allocation')
            allocated += row['ManagedAllocatedBytes']
            collected += sum(row['ManagedCollections'])
            if any(row['ManagedCollections']):
                gc_batches.append(dict(Implementation=impl, ProcessIndex=i, Export=case[0], Count=case[1], Kind=case[2],
                                       SampleIndex=row['Index'], Collections=row['ManagedCollections']))
            checked += calls
            times.setdefault(case, []).append(row['ElapsedTicks']/frequency/calls*1e9)
        require(not pending, 'missing samples')
        for case, values in times.items():
            medians[impl, i, *case] = statistics.median(values)
    require(len(identities) == 34 and len(states) == len(runtimes) == len(frequencies) == 1, 'process/state/runtime coverage')
    require(all(a[1] <= b[0] for a, b in zip(timeline, timeline[1:])), 'overlapping or reordered workers')
    family = (len(cases)+1)*len(COMPARISONS)

    def bounds(logs):
        values = sorted((math.exp(sum(n*x for n, x in zip(counts, logs))/7), w) for counts, w in api['weights']())

        def at(rank):
            cumulative = 0
            for value, weight in values:
                cumulative += weight
                if cumulative > rank:
                    return value
            raise ValueError('quantile')

        return dict(Ratio=math.exp(statistics.mean(logs)), Lower=at(math.floor(.05/family*7**7)),
                    Upper=at(math.ceil((1-.05/family)*7**7)-1))

    comparisons = {}
    for numerator, denominator in COMPARISONS:
        rows, case_logs = [], []
        for case in cases:
            logs = [math.log(medians[numerator, i, *case]/medians[denominator, i, *case]) for i in range(7)]
            case_logs.append(logs)
            rows.append(dict(Export=case[0], Count=case[1], Kind=case[2], **bounds(logs)))
        comparisons[numerator+'/'+denominator] = dict(Cases=rows, Aggregate=bounds([statistics.mean(logs[i] for logs in case_logs) for i in range(7)]))
    result = dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False, ProductionInitializationChanged=False,
        IndependentTimingProcesses=28, IndependentCheckProcesses=6, VerifiedTimedOutputs=checked, StringChecks=string_outputs,
        GuardCases=guard_cases, NullZeroLengthCalls=12, DetectedState=dict(zip(INITIAL, next(iter(states)))),
        Comparisons=comparisons, BonferroniFamilySize=family, ManagedAllocatedBytesInTiming=allocated,
        ManagedCollectionsInTiming=collected, BatchesWithManagedCollections=gc_batches, Images=images, KernelRelocationChecks=kernels,
        DistinctPIDs=len(set(pids)), ReusedPIDCount=len(pids)-len(set(pids)),
        ProcessIdentityProtocol='One worker result per process invocation; unique (PID, RecordedAt), exact launch order and nonoverlapping timestamp windows. Windows may reuse an exited PID.',
        HostRuntime=next(iter(runtimes)), StopwatchFrequency=next(iter(frequencies)),
        ProcessMediansNsPerCall={impl: [[medians[impl, i, *case] for i in range(7)] for case in cases] for impl in IMPLS})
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
    print(json.dumps({k: v for k, v in result.items() if k not in ('Comparisons', 'ProcessMediansNsPerCall')}, ensure_ascii=False, indent=2))
