"""Check every Fastenshtein scalar, actual carrier, GC counter and paired comparison."""
import argparse
from collections import Counter
from datetime import datetime
from functools import cache
import gzip
import hashlib
import json
import math
from pathlib import Path
import runpy
import statistics
import struct

PARENT = Path('benchmarks/results/2026-12-25-fastenshtein-costs-win-x64')
PARENT_SHA = 'F5C8AF4E1C75E8F83F59DD261C27114EA9ABB252156EE4936E914D183E4FDC33'
OLD = runpy.run_path(str(PARENT/'sources/eng/analyze-fastenshtein-costs.py'))
PROFILES = ['native', 'jit-fullopt', 'jit-pgo', 'aot']
OPTIONS = {'native':{}, 'aot':{},
    'jit-fullopt':{'DOTNET_TieredCompilation':'0', 'DOTNET_TieredPGO':'0', 'DOTNET_ReadyToRun':'0'},
    'jit-pgo':{'DOTNET_TieredCompilation':'1', 'DOTNET_TieredPGO':'1', 'DOTNET_ReadyToRun':'0',
        'DOTNET_TC_CallCountingDelayMs':'0', 'DOTNET_TC_QuickJit':'1', 'DOTNET_TC_QuickJitForLoops':'1'}}
SOURCES = {'eng/measure-fastenshtein-adoption.py', 'eng/analyze-fastenshtein-adoption.py',
    'benchmarks/fastenshtein/adoption/Program.cs', 'benchmarks/fastenshtein/adoption/jit/Host.csproj',
    'benchmarks/fastenshtein/adoption/jit/packages.lock.json', 'benchmarks/fastenshtein/adoption/aot/Host.csproj',
    'benchmarks/fastenshtein/adoption/aot/packages.lock.json', 'global.json', 'Directory.Build.props',
    'third_party/fastenshtein/StaticLevenshtein.cs', 'third_party/fastenshtein/LICENSE', 'third_party/fastenshtein/upstream.json'}
NATIVE_ROW = struct.Struct('<iiiiqqqqII')
MANAGED_ROW = struct.Struct('<iiiiqqqqIIqiiiq')
require = OLD['require']
digest = OLD['digest']
cases = OLD['cases']


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


@cache
def parent_gate(worktree):
    require(digest((PARENT/'archive.json').read_bytes()) == PARENT_SHA, 'changed parent manifest')
    manifest = read(PARENT/'archive.json')
    require(set(manifest) == {p.relative_to(PARENT).as_posix() for p in PARENT.rglob('*') if p.is_file()}-{'archive.json'},
        'incomplete parent archive')
    require(all(digest((PARENT/n).read_bytes()) == v for n, v in manifest.items()), 'changed parent evidence')
    return OLD['verify'](PARENT, worktree)


def sequence(index, sides):
    state = (0x5EED7811+index) & 0xffffffff
    def shuffled(n):
        nonlocal state
        values = list(range(n))
        for i in range(n-1, 0, -1):
            state = (1664525*state+1013904223) & 0xffffffff
            j = state % (i+1)
            values[i], values[j] = values[j], values[i]
        return values
    return [(c, sample, impl) for sample in range(12) for c in shuffled(20) for impl in shuffled(sides)]


def bounds(logs, family):
    require(len(logs) == 7 and all(math.isfinite(x) for x in logs), 'invalid process logs')
    weights = OLD['weights']()
    require(len(weights) == 1716 and sum(w for _, w in weights) == 823543, 'invalid bootstrap weights')
    values = sorted((math.exp(sum(n*x for n, x in zip(p, logs))/7), w) for p, w in weights)
    def at(rank):
        cumulative = 0
        for value, weight in values:
            cumulative += weight
            if cumulative > rank:
                return value
        raise ValueError('invalid weighted rank')
    return dict(Ratio=math.exp(statistics.mean(logs)),
        OneSided95Lower=at(math.floor(0.05/family*823543)),
        OneSided95Upper=at(math.ceil((1-0.05/family)*823543)-1))


