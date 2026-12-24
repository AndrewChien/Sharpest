"""Independently replay memory intrinsics, full-buffer hashes, heap and native closure."""
import argparse
from functools import lru_cache
import gzip
import hashlib
import itertools
import json
from pathlib import Path
import re
import runpy
import struct

eng = Path(__file__).resolve().parent
PE = runpy.run_path(str(eng/'verify-stack-probes.py'))['PE']
pe_text = runpy.run_path(str(eng/'verify-ref-local-codegen.py'))['pe_text']
LENGTHS = (*range(66), 95, 96, 97, 127, 128, 129, 255, 256, 257, 511, 512, 513, 1023, 1024, 1025,
           4095, 4096, 4097, 65535, 65536, 65537, 262144)
VALUES = (-2147483648, -257, -1, 0, 1, 127, 128, 255, 256, 2147483647)
OPERATIONS = ('fill', 'copy', 'forward', 'backward', 'self')
read = lambda p: json.loads(p.read_text(encoding='utf-8-sig'))
sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest().upper()


def require(condition, message):
    if not condition:
        raise ValueError(message)


@lru_cache(None)
def source_expected(n, value):
    if n < 0 or n > 262144:
        return -1
    prefix = sum((i+1)*((i*73+19) % 256) for i in range(16))
    suffix = sum((i+1)*((i*73+19) % 256) for i in range(n+16, n+32))
    # Sum positions 17 through n+16 without executing the native loop.
    middle = n*(n+33)//2*(value % 256)
    return (prefix+middle+suffix) % 65536


