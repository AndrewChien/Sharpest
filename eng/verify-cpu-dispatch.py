"""Verify the primary dispatch experiment and an optional independent full-entry replay."""
import argparse
import json
from pathlib import Path
import runpy
import tempfile
import zipfile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('directory', type=Path)
parser.add_argument('--worktree', type=Path)
parser.add_argument('--save', action='store_true')
args = parser.parse_args()
root = args.directory.resolve()
api = runpy.run_path(str(root/'sources/eng/analyze-cpu-dispatch.py'))
primary = api['analyze'](root, args.worktree.resolve() if args.worktree else None)
result = dict(Primary=primary)
for name, key in (('pid-reuse', 'PIDReuseBatch'), ('replay', 'FullEntryReplay')):
    if not (root/f'validation/{name}.zip').exists():
        continue
    with tempfile.TemporaryDirectory(prefix='Sharpest dispatch replay ') as temporary:
        destination = Path(temporary)
        with zipfile.ZipFile(root/f'validation/{name}.zip') as archive:
            for member in archive.namelist():
                relative = Path(member)
                api['require'](not relative.is_absolute() and '..' not in relative.parts and relative.parts[0] == 'replay', 'invalid replay member')
            archive.extractall(destination)
        replay_root = destination/'replay'
        origin, replay_origin = api['read'](root/'origin.json'), api['read'](replay_root/'origin.json')
        api['require'](all(origin[k] == replay_origin[k] for k in ('InputManifestSHA256', 'TimingOriginSHA256')), 'replay inputs differ')
        for relative, value in origin['SourcesSHA256'].items():
            if not relative.startswith('eng/'):
                api['require'](replay_origin['SourcesSHA256'][relative] == value, 'replay measurement source differs')
        for relative in ('host/DispatchProbe.dll', 'timing-host/Host.dll', 'native/diagnostic.dll', 'baseline/sharpest.dll', 'baseline/rust.dll'):
            api['require'](api['sha'](root/relative) == api['sha'](replay_root/relative), 'replay measured image differs')
        result[key] = api['analyze'](replay_root)
if args.save:
    api['require'](not (root/'archive.json').exists(), 'archive already sealed')
    (root/'analysis.json').write_text(json.dumps(primary, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')
    (root/'archive.json').write_text(json.dumps(dict(SHA256={p.relative_to(root).as_posix(): api['sha'](p)
        for p in sorted(root.rglob('*')) if p.is_file()}), indent=2)+'\n', encoding='utf-8')
print(json.dumps(result, ensure_ascii=False, indent=2))