def verify(root, worktree=False, overlay=None):
    overlay = overlay or {}
    def raw(name):
        return overlay[name] if name in overlay else (root/name).read_bytes()
    def load(name):
        return json.loads(raw(name).decode('utf-8-sig'))
    origin = load('provenance.json')
    scope = dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False,
        FreshFullCompilerRegression=False, GCComparisonMeasured=True, ProcessMemoryMeasured=False, BuildCostsMeasured=False,
        ParentArchive=PARENT.as_posix(), ParentManifestSHA256=PARENT_SHA)
    require(all(origin[k] == v for k, v in scope.items()), 'false scope/parent')
    inherited = parent_gate(worktree)
    require(load('inherited.json') == load('preflight/parent-verification.json') == inherited, 'wrong inherited evidence')
    prior = read(PARENT/'provenance.json')
    actual_sources = {p.relative_to(root/'sources').as_posix() for p in (root/'sources').rglob('*') if p.is_file()}
    require(actual_sources == set(origin['SourceSHA256']) == SOURCES, 'incomplete sources')
    for name, value in origin['SourceSHA256'].items():
        require(digest(raw('sources/'+name)) == value, 'changed source: '+name)
        if name in prior['SourceSHA256']:
            require(value == prior['SourceSHA256'][name], 'inherited source changed')
        if worktree:
            require(digest(Path(name).read_bytes()) == value, 'worktree source drift: '+name)
    images = {p.relative_to(root).as_posix() for folder in ('native', 'native-host', 'jit', 'aot')
              for p in (root/folder).rglob('*') if p.is_file()}
    require(set(origin['ImageSHA256']) == images, 'incomplete images')
    for name, value in origin['ImageSHA256'].items():
        require(digest(raw(name)) == value, 'changed image: '+name)
    for name in ('sharpest', 'rust'):
        require(raw(f'native/{name}.dll') == (PARENT/f'native/{name}.dll').read_bytes(), 'wrong frozen DLL')
    require(raw('native-host/paired-host.exe') == (PARENT/'host/paired-host.exe').read_bytes(), 'wrong frozen native host')
    native_ranges = OLD['executable_ranges'](raw('native-host/paired-host.exe'))
    OLD['executable_ranges'](raw('aot/Host.exe'))
    require(load('jit/Host.runtimeconfig.json')['runtimeOptions']['framework'] ==
        {'name':'Microsoft.NETCore.App', 'version':'10.0.10'}, 'wrong JIT runtime')
    for name in ('inputs.bin', 'inputs.json'):
        require(raw(name) == (PARENT/name).read_bytes(), 'corpus changed')
    require(raw('inputs.bin') == OLD['bundle']() and load('inputs.json') == cases(), 'wrong independent UTF-16 oracle')
    plan = load('plan.json')
    fixed = dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False, FreshFullCompilerRegression=False,
        ProcessMemoryMeasured=False, BuildCostsMeasured=False, ProcessesPerProfile=7, Profiles=PROFILES,
        Samples=12, NativeWarmups=10, DotNetWarmups=2000, RustOverallCases=list(range(15))+[18, 19],
        NetOverallCases=list(range(20)), RustComparisonFamily=84, NetComparisonFamily=147,
        RustOverallUpperLimit=1.10, NetOverallUpperLimit=0.90, NetEveryCaseUpperLimit=1,
        ManualGC=False, JitPgoTierIndividuallyConfirmed=False, RuntimeOverrides=OPTIONS)
    require(all(plan[k] == v for k, v in fixed.items()), 'wrong predeclared policy')
    expected_order = [dict(ProcessIndex=i, Profile=PROFILES[(step+i) % 4], LoadOrder=i % 2) for i in range(7) for step in range(4)]
    require(load('order.json') == expected_order, 'missing/reordered profile block')
    ready = load('preflight/ready.json')
    require(ready['PlanSHA256'] == digest(raw('plan.json')) and ready['InputsSHA256'] == digest(raw('inputs.bin')) and
        ready['OrderSHA256'] == digest(raw('order.json')) and ready['ImageSHA256'] == origin['ImageSHA256'], 'ready fingerprints differ')
    require(load('preflight/busy-tools.json') == [], 'compiler/test tool present before sampling')
    commands = load('commands.json')
    require(commands == origin['Commands'] and all(c['ExitCode'] == 0 for c in commands) and
        len({c['Log'] for c in commands}) == len(commands), 'wrong/failed command ledger')
    for command in commands:
        require((root/command['Log']).is_file(), 'missing command log')
        start, end = [datetime.fromisoformat(command[k]) for k in ('StartedAt', 'CompletedAt')]
        require(start.tzinfo is not None and end.tzinfo is not None and start < end, 'invalid invocation time')
    require(all(datetime.fromisoformat(a['CompletedAt']) <= datetime.fromisoformat(b['StartedAt'])
        for a, b in zip(commands, commands[1:])), 'overlapping command processes')
    workers = [c for c in commands if c['Log'].startswith('timing/')]
    require([c['Log'] for c in workers] == [f"timing/{r['ProcessIndex']}-{r['Profile']}.log" for r in expected_order], 'wrong worker sequence')
    require(datetime.fromisoformat(ready['At']) < datetime.fromisoformat(workers[0]['StartedAt']), 'policy recorded after sampling')
    base = Path(origin['RecordedDirectory'])
    times, medians, meta_rows, metrics = {}, {}, [], {}
    identities = set()
    checked = native_checked = managed_checked = 0
    for item, command in zip(expected_order, workers):
        index, profile = item['ProcessIndex'], item['Profile']
        native = profile == 'native'
        host = base/('native-host/paired-host.exe' if native else ('aot/Host.exe' if profile == 'aot' else 'jit/Host.exe'))
        args = [str(base/'native/sharpest.dll'), str(base/'native/rust.dll'), str(base/'inputs.bin'),
            str(index), str(index % 2), str(base/f'timing/{index}-{profile}.bin')]
        require(command['Arguments'] == [str(host), *([] if native else [profile]), *args] and
            command['RuntimeOverrides'] == OPTIONS[profile], 'wrong actual worker invocation/environment')
        data = gzip.decompress(raw(f'timing/{index}-{profile}.bin.gz'))
        require(data[:8] == (b'SPUTF016' if native else b'SPADOPT1'), 'wrong worker magic')
        length = struct.unpack_from('<I', data, 8)[0]
        meta = json.loads(data[12:12+length])
        require((meta['ProcessIndex'], meta['LoadOrder'], meta['PID'], meta['Warmups'], meta['Samples']) ==
            (index, index % 2, command['PID'], 10 if native else 2000, 12), 'wrong worker identity/policy')
        require(meta['PID'] not in identities and meta['TID'] > 0, 'reused PID/wrong TID')
        identities.add(meta['PID'])
        creation = meta['ProcessCreationFileTime']/10000000-11644473600
        require(datetime.fromisoformat(command['StartedAt']).timestamp()-0.2 <= creation <=
            datetime.fromisoformat(command['CompletedAt']).timestamp(), 'creation outside invocation')
        require(meta['Host'] == str(host) and meta['Frequency'] > 0 and meta['StartQpc'] > 0, 'wrong host/QPC')
        if native:
            require(meta['Carrier'] == 'Native' and meta['ClrModuleHandles'] == [0, 0, 0] and
                any(a <= meta['LoopEntry']-meta['HostBase'] < b for a, b in native_ranges), 'non-native primary carrier')
        else:
            require(meta['Profile'] == profile and meta['Carrier'] == ('NativeAOT' if profile == 'aot' else 'JIT') and
                meta['Runtime'] == '.NET 10.0.10' and meta['DynamicCode'] == (profile != 'aot') and meta['ServerGC'] is False,
                'wrong .NET carrier/runtime/GC')
            require(meta['RuntimeOverrides'] == OPTIONS[profile], 'actual JIT flags differ')
            require(meta['NativeBatchEntry'] > 0 and meta['ManagedBatchEntry'] > 0 and
                meta['NativeBatchEntry'] != meta['ManagedBatchEntry'], 'invalid batch entry addresses')
            require(meta['WarmupManagedAllocatedBytes'] > 0 and len(meta['WarmupCollections']) == 3 and
                all(n >= 0 for n in meta['WarmupCollections']) and meta['WarmupGCPause100ns'] >= 0, 'invalid managed warmup')
        require(len(meta['Modules']) == 2, 'missing module metadata')
        for module, name in zip(meta['Modules'], ('Sharpest', 'Rust')):
            rva = OLD['IMAGES'][name.lower()][1]
            require(module['Name'] == name and module['Path'] == str(base/f'native/{name.lower()}.dll') and
                module['Base'] > 0 and module['Export']-module['Base'] == rva, 'wrong actual native DLL/address')
        at, last = 12+length, meta['StartQpc']
        row_format, sides = (NATIVE_ROW, 2) if native else (MANAGED_ROW, 3)
        counters = [Counter() for _ in range(sides)]
        for case, sample, side in sequence(index, sides):
            row = row_format.unpack_from(data, at)
            c, s, impl, calls, start, end, tcpu, pcpu, firstcpu, lastcpu = row[:10]
            require((c, s, impl, calls) == (case, sample, side, cases()[case]['Calls']), 'wrong/duplicate/missing sample sequence')
            require(last <= start < end and tcpu >= 0 and pcpu >= 0 and firstcpu < 4096 and lastcpu < 4096, 'invalid QPC/CPU sample')
            counter = counters[side]
            counter['Samples'] += 1
            counter['ThreadZeroSamples'] += tcpu == 0
            counter['ProcessZeroSamples'] += pcpu == 0
            counter['ProcessorChangedSamples'] += firstcpu != lastcpu
            if not native:
                allocated, g0, g1, g2, pause = row[10:]
                m = len(cases()[case]['Second'])
                expected_bytes = 0 if side != 2 or m == 0 else ((24+4*m+7)//8*8)*calls
                require(allocated == expected_bytes and min(g0, g1, g2, pause) >= 0, 'wrong actual managed allocation/GC counters')
                counter['ManagedAllocatedBytes'] += allocated
                for g, value in enumerate((g0, g1, g2)):
                    counter[f'Gen{g}CollectionsInSampleWindows'] += value
                counter['SamplesWithGC'] += g0+g1+g2 > 0
                counter['GCPause100nsInSampleWindows'] += pause
            at += row_format.size
            require(data[at:at+4*calls] == struct.pack('<i', cases()[case]['Expected'])*calls, 'wrong complete scalar outputs')
            at += 4*calls
            times[profile, index, case, sample, side] = (end-start)/meta['Frequency']
            last = end
            checked += calls
            if native:
                native_checked += calls
            else:
                managed_checked += calls
        require(data[at:at+8] == (b'SPUTFEND' if native else b'SPADPEND') and len(data) == at+20, 'truncated/trailing/missing worker footer')
        rows, end = struct.unpack_from('<Iq', data, at+8)
        require(rows == 240*sides and end >= last, 'invalid worker footer count/QPC')
        if not native:
            require(counters[2]['ManagedAllocatedBytes'] == 572418048 and
                counters[2]['Gen0CollectionsInSampleWindows'] > 0 and
                sum(c['GCPause100nsInSampleWindows'] for c in counters) > 0, 'real managed allocation/collection coverage missing')
        for case in range(20):
            for side in range(sides):
                medians[profile, index, case, side] = statistics.median(times[profile, index, case, sample, side] for sample in range(12))
        meta_rows.append(dict(Profile=profile, Metadata=meta))
        metrics[profile, index] = [dict(Implementation=('Sharpest', 'Rust', 'CSharp')[side], **counter) for side, counter in enumerate(counters)]

    def same_logs(profile, case, denominator):
        return [statistics.median(math.log(times[profile, i, case, s, 0]/times[profile, i, case, s, denominator])
                for s in range(12)) for i in range(7)]
    def table(log_rows, overall_cases, family):
        rows = [dict(Case=c, Name=cases()[c]['Name'], ProcessLogRatios=logs, **bounds(logs, family)) for c, logs in enumerate(log_rows)]
        overall_logs = [statistics.mean(log_rows[c][i] for c in overall_cases) for i in range(7)]
        return dict(Cases=rows, OverallCases=overall_cases, Overall=dict(ProcessLogRatios=overall_logs, **bounds(overall_logs, family)))
    rust = {p:table([same_logs(p, c, 1) for c in range(20)], plan['RustOverallCases'], 84) for p in PROFILES}
    net = {}
    for profile in PROFILES[1:]:
        logs = [[math.log(medians['native', i, c, 0]/medians[profile, i, c, 2]) for i in range(7)] for c in range(20)]
        net['native-vs-'+profile] = table(logs, list(range(20)), 147)
        net[profile+'-adoption'] = table([same_logs(profile, c, 2) for c in range(20)], list(range(20)), 147)
    faster_logs = [[math.log(medians['native', i, c, 0]/min(medians[p, i, c, 2] for p in PROFILES[1:]))
                   for i in range(7)] for c in range(20)]
    net['native-vs-faster-net'] = table(faster_logs, list(range(20)), 147)
    faster = net['native-vs-faster-net']
    result = dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False, FreshFullCompilerRegression=False,
        InheritedTests=6859, InheritedNativeExamples=29, InheritedGateInputs=600,
        IndependentWorkers=28, ChronologicalBlocks=7, SamplesPerNativeWorker=480, SamplesPerDotNetWorker=720,
        CheckedScalarOutputs=checked, NativeCarrierOutputs=native_checked, DotNetCarrierOutputs=managed_checked,
        RustComparisonFamily=84, NetComparisonFamily=147, ExactOrderedBootstrapResamples=823543,
        Rust=rust, NetSupplemental=net,
        RustNativeExploratoryThresholdPassed=rust['native']['Overall']['OneSided95Upper'] <= 1.10,
        DotNetSupplementalThresholdPassed=faster['Overall']['OneSided95Upper'] <= 0.90 and
            all(r['OneSided95Upper'] < 1 for r in faster['Cases']),
        NetFasterUnpassedCases=[r['Name'] for r in faster['Cases'] if r['OneSided95Upper'] >= 1],
        NetFasterBaselineSelection=[dict(ProcessIndex=i, Winners=[min(PROFILES[1:], key=lambda p:medians[p, i, c, 2]) for c in range(20)]) for i in range(7)],
        ProcessMediansSeconds=[dict(Profile=p, ProcessIndex=i, Cases=[[medians[p, i, c, side] for side in range(2 if p == 'native' else 3)] for c in range(20)])
            for i in range(7) for p in PROFILES],
        ProcessCounters=[dict(Profile=p, ProcessIndex=i, Implementations=metrics[p, i]) for i in range(7) for p in PROFILES],
        ProcessMetadata=meta_rows, SourceFingerprints=len(SOURCES), ImageFingerprints=len(images),
        GCComparisonMeasured=True, ProcessMemoryMeasured=False, BuildCostsMeasured=False, JitPgoTierIndividuallyConfirmed=False)
    if 'verification/result.json' in overlay or (root/'verification/result.json').is_file():
        saved = load('verification/result.json')
        saved.pop('RejectedDamagedCases', None)
        require(saved == result, 'saved analysis report differs from independently recomputed evidence')
    return result


