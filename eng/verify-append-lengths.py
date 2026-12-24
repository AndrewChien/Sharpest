"""Verify the frozen dynamic-length batch, its report and separately preserved preparation evidence."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy


def require(condition,message):
    if not condition:raise ValueError(message)


parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path);parser.add_argument('--worktree',type=Path)
args=parser.parse_args();root=args.directory.resolve()
fingerprints=json.loads((root/'archive.json').read_text(encoding='utf-8'))['SHA256']
require(set(fingerprints)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},'archive coverage')
for name,value in fingerprints.items():
    require(not Path(name).is_absolute() and '..' not in Path(name).parts and
            hashlib.sha256((root/name).read_bytes()).hexdigest().upper()==value,'archive fingerprint: '+name)
if args.worktree:
    require((root/'sources/eng/verify-append-lengths.py').read_bytes()==(args.worktree/'eng/verify-append-lengths.py').read_bytes(),'worktree outer verifier')
    require((root/'report.md').read_bytes()==(args.worktree/'benchmarks/codegen/2026-12-24-append-lengths.md').read_bytes(),'worktree report')
for name in ('scalar','length1','length16','length17','length257'):
    require((root/f'primary/native/Current/{name}.exe').read_bytes()==(root/f'primary/native/Previous/{name}.exe').read_bytes(),'constant-length EXE differs: '+name)
api=runpy.run_path(str(root/'primary/verify.py'))
print(json.dumps(api['analyze'](root/'primary',args.worktree.resolve() if args.worktree else None),ensure_ascii=False,indent=2))
