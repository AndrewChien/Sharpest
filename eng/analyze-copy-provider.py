"""Analyze and replay the copy-provider attribution experiment."""
import argparse
import base64
import itertools
import gzip
import hashlib
import json
import math
from datetime import datetime
from functools import lru_cache
from pathlib import Path
import runpy
import statistics
import struct

IMPLS = ('Sharpest', 'Rust', 'RustStatic')
LENGTHS = (0, 1, 2, 3, 4, 7, 8, 9, 15, 16, 17, 31, 32, 33, 63, 64, 65, 255, 256, 257)
COUNTS = (257, 4096)
CASES = [(count, length) for length in LENGTHS for count in COUNTS]
CHECK_LENGTHS = (*range(66), 95, 96, 97, 127, 128, 129, 255, 256, 257)
CHECK_COUNTS = (0, 1, 2, 3, 7, 16, 257, 4096)
SCOPE = 'Frozen O2 append loops; diagnostic Rust memcpy IAT substitution only. No production change or process-memory claim.'

def require(condition, message):
    if not condition:
        raise ValueError(message)

def read(path):
    raw = path.read_bytes()
    return json.loads(gzip.decompress(raw) if path.suffix == '.gz' else raw.decode('utf-8-sig'))

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()

@lru_cache(None)
def oracle(count, length):
    value = 17
    for _ in range(count):
        for byte in range(length):
            value = ((value * 16777619) ^ (byte % 90 + 32)) & 0xffffffff
    return (value ^ (count * length)) & 0x7fffffff