@lru_cache(None)
def initial(n):
    size = (n+128+4095)//4096*4096
    return (bytes((i*73+19) % 256 for i in range(256))*(size//256),
            bytes((i*29+23) % 256 for i in range(256))*(size//256))


@lru_cache(None)
def expected(operation, n, offset, side):
    source, before = initial(n)
    data = bytearray(before)
    value = VALUES[(n+offset+side) % len(VALUES)]
    shift = 1+(offset*7+n) % 31
    source_offset = (offset*7+n) % 32
    origin = source_offset if side == 0 else len(data)-n-source_offset
    start = offset if side == 0 else len(data)-n-offset
    if operation in ('forward', 'backward') and side == 1:
        start -= shift
    if operation == 'fill':
        data[start:start+n] = bytes((value % 256,))*n
    elif operation == 'copy':
        data[start:start+n] = source[origin:origin+n]
    else:
        origin = start+(shift if operation == 'backward' else 0)
        target = start+(shift if operation == 'forward' else 0)
        data[target:target+n] = bytes(data[origin:origin+n])
    digest = hashlib.sha256(source)
    digest.update(data)
    return value, shift, digest.hexdigest().upper()


def verify(root):
    summary = read(root/'summary.json')
    require(summary['PrimaryBaseline'] == 'Rust' and summary['FullAcceptance'] is False, 'wrong scope')
    require('release: 1.98.1' in summary['RustVersion'], 'wrong Rust version')
    require(summary['Settings'] == dict(Target='x86_64-pc-windows-msvc', CPU='x86-64', Levels=[0, 2], SharpestLLVM='20.1.2'), 'wrong settings')
    hashes = {k.replace(chr(92), '/'): v for k, v in summary['SHA256'].items()}
    required = {'native/O0-Sharpest.json.gz', 'native/O2-Sharpest.json.gz', 'native/O0-Rust.json.gz', 'native/O2-Rust.json.gz',
                'native/O0/backend.dll', 'native/O2/backend.dll', 'native/O0/sharpest.dll', 'native/O2/sharpest.dll',
                'rust/O0/rust.dll', 'rust/O2/rust.dll', 'heap.json', 'sources/src/Sharpest.Compiler/NativeBuild.cs',
                'native/observations.json', 'native/O2/sharpest.codegen.ll', 'memory-library-symbols.txt',
                'native/O0/backend.map', 'native/O2/backend.map', 'observer/Host.exe', 'observer/Host.dll',
                'observer/Host.deps.json', 'observer/Host.runtimeconfig.json',
                'sources/eng/memory-primitives-codegen.ps1', 'sources/eng/verify-memory-primitives.py',
                'sources/eng/test-memory-primitive-evidence.py', 'sources/eng/verify-stack-probes.py',
                'sources/eng/verify-ref-local-codegen.py', 'sources/benchmarks/memory-primitives/Probe.cs',
                'sources/benchmarks/memory-primitives/Kernels.sp', 'sources/benchmarks/memory-primitives/main.rs',
                'sources/benchmarks/memory-primitives/Program.cs', 'sources/benchmarks/memory-primitives/intrinsics.ll'}
    require(required <= hashes.keys(), 'missing mandatory fingerprints')
    for name, digest in hashes.items():
        require(sha(root/name) == digest, 'fingerprint mismatch: '+name)
    require({Path(t['Path']).name.lower() for t in summary['Tools']} == {'link.exe', 'dumpbin.exe', 'libcmt.lib', 'libvcruntime.lib'}, 'wrong tools/libraries')
    providers = (root/'memory-library-symbols.txt').read_text(encoding='utf-8-sig')
    require(set(re.findall(r'\b(memset|memcpy|memmove)\s*$', providers, re.M)) == {'memset', 'memcpy', 'memmove'}, 'missing memory library symbols')
    reports = []
    for mode, impl in itertools.product(('O0', 'O2'), ('Sharpest', 'Rust')):
        data = json.loads(gzip.decompress((root/f'native/{mode}-{impl}.json.gz').read_bytes()))
        require(data['PrimaryBaseline'] == 'Rust' and data['FullAcceptance'] is False, 'wrong report scope')
        require((data['Mode'], data['Implementation']) == (mode, impl), 'wrong report identity')
        backend = root/(f'native/{mode}/backend.dll' if impl == 'Sharpest' else f'rust/{mode}/rust.dll')
        source = root/(f'native/{mode}/sharpest.dll' if impl == 'Sharpest' else f'rust/{mode}/rust.dll')
        require(data['BackendSHA256'] == sha(backend) and data['SourceSHA256'] == sha(source), 'wrong image identity')
        require(data['Backend']['PageSize'] == 4096 and data['Backend']['NullZeroLengthCalls'] == 3, 'wrong page/zero-length scope')
        pending = set(itertools.product(OPERATIONS, LENGTHS, range(32), range(2)))
        for row in data['Backend']['Rows']:
            key = row['Operation'], row['Length'], row['Offset'], row['Side']
            require(key in pending, 'duplicate/unexpected guard case')
            pending.remove(key)
            require((row['Value'], row['Shift'], row['SHA256']) == expected(*key), 'wrong full-buffer result')
        require(not pending, 'missing guard case')
        pending = set(itertools.product((*LENGTHS, -1, -2147483648, 2147483647), VALUES))
        for row in data['Source']:
            key = row['Length'], row['Value']
            require(key in pending and row['Actual'] == source_expected(*key), 'duplicate/wrong source result')
            pending.remove(key)
        require(not pending, 'missing source result')
        reports.append(dict(Mode=mode, Implementation=impl, GuardCases=28160, SourceCases=910))
    observations = read(root/'native/observations.json')
    pending = {('Executable', m, '') for m in ('O0', 'O2')} | {('Library', m, i) for m in ('O0', 'O2') for i in ('Sharpest', 'Rust')}
    for row in observations:
        key = row['Kind'], row['Mode'], row.get('Implementation', '')
        require(key in pending, 'duplicate/unexpected observation')
        pending.remove(key)
        require(row.get('ExitCode') == source_expected(4097, 255) if key[0] == 'Executable'
                else row['Report'] == f'{key[1]}-{key[2]}.json.gz', 'wrong observation result')
    require(not pending, 'missing observation')
    pending = set(itertools.product(('O0', 'O2'), ('Sharpest', 'Rust'), (-1, 0, 1, 4096, 65536, 262144), (0, 128, 255)))
    for row in read(root/'heap.json'):
        key = row['Mode'], row['Implementation'], row['Count'], row['Seed']
        require(key in pending, 'duplicate/unexpected heap case')
        pending.remove(key)
        n, value = key[2:]
        count, size = (1, n+32) if n >= 0 else (0, 0)
        fields = dict(PrimaryBaseline='Rust', Export='source_fill', Output=source_expected(n, value),
                      Allocations=count, Frees=count, Reallocations=0, TotalRequestedBytes=size, TotalResizeRequestedBytes=0,
                      PeakLiveRequestedBytes=size, PeakLiveBlocks=count, RemainingBlocks=0, RemainingRequestedBytes=0)
        require(all(row[k] == v for k, v in fields.items()), 'wrong heap result')
        require(row['AllocationHistogram'] == ({f'{size}/'+('8' if key[1] == 'Sharpest' else '0'): 1} if count else {}), 'wrong heap allocation requests')
        require(row['PeakLiveHeapBytes'] >= size, 'heap extent below payload')
    require(not pending, 'missing heap case')
    images, dispatch = {}, {}
    for mode in ('O0', 'O2'):
        for kind, exports in [('sharpest', ('source_fill',)), ('backend', ('fill', 'copy', 'move')), ('rust', ('fill', 'copy', 'move', 'source_fill'))]:
            path = root/(f'rust/{mode}/rust.dll' if kind == 'rust' else f'native/{mode}/{kind}.dll')
            pe = PE(path)
            _, info = pe_text(path, exports)
            if kind != 'rust':
                require(pe.u32(pe.optional+16) == 0, 'unexpected DLL entry point')
                require(set(pe.imports()) <= {'KERNEL32.DLL'}, 'unexpected runtime DLL dependency')
            images[f'{mode}-{kind}'] = dict(**info, Imports=pe.imports())
            if kind == 'backend':
                mapping = (root/f'native/{mode}/backend.map').read_text(encoding='utf-8-sig')
                symbols = {}
                for name in ('memset', 'memcpy', 'memmove', '__isa_available', '__isa_enabled',
                             '__memset_fast_string_threshold', '__memset_nt_threshold', '__isa_inverted'):
                    match = re.search(r'^\s+[0-9A-Fa-f]+:[0-9A-Fa-f]+\s+'+re.escape(name)+r'\s+([0-9A-Fa-f]{16})\s+(?:f\s+)?(\S+)', mapping, re.M)
                    require(match is not None, 'missing linked runtime symbol: '+name)
                    symbols[name] = int(match[1], 16)-struct.unpack_from('<Q', pe.data, pe.optional+24)[0]
                    require(match[2].startswith('libvcruntime:' if name.startswith('mem') else 'libcmt:'), 'wrong runtime provider')
                require(symbols['memcpy'] == symbols['memmove'], 'unexpected copy/move implementation')
                values = {name: int.from_bytes(pe.data[pe.offset(rva):pe.offset(rva)+(4 if name in ('__isa_available', '__isa_enabled') else 8)], 'little')
                          for name, rva in symbols.items() if name.startswith('__')}
                require(values == dict(__isa_available=1, __isa_enabled=2, __memset_fast_string_threshold=524288,
                                       __memset_nt_threshold=33554432, __isa_inverted=(1 << 64)-1), 'runtime dispatch defaults changed')
                dispatch[mode] = dict(SymbolRVAs=symbols, InitialValues=values)
        pe = PE(root/f'native/{mode}/fill.exe')
        require(pe.u32(pe.optional+16) != 0 and set(pe.imports()) <= {'KERNEL32.DLL'}, 'wrong native EXE closure')
    # The real language loop must exercise the formerly unresolved intrinsic.
    ir = (root/'native/O2/sharpest.codegen.ll').read_text()
    require(re.search(r'call void @llvm[.]memset', ir), 'source fill did not retain memset')
    return dict(PrimaryBaseline='Rust', FullAcceptance=False, GuardCasesPerImage=28160, SourceCasesPerImage=910,
                NativeOutputChecks=116280, NullZeroLengthCalls=12, HeapObservations=72, VerifiedFingerprints=len(hashes),
                Images=images, RuntimeDispatch=dispatch, TimingMeasured=False)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    output = json.dumps(verify(args.directory.resolve()), ensure_ascii=False, indent=2)
    if args.save:
        with (args.directory/'verification.json').open('x', encoding='utf-8') as file:
            file.write(output+'\n')
    print(output)