def damage_checks(root, baseline):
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
    for key, value in [('PrimaryBaseline', 'NET'), ('FullAcceptance', True), ('CompilerChanged', True),
            ('FreshFullCompilerRegression', True), ('GCComparisonMeasured', False), ('ProcessMemoryMeasured', True), ('BuildCostsMeasured', True)]:
        change('false '+key, 'provenance.json', lambda d, k=key, v=value:d.update({k:v}))
    change('omit empty cases', 'plan.json', lambda d:d.update(NetOverallCases=list(range(15))))
    change('weaker comparison family', 'plan.json', lambda d:d.update(NetComparisonFamily=21))
    change('missing AOT worker', 'order.json', lambda d:d.pop())
    change('corpus changed', 'inputs.json', lambda d:d[0].update(Expected=9))
    for name in ('sources/benchmarks/fastenshtein/adoption/Program.cs', 'native/sharpest.dll', 'native/rust.dll', 'aot/Host.exe', 'jit/Host.dll'):
        reject('changed '+name, {name:b'changed'})
    name = 'timing/0-jit-fullopt.bin.gz'
    data = gzip.decompress((root/name).read_bytes())
    n = struct.unpack_from('<I', data, 8)[0]
    at = 12+n
    def packed(label, action):
        altered = bytearray(data)
        action(altered)
        reject(label, {name:gzip.compress(altered, mtime=0)})
    packed('truncated worker', lambda d:d.pop())
    packed('trailing worker bytes', lambda d:d.extend(b'x'))
    packed('wrong sample order', lambda d:struct.pack_into('<i', d, at+4, 99))
    packed('zero QPC duration', lambda d:struct.pack_into('<q', d, at+24, struct.unpack_from('<q', d, at+16)[0]))
    packed('negative CPU', lambda d:struct.pack_into('<q', d, at+32, -1))
    packed('negative GC', lambda d:struct.pack_into('<i', d, at+64, -1))
    packed('negative GC pause', lambda d:struct.pack_into('<q', d, at+76, -1))
    packed('wrong scalar', lambda d:struct.pack_into('<i', d, at+MANAGED_ROW.size, -1))
    def equal_sum(d):
        value = struct.unpack_from('<i', d, at+MANAGED_ROW.size)[0]
        struct.pack_into('<ii', d, at+MANAGED_ROW.size, value+1, value-1)
    packed('equal-sum wrong scalars', equal_sum)
    cursor = at
    while MANAGED_ROW.unpack_from(data, cursor)[2] != 2:
        cursor += MANAGED_ROW.size+4*MANAGED_ROW.unpack_from(data, cursor)[3]
    packed('wrong actual managed allocation', lambda d:struct.pack_into('<q', d, cursor+56, 1))
    def meta_change(label, action):
        meta = json.loads(data[12:at])
        action(meta)
        encoded = json.dumps(meta).encode()
        reject(label, {name:gzip.compress(data[:8]+struct.pack('<I', len(encoded))+encoded+data[at:], mtime=0)})
    meta_change('wrong actual PID', lambda d:d.update(PID=0))
    meta_change('wrong actual runtime', lambda d:d.update(Runtime='.NET 11.0.0'))
    meta_change('wrong JIT flags', lambda d:d.update(RuntimeOverrides={}))
    meta_change('wrong native export address', lambda d:d['Modules'][0].update(Export=0))
    meta_change('wrong loaded DLL path', lambda d:d['Modules'][1].update(Path='other.dll'))
    meta_change('wrong warmup policy', lambda d:d.update(Warmups=1))
    meta_change('false native AOT carrier', lambda d:d.update(DynamicCode=False))
    altered_report = dict(baseline, DotNetSupplementalThresholdPassed=not baseline['DotNetSupplementalThresholdPassed'])
    reject('false saved acceptance', {'verification/result.json':json.dumps(altered_report).encode()})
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
        require(set(manifest) == {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'}, 'incomplete sealed archive')
        require(all(digest((root/n).read_bytes()) == v for n, v in manifest.items()), 'sealed evidence changed')
    result = verify(root, args.worktree)
    if args.damage_checks:
        result['RejectedDamagedCases'] = damage_checks(root, result)
    if args.save:
        target = root/'verification/result.json'
        target.parent.mkdir(exist_ok=True)
        with target.open('x', encoding='utf-8') as file:
            json.dump(result, file, indent=2)
    print(json.dumps(result, indent=2))
