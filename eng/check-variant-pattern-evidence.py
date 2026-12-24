"""Exercise independent rejection checks without changing the original evidence."""
import argparse
import json
from pathlib import Path
import runpy
import shutil
import tempfile


def check(batch, eng):
    verify = runpy.run_path(str(eng / 'verify-variant-pattern-codegen.py'))['verify']
    original = verify(batch, eng)
    rejected = []
    changes = ['actual', 'expected-and-actual', 'missing-row', 'duplicate-row', 'primary-baseline',
               'acceptance', 'manifest-hash', 'binary', 'optimized-ir', 'disassembly']
    with tempfile.TemporaryDirectory(prefix='sharpest-pattern-evidence-') as temporary:
        candidate = Path(temporary) / 'batch'
        for change in changes:
            shutil.copytree(batch, candidate, dirs_exist_ok=True)
            def edit_json(relative, action):
                path = candidate / relative
                data = json.loads(path.read_text(encoding='utf-8-sig'))
                action(data)
                path.write_text(json.dumps(data), encoding='utf-8')
            if change == 'actual':
                edit_json('outputs.json', lambda r: r[0].update(Actual=r[0]['Actual']+1))
            elif change == 'expected-and-actual':
                edit_json('outputs.json', lambda r: r[0].update(Actual=r[0]['Actual']+1, Expected=r[0]['Expected']+1))
            elif change == 'missing-row':
                edit_json('outputs.json', lambda r: r.pop())
            elif change == 'duplicate-row':
                edit_json('outputs.json', lambda r: r.append(r[0]))
            elif change == 'primary-baseline':
                edit_json('build.json', lambda r: r.update(PrimaryBaseline='.NET'))
            elif change == 'acceptance':
                edit_json('build.json', lambda r: r.update(FullAcceptance=True))
            elif change == 'manifest-hash':
                edit_json('native/codegen/manifest.json', lambda r: r['Binaries'][0].update(SHA256='0'*64))
            elif change == 'binary':
                path = candidate / 'native/sharpest.dll'
                data = bytearray(path.read_bytes())
                data[-1] ^= 1
                path.write_bytes(data)
            elif change == 'optimized-ir':
                path = candidate / 'native/sharpest.codegen.ll'
                data = path.read_text(encoding='utf-8-sig')
                start = data.index('@sharpest_export_scalar(')
                at = data.index('{', start)+1
                path.write_text(data[:at]+'\n  %tampered = alloca i32'+data[at:], encoding='utf-8')
            else:
                path = candidate / 'native/codegen/rust.disasm.txt'
                data = path.read_text(encoding='utf-8-sig')
                path.write_text('\n'.join(line for line in data.splitlines() if 'call' not in line), encoding='utf-8')
            try:
                verify(candidate, eng)
            except (AssertionError, ValueError, IndexError, TypeError):
                rejected.append(change)
            else:
                raise AssertionError(f'corruption was accepted: {change}')
    assert verify(batch, eng) == original
    return dict(Count=len(rejected), RejectedChecks=rejected, OriginalEvidenceUnmodified=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    report = check(args.directory, Path(__file__).resolve().parent)
    text = json.dumps(report, indent=2)
    if args.save:
        with (args.directory / 'tamper-checks.json').open('x', encoding='utf-8') as output:
            output.write(text+'\n')
    print(text)
