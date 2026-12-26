"""Build and replay literal concatenation against caller-supplied CLIs and Rust.

Windows x64 only. No historical results or timing claims are required.
"""
from collections import Counter
from pathlib import Path
import argparse
import ctypes
import datetime
import hashlib
import json
import shutil
import struct
import subprocess
import sys

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
PROFILES = [('dev', 0), ('release', 2)]
SIDES = ['before', 'after', 'rust']


def require(ok, message):
    if not ok:
        raise ValueError(message)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def save(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open('x', encoding='utf-8') as output:
        json.dump(value, output, ensure_ascii=False, indent=2)
        output.write('\n')


def text(kind):
    return ['AB', 'A\0中😀', 'e\u0301', 'A\\B中"C', '', 'A中😀\0', 'A中😀\0',
            '0123456789abcdef' * 4][kind].encode('utf-8') if 0 <= kind < 8 else b''


def fold(data, seed):
    value = seed
    for byte in data:
        value = ((value * 16777619) ^ byte) & 0xffffffff
    return ctypes.c_int32(value).value


def cases():
    rows = []
    for kind in range(-1, 9):
        data = text(kind)
        for index in [-1, *range(len(data)), len(data), len(data) + 1]:
            expected = len(data) if index < 0 else data[index] if index < len(data) else -1
            rows.append(dict(Export='read_byte', First=kind, Second=index, Expected=expected))
        for seed in [-2147483648, -1, 0, 7, 2147483647]:
            rows.append(dict(Export='literal', First=kind, Second=seed, Expected=fold(data, seed)))
    for length in [0, 1, 2, 17, 257, 4096]:
        for seed in [-2147483648, -1, 0, 7, 2147483647]:
            data = bytes(32 + ((i + seed) & 63) for i in range(length))
            rows.append(dict(Export='dynamic', First=length, Second=seed, Expected=fold(data, seed)))
    return rows


def heap_model(side, case):
    # RFC 0033: intermediates survive until the complete return expression ends.
    # The final buffer is moved to the caller and freed there, without another allocation.
    if case['Export'] == 'dynamic':
        length = case['First']
        # RFC 0031 consumes the byte[] buffer; Rust String::from_utf8 consumes Vec.
        sizes = [length] if length else []
    elif side != 'before':
        sizes = []
    else:
        sizes = {0: [2], 1: [9], 2: [3], 3: [8], 4: [], 5: [4, 8, 9],
                 6: [5, 8, 9], 7: [32, 48, 64]}.get(case['First'], [])
    return dict(Allocations=len(sizes), Frees=len(sizes), Reallocations=0,
                TotalRequestedBytes=sum(sizes), TotalResizeRequestedBytes=0,
                PeakLiveRequestedBytes=sum(sizes), PeakLiveBlocks=len(sizes),
                RemainingBlocks=0, RemainingRequestedBytes=0)


def command(directory, args, name):
    path = directory / name
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open('xb') as log:
        process = subprocess.Popen(list(map(str, args)), cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
        code = process.wait()
    entry = dict(command=list(map(str, args)), pid=process.pid, exit_code=code, log=name,
                 completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat())
    with (directory / 'commands.jsonl').open('a', encoding='utf-8') as output:
        output.write(json.dumps(entry) + '\n')
    require(code == 0, 'Failed command retained: ' + name)
    print(name, 'completed', flush=True)


def image(path):
    data = path.read_bytes()
    header = struct.unpack_from('<I', data, 0x3c)[0]
    table = header + 24 + struct.unpack_from('<H', data, header + 20)[0]
    for i in range(struct.unpack_from('<H', data, header + 6)[0]):
        at = table + 40 * i
        if data[at:at + 8].rstrip(b'\0') == b'.text':
            size, _, raw, offset = struct.unpack_from('<IIII', data, at + 8)
            return dict(file_bytes=len(data), text_virtual_bytes=size, text_raw_bytes=raw,
                        text_sha256=hashlib.sha256(data[offset:offset + raw]).hexdigest(), sha256=sha(path))
    raise ValueError('Missing PE .text section')


def prepare(before, after, directory, dumpbin):
    directory.mkdir(parents=True, exist_ok=False)
    save(directory / 'cases.json', cases())
    # Persist independent resource predictions before any native observation.
    save(directory / 'heap-model.json', {side: [heap_model(side, c) for c in cases()] for side in SIDES})
    sources = [*HERE.glob('*.sp'), *HERE.glob('*.rs'), HERE / 'recheck.py',
               *HERE.glob('heap-host/*.cs'), *HERE.glob('heap-host/*.csproj'),
               *HERE.glob('heap-host/packages.lock.json'),
               ROOT / 'benchmarks/retained-objects/host/HeapObservation.cs',
               ROOT / 'Directory.Build.props', ROOT / 'global.json']
    for path in sources:
        target = directory / 'source' / path.relative_to(ROOT)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(path, target)
    save(directory / 'identity.json', dict(primary_baseline='Rust',
         compiler={side: {p.name: sha(p) for p in cli.parent.iterdir() if p.is_file()}
                   for side, cli in [('before', before), ('after', after)]},
         dumpbin=dict(path=str(dumpbin), sha256=sha(dumpbin)),
         limits='No timing, build-speed, GC, total process-memory or complete language acceptance claim.'))
    command(directory, ['rustc', '--version', '--verbose'], 'rustc.txt')
    command(directory, ['dotnet', '--info'], 'dotnet.txt')
    command(directory, ['dotnet', 'build', HERE / 'heap-host/Host.csproj', '-c', 'Release',
                        '-p:RestoreLockedMode=true', '-o', directory / 'heap-host'], 'heap-build.log')
    outputs = []
    for profile, level in PROFILES:
        (directory / profile).mkdir()
        for side, cli in [('before', before), ('after', after), ('rust', None)]:
            dll = directory / profile / (side + '.dll')
            if cli is not None:
                args = ['dotnet', cli, 'build-library', HERE / 'Kernels.sp', '--profile', profile, '-o', dll]
                for export, method in [('read_byte', 'ReadByte'), ('literal', 'Literal'), ('dynamic', 'Dynamic')]:
                    args += ['--export', export + '=LiteralConcatKernels.' + method]
            else:
                args = ['rustc', HERE / 'main.rs', '--edition=2024', '--crate-type=cdylib', '--crate-name=rust',
                        '-C', 'opt-level=' + str(level), '-C', 'panic=abort', '-C', 'codegen-units=1',
                        '-C', 'target-cpu=x86-64',
                        f'--emit=link={dll},llvm-ir={dll.with_suffix(".ll")},asm={dll.with_suffix(".s")}']
            command(directory, args, profile + '/' + side + '.log')
            library = ctypes.CDLL(str(dll))
            for index, case in enumerate(cases()):
                fn = getattr(library, case['Export'])
                fn.argtypes = [ctypes.c_int32, ctypes.c_int32]
                fn.restype = ctypes.c_int32
                actual = fn(case['First'], case['Second'])
                outputs.append(dict(profile=profile, side=side, case=index, actual=actual))
                require(actual == case['Expected'], 'Actual native output: ' + str(outputs[-1]))
            command(directory, ['dotnet', directory / 'heap-host/Host.dll', dll, directory / 'cases.json'],
                    'heap/' + profile + '-' + side + '.json')
            command(directory, [dumpbin, '/disasm', dll], profile + '/' + side + '.disasm.txt')
            command(directory, [dumpbin, '/headers', '/exports', '/pdata', dll], profile + '/' + side + '.pe.txt')
    save(directory / 'outputs.json', outputs)
    save(directory / 'manifest.json', {p.relative_to(directory).as_posix(): sha(p)
         for p in sorted(directory.rglob('*')) if p.is_file()})


def verify(directory):
    manifest = read(directory / 'manifest.json')
    actual_files = {p.relative_to(directory).as_posix() for p in directory.rglob('*') if p.is_file()}
    require(actual_files == set(manifest) | {'manifest.json'}, 'Exact evidence inventory')
    for name, digest in manifest.items():
        require(sha(directory / name) == digest, 'Evidence fingerprint: ' + name)
    declared = cases()
    require(read(directory / 'cases.json') == declared, 'Independent complete UTF-8 oracle')
    models = {side: [heap_model(side, c) for c in declared] for side in SIDES}
    require(read(directory / 'heap-model.json') == models, 'Predeclared resource model')
    outputs = read(directory / 'outputs.json')
    expected = [dict(profile=profile, side=side, case=i, actual=c['Expected'])
                for profile, _ in PROFILES for side in SIDES for i, c in enumerate(declared)]
    require(outputs == expected, 'Every actual full native result')
    report = {}
    pids = []
    for profile, _ in PROFILES:
        report[profile] = {}
        for side in SIDES:
            path = directory / profile / (side + '.dll')
            document = read(directory / 'heap' / (profile + '-' + side + '.json'))
            require(document['SHA256'].lower() == sha(path), 'Observed actual DLL')
            require(document['Runtime'] == '10.0.10', 'Exact heap host runtime')
            pids.append(document['PID'])
            rows = document['Rows']
            require(len(rows) == len(declared), 'Complete heap matrix')
            for index, (row, case, model) in enumerate(zip(rows, declared, models[side])):
                require(row['Case'] == index and row['Input'] == case, 'Observed input identity')
                calibration, heap = row['Calibration'], row['Heap']
                for key, value in heap_model('after', case).items():
                    # Positive IAT calibration is independent of the tested task.
                    calibrated = dict(Allocations=1, Frees=1, TotalRequestedBytes=17,
                                      PeakLiveRequestedBytes=17, PeakLiveBlocks=1).get(key, 0)
                    require(calibration[key] == calibrated, '17 B positive calibration: ' + key)
                require(calibration['AllocationHistogram'] == {'17/0': 1}, 'Actual calibration hook')
                require(heap['Output'] == case['Expected'], 'Heap-observed full output')
                require(all(heap[k] == v for k, v in model.items()),
                        f'Actual heap model: {profile}/{side}/{index}: {heap} != {model}')
                histogram = Counter()
                for key, count in heap['AllocationHistogram'].items():
                    histogram[int(key.split('/')[0])] += count
                require(sum(histogram.values()) == model['Allocations'] and
                        sum(size * count for size, count in histogram.items()) == model['TotalRequestedBytes'],
                        'Observed request histogram')
                require(heap['PeakLiveHeapBytes'] >= heap['PeakLiveRequestedBytes'], 'Allocator extent lower bound')
            report[profile][side] = image(path)
    require(len(set(pids)) == 6, 'Six independent heap-observation processes')
    commands = [json.loads(line) for line in (directory / 'commands.jsonl').read_text(encoding='utf-8').splitlines()]
    require(len(commands) == 27 and all(c['exit_code'] == 0 for c in commands), 'All build/observe/disassemble commands')
    return dict(cases_per_library=len(declared), actual_outputs=len(outputs),
                calibrated_heap_observations=len(outputs), images=report,
                dynamic_control='Both consume the original buffer: one length-byte block for nonempty input.',
                timing_measured=False)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['prepare', 'verify'])
    parser.add_argument('--directory', type=Path, required=True)
    parser.add_argument('--before-cli', type=Path)
    parser.add_argument('--after-cli', type=Path)
    parser.add_argument('--dumpbin', type=Path)
    args = parser.parse_args()
    directory = args.directory.resolve()
    if args.action == 'prepare':
        require(all([args.before_cli, args.after_cli, args.dumpbin]), 'prepare needs before/after CLI and dumpbin')
        prepare(args.before_cli.resolve(), args.after_cli.resolve(), directory, args.dumpbin.resolve())
    print(json.dumps(verify(directory), ensure_ascii=False, indent=2))
