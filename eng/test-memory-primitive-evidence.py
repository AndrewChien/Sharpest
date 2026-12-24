"""Reject corrupted memory evidence after recomputing its file fingerprints."""
import argparse
import gzip
import json
from pathlib import Path
import runpy
import shutil
import tempfile

api = runpy.run_path(str(Path(__file__).with_name('verify-memory-primitives.py')))


def write(path, value):
    data = (json.dumps(value, ensure_ascii=False, separators=(',', ':'))+'\n').encode('utf-8')
    path.write_bytes(gzip.compress(data, mtime=0) if path.suffix == '.gz' else data)


def run(source):
    original = api['verify'](source)
    cases = ('buffer-hash', 'duplicate-guard', 'missing-guard', 'wrong-offset', 'wrong-value', 'wrong-shift',
             'wrong-source-output', 'duplicate-source', 'missing-source', 'image-identity', 'page-size',
             'null-zero-length', 'report-identity', 'heap-bytes', 'heap-flags', 'heap-frees', 'heap-residue',
             'duplicate-heap', 'missing-heap', 'exe-output', 'missing-observation', 'settings', 'missing-runner',
             'dll-entry', 'clr-header', 'runtime-dispatch', 'runtime-provider', 'missing-intrinsic')
    rejected = []
    for case in cases:
        with tempfile.TemporaryDirectory(prefix='sharpest-memory-evidence-') as temporary:
            root = Path(temporary)/'batch'
            shutil.copytree(source, root)
            summary = api['read'](root/'summary.json')
            report_path = root/'native/O2-Sharpest.json.gz'
            report = json.loads(gzip.decompress(report_path.read_bytes()))
            heap = api['read'](root/'heap.json')
            observations = api['read'](root/'native/observations.json')
            rows = report['Backend']['Rows']
            if case == 'buffer-hash':
                rows[0]['SHA256'] = '0'*64
            elif case == 'duplicate-guard':
                rows[1] = rows[0]
            elif case == 'missing-guard':
                rows.pop()
            elif case == 'wrong-offset':
                rows[0]['Offset'] = 32
            elif case == 'wrong-value':
                rows[0]['Value'] += 1
            elif case == 'wrong-shift':
                rows[0]['Shift'] += 1
            elif case == 'wrong-source-output':
                report['Source'][0]['Actual'] += 1
            elif case == 'duplicate-source':
                report['Source'][1] = report['Source'][0]
            elif case == 'missing-source':
                report['Source'].pop()
            elif case == 'image-identity':
                report['BackendSHA256'] = '0'*64
            elif case == 'page-size':
                report['Backend']['PageSize'] = 8192
            elif case == 'null-zero-length':
                report['Backend']['NullZeroLengthCalls'] = 2
            elif case == 'report-identity':
                report['Implementation'] = 'Rust'
            elif case.startswith('heap-'):
                row = next(r for r in heap if r['Implementation'] == 'Sharpest' and r['Count'] == 4096)
                if case == 'heap-bytes':
                    row['TotalRequestedBytes'] += 1
                elif case == 'heap-flags':
                    row['AllocationHistogram'] = {'4128/0': 1}
                elif case == 'heap-frees':
                    row['Frees'] = 0
                else:
                    row['RemainingBlocks'] = 1
            elif case == 'duplicate-heap':
                heap[1] = heap[0]
            elif case == 'missing-heap':
                heap.pop()
            elif case == 'exe-output':
                next(r for r in observations if r['Kind'] == 'Executable')['ExitCode'] += 1
            elif case == 'missing-observation':
                observations.pop()
            elif case == 'settings':
                summary['Settings']['CPU'] = 'native'
            elif case == 'missing-runner':
                del summary['SHA256']['sources/eng/memory-primitives-codegen.ps1']
            elif case in ('dll-entry', 'clr-header', 'runtime-dispatch'):
                path = root/'native/O2/backend.dll'
                pe = api['PE'](path)
                data = bytearray(pe.data)
                at = (pe.offset(original['RuntimeDispatch']['O2']['SymbolRVAs']['__isa_available'])
                      if case == 'runtime-dispatch' else pe.optional+(16 if case == 'dll-entry' else 112+14*8))
                data[at:at+4] = (4096).to_bytes(4, 'little')
                path.write_bytes(data)
                report['BackendSHA256'] = api['sha'](path)
                summary['SHA256']['native/O2/backend.dll'] = api['sha'](path)
            elif case == 'runtime-provider':
                path = root/'native/O2/backend.map'
                path.write_bytes(path.read_bytes().replace(b'libvcruntime:', b'libcmt:'))
                summary['SHA256']['native/O2/backend.map'] = api['sha'](path)
            else:
                path = root/'native/O2/sharpest.codegen.ll'
                path.write_bytes(path.read_bytes().replace(b'call void @llvm.memset', b'call void @other_memset'))
                summary['SHA256']['native/O2/sharpest.codegen.ll'] = api['sha'](path)
            for path, data in ((report_path, report), (root/'heap.json', heap),
                               (root/'native/observations.json', observations)):
                write(path, data)
                summary['SHA256'][path.relative_to(root).as_posix()] = api['sha'](path)
            write(root/'summary.json', summary)
            try:
                api['verify'](root)
            except ValueError:
                rejected.append(case)
            else:
                raise ValueError('corruption accepted: '+case)
    return dict(Rejected=len(rejected), Cases=rejected)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    args = parser.parse_args()
    print(json.dumps(run(args.directory.resolve()), indent=2))
