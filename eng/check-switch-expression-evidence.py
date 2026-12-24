"""Exercise rejection of corrupted switch evidence on disposable copies."""
import argparse
import json
import runpy
import shutil
import struct
import tempfile
from pathlib import Path


def check(batch, eng):
    verify = runpy.run_path(str(eng / 'verify-switch-expression-codegen.py'))['verify']
    PE = runpy.run_path(str(eng / 'verify-stack-probes.py'))['PE']
    rejected = []
    names = ['wrong-output', 'wrong-expected', 'missing-output', 'duplicate-output', 'primary-baseline',
             'full-acceptance', 'output-count', 'constant-table', 'shim-target', 'range-code', 'optimized-ir']
    for name in names:
        with tempfile.TemporaryDirectory(prefix='sharpest-switch-evidence-') as temporary:
            target = Path(temporary) / 'copy'
            shutil.copytree(batch, target)
            read = lambda p: json.loads(p.read_text(encoding='utf-8-sig'))
            if name in names[:4]:
                path = target / 'outputs.json'
                rows = read(path)
                if name == 'wrong-output':
                    rows[0]['Actual'] ^= 1
                elif name == 'wrong-expected':
                    rows[0]['Expected'] ^= 1
                elif name == 'missing-output':
                    rows.pop()
                else:
                    rows.append(rows[0])
                path.write_text(json.dumps(rows), encoding='utf-8')
            elif name in names[4:7]:
                path = target / 'build.json'
                data = read(path)
                if name == 'primary-baseline':
                    data['PrimaryBaseline'] = '.NET'
                elif name == 'full-acceptance':
                    data['FullAcceptance'] = True
                else:
                    data['ValidatedOutputs'] -= 1
                path.write_text(json.dumps(data), encoding='utf-8')
            elif name == 'optimized-ir':
                path = target / 'native/sharpest.codegen.ll'
                text = path.read_text(encoding='utf-8-sig')
                assert '%a0' in text
                path.write_text(text.replace('  %r2.i =', '  %unused = alloca i32\n  %r2.i =', 1), encoding='utf-8')
            else:
                impl = 'rust' if name == 'shim-target' else 'sharpest'
                path = target / f'native/{impl}.dll'
                data = bytearray(path.read_bytes())
                if name == 'constant-table':
                    offset = data.index(struct.pack('<8i', 11, 23, 7, 19, 41, 3, 31, 13))
                else:
                    pe = PE(path)
                    offset = pe.offset(0x1280 if name == 'shim-target' else pe.export('ranges'))
                data[offset] ^= 1
                path.write_bytes(data)
            try:
                verify(target, eng)
            except AssertionError:
                rejected.append(name)
            else:
                raise AssertionError(f'Corruption accepted: {name}')
    return dict(RejectedChecks=rejected, Count=len(rejected), OriginalEvidenceUnmodified=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', type=Path)
    args = parser.parse_args()
    result = check(args.directory, Path(__file__).resolve().parent)
    text = json.dumps(result, indent=2)
    if args.save:
        with args.save.open('x', encoding='utf-8') as output:
            output.write(text+'\n')
    print(text)