@lru_cache(None)
def exact_weights():
    result = []
    for bars in itertools.combinations(range(13), 6):
        counts = tuple(b - a - 1 for a, b in zip((-1, *bars), (*bars, 13)))
        result.append((counts, math.factorial(7) // math.prod(math.factorial(n) for n in counts)))
    require(len(result) == 1716 and sum(weight for _, weight in result) == 7 ** 7, 'bootstrap weights')
    return result

def bounds(logs, family):
    require(len(logs) == 7 and all(math.isfinite(value) for value in logs), 'paired process ratios')
    values = sorted((math.exp(sum(n * x for n, x in zip(counts, logs)) / 7), weight)
                    for counts, weight in exact_weights())
    def quantile(rank):
        cumulative = 0
        for value, weight in values:
            cumulative += weight
            if cumulative > rank:
                return value
        raise ValueError('bootstrap quantile')
    return {'Estimate': math.exp(statistics.mean(logs)),
            'Lower': quantile(math.floor(.05 / family * 7 ** 7)),
            'Upper': quantile(math.ceil((1 - .05 / family) * 7 ** 7) - 1)}

def heap_oracle(count, length):
    allocations = int(length > 0)
    requested = length
    histogram = {f'{length}/8': 1} if length else {}
    capacity = resizes = resized = 0
    if length and count:
        capacity = max(8, length); allocations += 1; requested += capacity
        key = f'{capacity}/0'; histogram[key] = histogram.get(key, 0) + 1
        while capacity < count * length:
            capacity *= 2; resizes += 1; resized += capacity
    return dict(Allocations=allocations, Frees=allocations, Reallocations=resizes,
                TotalRequestedBytes=requested, TotalResizeRequestedBytes=resized,
                PeakLiveRequestedBytes=length + capacity, PeakLiveBlocks=allocations,
                RemainingBlocks=0, RemainingRequestedBytes=0, AllocationHistogram=histogram)

@lru_cache(None)
def guard_oracle():
    source = bytes((i * 73 + 19) & 255 for i in range(4096))
    blank = bytes((i * 29 + 23) & 255 for i in range(4096))
    result = {}
    for length in (*range(34), 63, 64, 65, 127, 128, 129, 255, 256, 257):
        for side in (0, 1):
            for a, b in itertools.product(range(16), repeat=2):
                start = a if side == 0 else 4096 - length - a
                end = b if side == 0 else 4096 - length - b
                expected = bytearray(blank); expected[end:end + length] = source[start:start + length]
                result[length, side, a, b, 'separate'] = hashlib.sha256(expected).hexdigest().upper()
            for offset, mode in itertools.product(range(16), ('following', 'preceding')):
                start = offset if side == 0 else 4096 - 2 * length - offset
                a, b = (start, start + length) if mode == 'following' else (start + length, start)
                expected = bytearray(source); expected[b:b + length] = source[a:a + length]
                result[length, side, offset, offset, mode] = hashlib.sha256(expected).hexdigest().upper()
    require(len(result) == 24768, 'guard oracle coverage')
    return result

def loaded_text_hash(image, base):
    _, size, rva, raw_size, offset = next(s for s in image.sections if s[0] == '.text')
    text = bytearray(image.data[offset:offset + min(size, raw_size)])
    text.extend(bytes(size - len(text)))
    delta = base - struct.unpack_from('<Q', image.data, image.optional + 24)[0]
    reloc, length = image.directory(5)
    at = image.offset(reloc) if length else 0
    end = at + length
    while at < end:
        page, block = struct.unpack_from('<II', image.data, at)
        require(block >= 8 and block % 2 == 0 and at + block <= end, 'relocation block')
        for position in range(at + 8, at + block, 2):
            entry = image.u16(position); kind, target = entry >> 12, page + (entry & 4095)
            if kind and rva <= target < rva + size:
                require(kind == 10 and target + 8 <= rva + size, 'text relocation type')
                value = struct.unpack_from('<Q', text, target - rva)[0]
                struct.pack_into('<Q', text, target - rva, (value + delta) & (2 ** 64 - 1))
        at += block
    return hashlib.sha256(text).hexdigest().upper()

def provider(data):
    return data['Provider']

def analyze(root, worktree=None, prepared=False):
    root = Path(root).resolve()
    if (root / 'archive.json').exists():
        fingerprints = read(root / 'archive.json')['SHA256']
        actual = {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()} - {'archive.json'}
        require(actual == set(fingerprints), 'archive coverage')
        for name, expected in fingerprints.items():
            relative = Path(name)
            require(not relative.is_absolute() and '..' not in relative.parts and sha(root / relative) == expected, 'archive: ' + name)
    origin = read(root / 'origin.json')
    require((origin['PrimaryBaseline'], origin['FullAcceptance'], origin['CompilerChanged'], origin['Scope']) ==
            ('Rust', False, False, SCOPE), 'scope')
    sources = origin['SourcesSHA256']
    required = {'eng/measure-copy-provider.ps1', 'eng/analyze-copy-provider.py',
                'eng/test-copy-provider-evidence.py', 'benchmarks/copy-provider/Program.cs',
                'benchmarks/copy-provider/ProviderSession.cs', 'benchmarks/copy-provider/ProviderGuard.cs',
                'benchmarks/copy-provider/CopyProviderBench.csproj', 'benchmarks/append-lengths/Kernels.sp',
                'benchmarks/append-lengths/kernels.rs', 'benchmarks/copy-provider/packages.lock.json',
                'benchmarks/retained-objects/host/HeapObservation.cs', 'eng/verify-stack-probes.py',
                'Directory.Build.props', 'global.json'}
    require(required <= sources.keys(), 'source coverage')
    for name, expected in sources.items():
        relative = Path(name)
        require(not relative.is_absolute() and '..' not in relative.parts and sha(root / 'sources' / relative) == expected, 'source: ' + name)
        if worktree:
            require(sha(worktree / relative) == expected, 'worktree: ' + name)
    require(set(origin['HostFilesSHA256']) == {p.name for p in (root / 'host').iterdir() if p.is_file()} ==
            {'CopyProviderBench.dll', 'CopyProviderBench.exe', 'CopyProviderBench.deps.json', 'CopyProviderBench.runtimeconfig.json'}, 'host coverage')
    for name, expected in origin['HostFilesSHA256'].items():
        require(sha(root / 'host' / name) == expected, 'host: ' + name)
    baseline = read(root / 'baselines/scoped.json')['SHA256']
    compiler_sources = {name: value for name, value in origin['CompilerSourcesSHA256'].items() if name.startswith('src/')}
    require(set(compiler_sources) == {name.removeprefix('sources/') for name in baseline if name.startswith('sources/src/')} and compiler_sources, 'compiler source coverage')
    for name, value in compiler_sources.items():
        require(value == baseline['sources/' + name], 'compiler source changed')
        if worktree: require(sha(worktree / name) == value, 'worktree compiler: ' + name)
    for name, old in (('Sharpest', 'Candidate'), ('Rust', 'Rust')):
        for extension in ('dll', 'll'):
            require(sha(root / f'native/{name}.{extension}') == baseline[f'dynamic/native/{old}/O2/length.{extension}'], 'frozen native: ' + name)
    PE = runpy.run_path(str(root / 'sources/eng/verify-stack-probes.py'))['PE']
    images = {name: PE(root / f'native/{name}.dll') for name in ('Sharpest', 'Rust')}
    controls = read(root / 'controls.json')
    require(controls == {'SharpestCopyCallRVA': 5461, 'SharpestCopyRVA': 7008}, 'controls')
    image = images['Sharpest']; call = image.offset(controls['SharpestCopyCallRVA'])
    require(image.data[call] == 0xE8 and 5461 + 5 + struct.unpack_from('<i', image.data, call + 1)[0] == 7008, 'static copy call')
    rust = images['Rust']; directory, _ = rust.directory(1); at = rust.offset(directory); slot = None
    while any(rust.data[at:at + 20]):
        if rust.string(rust.u32(at + 12)).lower() == 'vcruntime140.dll':
            lookup, table = rust.u32(at), rust.u32(at + 16)
            for i in itertools.count():
                value = struct.unpack_from('<Q', rust.data, rust.offset(lookup) + 8 * i)[0]
                if not value: break
                if value < 2 ** 63 and rust.string(value + 2) == 'memcpy': slot = table + 8 * i
        at += 20
    require(slot is not None, 'Rust memcpy import')
    original_provider = origin['OriginalProvider']
    require(original_provider['ResolvedPath'].replace('\\', '/').lower().endswith('/windows/system32/vcruntime140.dll') and
            original_provider['Bytes'] > 0 and len(original_provider['SHA256']) == 64 and original_provider['FileVersion'], 'original provider identity')
    identities, timeline, clocks, runtimes = set(), [], set(), set()

    def load(relative, mode, implementation, index):
        data = read(root / relative)
        require((data['PrimaryBaseline'], data['FullAcceptance'], data['Mode'], data['Implementation'], data['ProcessIndex']) ==
                ('Rust', False, mode, implementation, index), 'worker identity')
        require(data['HostSHA256'] == sha(root / 'host' / 'CopyProviderBench.dll'), 'host fingerprint')
        require(data['CompilerChanged'] is False and data['SharpestSHA256'] == sha(root / 'native/Sharpest.dll') and
                data['RustSHA256'] == sha(root / 'native/Rust.dll'), 'worker binary fingerprint')
        require(data.get('HostArchitecture') == 'X64', 'host architecture')
        require(data['TieredCompilation'] == data['TieredPGO'] == '0' and data['ServerGC'] is False, 'host configuration')
        key = (data['PID'], data['ProcessStartUtc'])
        require(type(data['PID']) is int and data['PID'] > 0 and key not in identities, 'process identity')
        identities.add(key)
        start, recorded, completed = (datetime.fromisoformat(data[name]) for name in ('ProcessStartUtc', 'RecordedAt', 'CompletedAt'))
        require(start.tzinfo and recorded.tzinfo and completed.tzinfo and start <= recorded < completed, 'worker timestamps')
        timeline.append((recorded, completed))
        require(type(data['StopwatchFrequency']) is int and data['StopwatchFrequency'] > 0, 'worker clock')
        require(data['HostRuntime'].startswith('.NET '), 'worker runtime')
        clocks.add(data['StopwatchFrequency']); runtimes.add(data['HostRuntime'])
        return data

    def check_provider(data, implementation):
        state = provider(data)
        require(state['Restored'] == state['Before'] and state['Final'] == state['Active'], 'provider restoration or stability')
        require(state['RestoredIATAddress'] == state['OriginalIATAddress'] == state['Before']['Address'] and state['RestorationVerified'] is True, 'IAT restoration')
        require(state['SlotRVA'] == slot and state['SlotAddress'] == state['RustModuleAddress'] + slot, 'IAT slot')
        for name in ('Sharpest', 'Rust'):
            expected = loaded_text_hash(images[name], state[name + 'ModuleAddress'])
            require(state['TextUnchanged'] is True and state[name + 'TextSHA256'] == state[name + 'TextAfterSHA256'] == expected, 'text changed: ' + name)
        for key in ('ResolvedPath', 'SHA256', 'Bytes', 'EntryRVA', 'FileEntrySHA256', 'FileEntryBytesBase64', 'FileVersion', 'ProductVersion'):
            require(state['Before'][key] == original_provider[key], 'original provider: ' + key)
        for key in ('Before', 'Active', 'Final', 'Restored'):
            value = state[key]
            require(value['Address'] == value['ModuleAddress'] + value['EntryRVA'], 'provider address')
            loaded = base64.b64decode(value['EntryBytesBase64'], validate=True)
            disk = base64.b64decode(value['FileEntryBytesBase64'], validate=True)
            require(len(loaded) == len(disk) == 64 and hashlib.sha256(loaded).hexdigest().upper() == value['LoadedEntrySHA256'] and
                    hashlib.sha256(disk).hexdigest().upper() == value['FileEntrySHA256'] and value['EntryMatchesFile'] == (loaded == disk), 'provider entry fingerprint')
        if implementation == 'Rust': require(state['Active'] == state['Before'], 'Rust provider changed')
        else:
            active = state['Active']; image = images['Sharpest']; offset = image.offset(7008)
            require(active['ResolvedPath'].replace('\\', '/').lower().endswith('/native/sharpest.dll') and
                    active['SHA256'] == sha(root / 'native/Sharpest.dll') and active['Bytes'] == len(image.data) and
                    active['EntryRVA'] == 7008 and active['ModuleAddress'] == state['SharpestModuleAddress'] and
                    base64.b64decode(active['FileEntryBytesBase64']) == image.data[offset:offset + 64] and active['EntryMatchesFile'], 'Sharpest provider identity')
        expected_iat = state['Active']['Address'] if implementation == 'RustStatic' else state['Before']['Address']
        require(state['ActiveIATAddress'] == expected_iat, 'active IAT address')

    checks = heaps = guards = 0
    check_keys = {(count, length) for count in CHECK_COUNTS for length in CHECK_LENGTHS}
    heap_keys = {(count, length) for count in (0, 1, 257, 4096) for length in LENGTHS}
    for implementation in IMPLS:
        data = load(f'check-{implementation}.json.gz', 'check', implementation, -1)
        seen = set()
        for row in data['Rows']:
            key = (row['Count'], row['Length'])
            require(key not in seen and key in check_keys and row['Actual'] == oracle(*key), 'check output')
            seen.add(key); checks += 1
        require(len(seen) == 600, 'check completeness')
        check_provider(data, implementation)
        guard = load(f'guard-{implementation}.json.gz', 'guard', implementation, -1)
        check_provider(guard, implementation)
        rows = guard['Guard']['Rows']
        require(guard['Guard']['PageBytes'] == 4096 and guard['Guard']['NullZeroLengthCalls'] == 1, 'guard page protocol')
        expected = guard_oracle(); seen = set()
        for row in rows:
            key = row['Length'], row['Side'], row['SourceOffset'], row['DestinationOffset'], row['Mode']
            require(key not in seen and key in expected and row['SHA256'] == expected[key], 'guard output')
            seen.add(key)
        require(len(seen) == len(expected), 'guard coverage')
        guards += len(rows)
        heap = load(f'heap-{implementation}.json.gz', 'heap', implementation, -1)
        check_provider(heap, implementation)
        seen = set()
        for row in heap['Rows']:
            key = (row['Count'], row['Length'])
            require(key not in seen and key in heap_keys and row['Observation']['Output'] == oracle(*key), 'heap output')
            observation = row['Observation']
            require((observation['PrimaryBaseline'], observation['Export'], observation['Count'], observation['Seed']) == ('Rust', 'append_length', *key), 'heap identity')
            for name, expected in heap_oracle(*key).items():
                require(row['Observation'][name] == expected, 'heap request: ' + name)
            require(row['Observation']['PeakLiveHeapBytes'] >= row['Observation']['PeakLiveRequestedBytes'], 'heap extent')
            seen.add(key); heaps += 1
        require(len(seen) == 80, 'heap completeness')

    result = dict(PrimaryBaseline='Rust', FullAcceptance=False, CompilerChanged=False, Scope=SCOPE,
                  VerifiedChecks=checks, VerifiedGuards=guards, VerifiedHeapObservations=heaps,
                  OriginalProvider={key: original_provider[key] for key in ('ResolvedPath', 'SHA256', 'Bytes', 'FileVersion', 'ProductVersion', 'EntryRVA')})
    if prepared:
        require(len(identities) == 9 and len(clocks) == len(runtimes) == 1, 'prepared workers')
        require(all(a[1] <= b[0] for a, b in zip(timeline, timeline[1:])), 'prepared order')
        return result

    order = []
    for index in range(7):
        sequence = [IMPLS[(index + offset) % 3] for offset in range(3)]
        if index % 2: sequence.reverse()
        order.extend({'ProcessIndex': index, 'Implementation': name} for name in sequence)
    require(read(root / 'sampling/order.json') == order, 'timing order')
    medians, timed, gc, allocated = {}, 0, [], 0
    for item in order:
        implementation, index = item['Implementation'], item['ProcessIndex']
        data = load(f'sampling/{index}-{implementation}.json.gz', 'costs', implementation, index)
        check_provider(data, implementation)
        require(data['WarmupsPerCase'] == 10 and data['SamplesPerCase'] == 15, 'timing protocol')
        require([row['Index'] for row in data['Rows']] == [index for index in range(15) for _ in CASES], 'sample order')
        pending = {(*case, sample) for case in CASES for sample in range(15)}
        values = {}
        for row in data['Rows']:
            case = row['Count'], row['Length']; key = (*case, row['Index'])
            require(key in pending, 'timing duplicate'); pending.remove(key)
            calls = 128 if case[0] == 257 else 8
            raw = base64.b64decode(row['OutputsLittleEndianBase64'], validate=True)
            require(row['Calls'] == calls and len(raw) == calls * 4 and all(value[0] == oracle(*case) for value in struct.iter_unpack('<i', raw)), 'timed output')
            require(type(row['ElapsedTicks']) is int and row['ElapsedTicks'] > 0 and type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes'] >= 0 and
                    len(row['ManagedCollections']) == 3 and all(type(value) is int and value >= 0 for value in row['ManagedCollections']), 'timing counters')
            if any(row['ManagedCollections']):
                gc.append({'Implementation': implementation, 'ProcessIndex': index, 'Case': case, 'SampleIndex': row['Index'], 'Collections': row['ManagedCollections']})
            values.setdefault(case, []).append(row['ElapsedTicks'] / data['StopwatchFrequency'] / calls * 1e9)
            timed += calls
            allocated += row['ManagedAllocatedBytes']
        require(not pending, 'timing completeness')
        for case, samples in values.items(): medians[implementation, index, *case] = statistics.median(samples)

    family = 3 * (len(CASES) + 1)
    comparisons = {}
    for left, right in (('Sharpest', 'Rust'), ('RustStatic', 'Rust'), ('Sharpest', 'RustStatic')):
        rows, logs_by_case = [], []
        for case in CASES:
            logs = [math.log(medians[left, index, *case] / medians[right, index, *case]) for index in range(7)]
            logs_by_case.append(logs); rows.append({'Count': case[0], 'Length': case[1], **bounds(logs, family)})
        aggregate_logs = [statistics.mean(logs[index] for logs in logs_by_case) for index in range(7)]
        comparisons[left + '/' + right] = {'Cases': rows, 'Aggregate': bounds(aggregate_logs, family)}
    result.update({
              'VerifiedTimedOutputs': timed, 'BonferroniFamilySize': family, 'Comparisons': comparisons,
              'BatchesWithManagedCollections': gc,
              'ManagedAllocatedBytesInTiming': allocated,
              'ProcessMediansNsPerCall': {implementation: {f'{case[0]}/{case[1]}': [medians[implementation, i, *case] for i in range(7)] for case in CASES} for implementation in IMPLS}})
    require(len(identities) == 30, 'worker coverage')
    require(len(clocks) == len(runtimes) == 1, 'clock/runtime coverage')
    require(all(a[1] <= b[0] for a, b in zip(timeline, timeline[1:])), 'overlapping or reordered workers')
    if (root / 'analysis.json').exists(): require(read(root / 'analysis.json') == json.loads(json.dumps(result)), 'stored analysis differs from raw evidence')
    return result

if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path); parser.add_argument('--worktree', type=Path)
    parser.add_argument('--prepared', action='store_true'); parser.add_argument('--save', action='store_true')
    args = parser.parse_args(); require(not (args.prepared and args.save), 'cannot seal prepared evidence')
    result = analyze(args.directory, args.worktree.resolve() if args.worktree else None, args.prepared)
    if args.save:
        root = args.directory.resolve(); require(not (root / 'archive.json').exists(), 'archive exists')
        (root / 'analysis.json').write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
        files = {p.relative_to(root).as_posix(): sha(p) for p in sorted(root.rglob('*')) if p.is_file()}
        (root / 'archive.json').write_text(json.dumps({'SHA256': files}, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(result, ensure_ascii=False, indent=2))
