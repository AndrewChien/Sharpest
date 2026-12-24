"""Check rejection of damaged byte benchmark evidence, including consistently rehashed JSON."""
import argparse
import json
from pathlib import Path
import runpy
import shutil
import tempfile

verifier = runpy.run_path(str(Path(__file__).with_name('verify-byte-codegen.py')))
verify, sha = verifier['verify'], verifier['sha']


def check(baseline):
    verify(baseline)
    rejected = []
    cases = ('duplicate output', 'wrong matching actual/expected', 'missing output', 'changed source', 'changed DLL',
             'duplicate heap case', 'wrong requested bytes', 'wrong heap output', 'wrong allocation flags',
             'wrong byte layout', 'missing runner fingerprint', 'wrong baseline')
    for case in cases:
        with tempfile.TemporaryDirectory(prefix='sharpest-byte-evidence-') as temporary:
            root = Path(temporary) / 'batch'
            shutil.copytree(baseline, root, ignore=lambda directory, names: ['verification'] if Path(directory) == baseline else [])
            summary = json.loads((root / 'summary.json').read_text(encoding='utf-8-sig'))

            def update(name, value):
                path = root / name
                path.write_text(json.dumps(value), encoding='utf-8')
                key = next(k for k in summary['SHA256'] if k.replace(chr(92), '/') == name)
                summary['SHA256'][key] = sha(path.read_bytes())

            rows = json.loads((root / 'outputs.json').read_text(encoding='utf-8-sig'))
            heap = json.loads((root / 'heap-observations.json').read_text(encoding='utf-8-sig'))
            if case == 'duplicate output':
                rows[-1] = rows[0]
                update('outputs.json', rows)
            elif case == 'wrong matching actual/expected':
                rows[0]['Actual'] += 1
                rows[0]['Expected'] += 1
                update('outputs.json', rows)
            elif case == 'missing output':
                update('outputs.json', rows[:-1])
                summary['ValidatedOutputs'] -= 1
            elif case == 'changed source':
                with (root / 'sources/benchmarks/bytes/Kernels.sp').open('ab') as output:
                    output.write(b'// changed')
            elif case == 'changed DLL':
                with (root / 'native/sharpest.dll').open('ab') as output:
                    output.write(b'changed')
            elif case == 'duplicate heap case':
                heap[-1] = heap[0]
                update('heap-observations.json', heap)
            elif case in ('wrong requested bytes', 'wrong heap output', 'wrong allocation flags'):
                row = next(r for r in heap if r['Count'] == 257)
                if case == 'wrong requested bytes':
                    row['TotalRequestedBytes'] += 1
                elif case == 'wrong heap output':
                    row['Output'] += 1
                else:
                    row['AllocationHistogram'] = {'257/0': 1}
                update('heap-observations.json', heap)
            elif case == 'wrong byte layout':
                name = 'native/codegen/sharpest.layout.txt'
                path = root / name
                path.write_text(path.read_text(encoding='utf-8-sig').replace('Option<byte>: size=2', 'Option<byte>: size=1'), encoding='utf-8')
                key = next(k for k in summary['SHA256'] if k.replace(chr(92), '/') == name)
                summary['SHA256'][key] = sha(path.read_bytes())
            elif case == 'missing runner fingerprint':
                del summary['SHA256']['eng/byte-codegen.ps1']
            else:
                summary['PrimaryBaseline'] = '.NET'
            (root / 'summary.json').write_text(json.dumps(summary), encoding='utf-8')
            try:
                verify(root)
            except ValueError:
                rejected.append(case)
            else:
                raise RuntimeError('Damaged evidence accepted: ' + case)
    return {'Rejected': rejected, 'Count': len(rejected), 'VerifierSHA256': sha(Path(__file__).with_name('verify-byte-codegen.py').read_bytes())}


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', type=Path)
    args = parser.parse_args()
    report = json.dumps(check(args.directory.resolve()), ensure_ascii=False, indent=2)
    if args.save:
        with args.save.open('x', encoding='utf-8') as output:
            output.write(report + '\n')
    print(report)
