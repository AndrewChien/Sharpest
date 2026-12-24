"""Recheck graph outputs, heap observations, frozen timing and actual DLL ranges."""
import argparse
import itertools
import json
from pathlib import Path
import re
import runpy

eng = Path(__file__).resolve().parent
analysis = runpy.run_path(str(eng / 'analyze-shared-graph.py'))
PE = runpy.run_path(str(eng / 'verify-stack-probes.py'))['PE']
require, read_json, sha = (analysis[name] for name in ('require', 'read_json', 'sha'))


def verify(root):
    timing = analysis['analyze'](root)
    analysis['verify_saved'](root, timing)
    baseline, _ = analysis['verify_provenance'](root)
    summary = read_json(baseline / 'summary.json')
    outputs = read_json(baseline / 'outputs.json')
    expected = set(itertools.product(('sharpest', 'rust'), (0, 1, 257, 65536, 1048576), (-17, 7, 65535)))
    seen = set()
    for row in outputs:
        key = row['Implementation'], row['Count'], row['Seed']
        require(key in expected and key not in seen, f'Unexpected output case: {key}')
        seen.add(key)
        require(row['Actual'] == row['Expected'] == analysis['oracle'](*key[1:]), f'Output mismatch: {key}')
    require(seen == expected and summary['ValidatedOutputs'] == len(outputs), 'Incomplete correctness cases')
    observations = read_json(baseline / 'heap-observations.json')
    require(len(observations) == 2 and observations == summary['HeapObservations'], 'Wrong heap observations')
    for row in observations:
        expected_fields = {
            'PrimaryBaseline': 'Rust', 'Export': 'shared_graph', 'Count': 1048576, 'Seed': 7, 'Output': 7,
            'Allocations': 1, 'Frees': 1, 'Reallocations': 0, 'TotalRequestedBytes': 12582912,
            'TotalResizeRequestedBytes': 0, 'PeakLiveRequestedBytes': 12582912,
            'PeakLiveHeapBytes': 12582912, 'PeakLiveBlocks': 1, 'RemainingBlocks': 0,
            'RemainingRequestedBytes': 0, 'AllocationHistogram': {'12582912/0': 1},
        }
        require(row == expected_fields, 'Heap request observation mismatch')
    codegen = baseline / 'native/codegen'
    manifest = read_json(codegen / 'manifest.json')
    require(manifest['PrimaryBaseline'] == 'Rust' and len(manifest['Binaries']) == 2, 'Wrong disassembly manifest')
    images = {}
    for impl in ('sharpest', 'rust'):
        binary = baseline / 'native' / f'{impl}.dll'
        entries = [item for item in manifest['Binaries'] if item['Implementation'] == impl]
        require(len(entries) == 1 and entries[0]['SHA256'] == sha(binary), 'Disassembled DLL differs from timed DLL')
        pe = PE(binary)
        start, code = pe.function(pe.export('shared_graph'))
        require(start == pe.export('shared_graph'), 'Export is not the function start')
        ir = (baseline / 'native' / ('sharpest.codegen.ll' if impl == 'sharpest' else 'rust.ll')).read_text(encoding='utf-8-sig')
        symbol = 'sharpest_export_shared_graph' if impl == 'sharpest' else 'shared_graph'
        body = re.search(r'^define [^\n]* @' + symbol + r'\(.*?^}', ir, re.M | re.S)[0]
        images[impl] = {
            'SHA256': sha(binary), 'ExportRVA': f'0x{start:X}', 'ExportFunctionBytes': len(code),
            'Boundary': 'PE .pdata; excludes separately emitted allocator/growth helpers',
            'TextVirtualBytes': next(section[1] for section in pe.sections if section[0] == '.text'),
            'ImportDLLs': pe.imports(), 'OptimizedIRAllocaInstructions': body.count(' alloca '),
            'OptimizedIRCalls': re.findall(r'\bcall\b[^\n@]*@([^ (]+)\(', body),
        }
    return {
        'PrimaryBaseline': 'Rust', 'FullAcceptance': False,
        'VerifiedBaselineFiles': timing['Evidence']['VerifiedBaselineFiles'],
        'VerifiedCorrectnessOutputs': len(outputs), 'VerifiedTimedOutputs': timing['CheckedTimedOutputs'],
        'IndependentTimingProcesses': timing['IndependentProcesses'], 'HeapObservations': len(observations),
        'Images': images,
        'CodegenSHA256': {path.name: sha(path) for path in sorted(codegen.iterdir()) if path.is_file()},
        'ProvenanceSHA256': sha(root / 'process-sampling/provenance.json'),
        'Scope': 'This frozen arena-backed index graph only; no general sharing, process-memory or full language acceptance claim.',
    }


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    action = parser.add_mutually_exclusive_group()
    action.add_argument('--save', action='store_true')
    action.add_argument('--verify', action='store_true')
    args = parser.parse_args()
    result = verify(args.directory)
    output = args.directory / 'verification.json'
    if args.verify:
        require(read_json(output) == result, 'Saved verification mismatch')
    if args.save:
        with output.open('x', encoding='utf-8', newline=chr(10)) as target:
            target.write(json.dumps(result, indent=2) + chr(10))
    print(json.dumps(result, indent=2))
