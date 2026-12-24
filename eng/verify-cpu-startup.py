"""Replay the production batch and the separately archived layout intervention."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy
import tempfile
import zipfile


def require(condition, message):
    if not condition:
        raise ValueError(message)


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('directory', type=Path)
parser.add_argument('--worktree', type=Path)
args = parser.parse_args()
root = args.directory.resolve()
fingerprints = json.loads((root/'archive.json').read_text(encoding='utf-8'))['SHA256']
require(set(fingerprints) == {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'}, 'archive coverage')
for name, value in fingerprints.items():
    require(not Path(name).is_absolute() and '..' not in Path(name).parts and
            hashlib.sha256((root/name).read_bytes()).hexdigest().upper() == value, 'archive fingerprint: '+name)
api = runpy.run_path(str(root/'primary/sources/eng/analyze-cpu-startup.py'))
primary = api['analyze'](root/'primary', args.worktree.resolve() if args.worktree else None)
with tempfile.TemporaryDirectory(prefix='Sharpest startup layout ') as temporary:
    destination = Path(temporary)
    with zipfile.ZipFile(root/'validation/layout.zip') as archive:
        for member in archive.namelist():
            relative = Path(member)
            require(not relative.is_absolute() and '..' not in relative.parts, 'invalid layout member')
        archive.extractall(destination)
    require((destination/'parent-archive.json').read_bytes() == (root/'primary/archive.json').read_bytes(), 'layout parent batch')
    layout_api = runpy.run_path(str(destination/'verify.py'))
    layout = layout_api['analyze'](destination)
    if args.worktree:
        for name in ('measure-cpu-startup-layout.ps1', 'analyze-cpu-startup-layout.py'):
            require((destination/'sources/eng'/name).read_bytes() == (args.worktree/'eng'/name).read_bytes(), 'layout worktree source: '+name)
print(json.dumps(dict(Primary=primary, LayoutIntervention=layout), ensure_ascii=False, indent=2))
