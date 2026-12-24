"""Verify byte-buffer outputs, source fingerprints, layouts and actual Rust/Sharpest DLLs."""
import argparse
import itertools
import json
from pathlib import Path
import re
import runpy

eng = Path(__file__).resolve().parent
shared = runpy.run_path(str(eng / 'verify-ref-local-codegen.py'))
PE = runpy.run_path(str(eng / 'verify-stack-probes.py'))['PE']
require, sha = shared['require'], shared['sha256']
EXPORTS = ('checksum', 'parse')
COUNTS = (-1, 0, 1, 2, 7, 8, 9, 31, 257, 65536)
SEEDS = (-2147483648, -17, 0, 7, 2147483647)


def oracle(export, count, seed):
    if count < 0:
        return -1
    if export == 'checksum':
        # Every full 256-byte cycle is a permutation of 0..255.
        cycles, tail = divmod(count, 256)
        return (cycles*32640 + sum((seed+17*i) % 256 for i in range(tail))) % 65536
    # Parse independent decimal groups, rather than copying the byte scanner.
    total = 0
    for start in range(0, count, 8):
        digits = ''.join(str((i+seed) % 8) for i in range(start, min(start+7, count)))
        total += int(digits or '0')
    return total % 65536


def verify(directory):
    read = lambda path: json.loads(path.read_text(encoding='utf-8-sig'))
    summary = read(directory / 'summary.json')
    require(summary['PrimaryBaseline'] == 'Rust' and summary['FullAcceptance'] is False, 'wrong acceptance scope')
    require('release: 1.98.1' in summary['RustVersion'], 'wrong Rust version')
    require(summary['Settings']['CPU'] == 'x86-64' and summary['Settings']['Target'] == 'x86_64-pc-windows-msvc', 'wrong target')
    hashes = {p.replace(chr(92), '/'): digest for p, digest in summary['SHA256'].items()}
    required = {'benchmarks/bytes/Kernels.sp', 'benchmarks/bytes/Layout.sp', 'benchmarks/bytes/main.rs',
                'eng/byte-codegen.ps1', 'native/sharpest.dll', 'native/rust.dll', 'native/codegen/manifest.json',
                'native/observer/Host.dll', 'heap-observations.json', 'outputs.json'}
    require(required <= hashes.keys(), 'missing mandatory fingerprints')
    for name, digest in hashes.items():
        path = directory / (name if name in ('outputs.json','heap-observations.json') or name.startswith('native/') else 'sources/' + name)
        require(sha(path.read_bytes()) == digest, f'fingerprint mismatch: {path}')
    expected = set(itertools.product(('Sharpest', 'Rust'), EXPORTS, COUNTS, SEEDS))
    outputs = read(directory / 'outputs.json')
    require(len(outputs) == summary['ValidatedOutputs'] == len(expected), 'incomplete output count')
    for row in outputs:
        key = row['Implementation'], row['Export'], row['Count'], row['Seed']
        require(key in expected, f'unexpected or duplicate output: {key}')
        expected.remove(key)
        require(row['Actual'] == row['Expected'] == oracle(*key[1:]), f'wrong output: {key}')
    require(not expected, 'missing output cases')
    heap = read(directory / 'heap-observations.json')
    expected_heap = set(itertools.product(('sharpest','rust'), EXPORTS, (0,257,65536)))
    for row in heap:
        key = row['Implementation'], row['Export'], row['Count']
        require(key in expected_heap, 'unexpected or duplicate heap case')
        expected_heap.remove(key)
        count = row['Count']
        allocations = int(count > 0)
        fields = {'PrimaryBaseline':'Rust', 'Seed':7, 'Output':oracle(row['Export'],count,7),
                  'Allocations':allocations, 'Frees':allocations, 'Reallocations':0,
                  'TotalRequestedBytes':count, 'TotalResizeRequestedBytes':0, 'PeakLiveRequestedBytes':count,
                  'PeakLiveBlocks':allocations, 'RemainingBlocks':0, 'RemainingRequestedBytes':0}
        require(all(row[name] == value for name,value in fields.items()), f'wrong heap counters: {key}')
        require(row['PeakLiveHeapBytes'] >= count, 'heap extent smaller than request')
        require(row['AllocationHistogram'] == ({f'{count}/8':1} if count else {}), 'wrong allocation requests/flags')
    require(not expected_heap and len(heap) == 12, 'incomplete heap observations')
    native = directory / 'native'
    manifest = read(native / 'codegen/manifest.json')
    require(manifest['PrimaryBaseline'] == 'Rust', 'wrong disassembly baseline')
    require({b['Implementation'] for b in manifest['Binaries']} == {'sharpest', 'rust'}, 'wrong disassembly images')
    images = {}
    for implementation in ('sharpest', 'rust'):
        binary = native / (implementation + '.dll')
        require(next(b['SHA256'] for b in manifest['Binaries'] if b['Implementation'] == implementation) == sha(binary.read_bytes()), 'disassembled image mismatch')
        shared['pe_text'](binary, EXPORTS)
        pe = PE(binary)
        functions = {}
        for export in EXPORTS:
            rva = pe.export(export)
            start, code = pe.function(rva)
            require(start == rva, 'export is not the function start')
            functions[export] = {'RVA': rva, 'Bytes': len(code), 'SHA256': sha(code), 'Boundary': 'PE .pdata'}
        images[implementation] = {'SHA256': sha(binary.read_bytes()), 'Functions': functions}
    sharpest_layout = (native / 'codegen/sharpest.layout.txt').read_text(encoding='utf-8-sig')
    rust_layout = (native / 'codegen/rust.layout.txt').read_text(encoding='utf-8-sig')
    for line in ('struct Sharpest.Bytes.ByteTriple: size=3, align=1', 'struct Sharpest.Bytes.Mixed: size=12, align=4',
                 'variant Option<byte>: size=2, align=1', 'variant Option<bool>: size=1, align=1',
                 'array byte[]: size=16, align=8, data=0, length=8 (i32), elementSize=1, elementAlign=1'):
        require(line in sharpest_layout, f'missing Sharpest layout: {line}')
    for line in ('u8: size=1, align=1', 'ByteTriple: size=3, align=1, offsets=0,1,2',
                 'Mixed: size=12, align=4, offsets=0,4,8', 'Option<u8>: size=2, align=1',
                 'Option<bool>: size=1, align=1', 'Box<[u8]>: size=16, align=8'):
        require(line in rust_layout, f'missing Rust layout: {line}')
    require(re.search(r'ByteTriple:.*\n  \+0 byte A\n  \+1 byte B\n  \+2 byte C', sharpest_layout), 'wrong compact byte fields')
    require(re.search(r'Mixed:.*\n  \+0 byte A\n  \+4 int Number\n  \+8 byte B', sharpest_layout), 'wrong mixed fields')
    return {'PrimaryBaseline': 'Rust', 'FullAcceptance': False, 'VerifiedOutputs': len(outputs),
            'VerifiedFingerprints': len(hashes), 'VerifiedHeapObservations': len(heap), 'Images': images,
            'OptimizedIR': {'Sharpest': shared['ir_functions'](native / 'sharpest.codegen.ll', 'sharpest_export_', EXPORTS),
                            'Rust': shared['ir_functions'](native / 'rust.ll', '', EXPORTS)},
            'VerifierSHA256': sha(Path(__file__).read_bytes()),
            'Scope': 'Byte storage, decimal ASCII byte scanning, layouts and code generation; no string, timing or process-memory acceptance.'}


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    report = json.dumps(verify(args.directory.resolve()), ensure_ascii=False, indent=2)
    if args.save:
        with (args.directory / 'verification.json').open('x', encoding='utf-8') as output:
            output.write(report + '\n')
    print(report)
