"""Replay the final short-copy candidate and preserve its first failed inlining candidate."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy
import tempfile
import zipfile


def require(condition,message):
    if not condition:raise ValueError(message)


parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path);parser.add_argument('--worktree',type=Path)
args=parser.parse_args();root=args.directory.resolve()
fingerprints=json.loads((root/'archive.json').read_text(encoding='utf-8'))['SHA256']
require(set(fingerprints)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},'archive coverage')
for name,value in fingerprints.items():
    require(not Path(name).is_absolute() and '..' not in Path(name).parts and hashlib.sha256((root/name).read_bytes()).hexdigest().upper()==value,'archive fingerprint: '+name)
if args.worktree:
    require((root/'sources/eng/verify-small-copy.py').read_bytes()==(args.worktree/'eng/verify-small-copy.py').read_bytes(),'worktree outer verifier')
api=runpy.run_path(str(root/'primary/sources/eng/analyze-small-copy.py'))
primary=api['analyze'](root/'primary',args.worktree.resolve() if args.worktree else None)
with tempfile.TemporaryDirectory(prefix='Sharpest failed small-copy candidate ') as temporary:
    destination=Path(temporary)
    with zipfile.ZipFile(root/'validation/initial.zip') as archive:
        for member in archive.namelist():
            relative=Path(member)
            require(not relative.is_absolute() and '..' not in relative.parts,'invalid initial member')
        archive.extractall(destination)
    initial_api=runpy.run_path(str(destination/'verify.py'))
    initial=initial_api['analyze'](destination)
    current_origin=api['read'](root/'primary/origin.json');initial_origin=api['read'](destination/'origin.json')
    require(set(current_origin['SourcesSHA256'])==set(initial_origin['SourcesSHA256']),'candidate source coverage differs')
    for name,value in current_origin['SourcesSHA256'].items():
        if name not in ('src/Sharpest.Compiler/LlvmEmitter.Text.cs','docs/rfcs/0036-small-string-copy.md'):
            require(initial_origin['SourcesSHA256'][name]==value,'candidate source changed: '+name)
    source='sources/src/Sharpest.Compiler/LlvmEmitter.Text.cs'
    original=(destination/source).read_bytes();final=(root/'primary'/source).read_bytes()
    signature=b'define internal void @sharpest_append_string(ptr nocapture %target, %sharpest.string %suffix)'
    require(original.count(signature+b' {')==1 and original.replace(signature+b' {',signature+b' alwaysinline {',1)==final,'candidate change beyond append inlining')
    for name in ('Current','Previous','Pad48','Rust'):
        relative=f'native/{name}/append.dll'
        require((root/'primary'/relative).read_bytes()==(destination/relative).read_bytes(),'candidate control differs')
    for name in ('host/SmallCopyBench.dll','timing-host/Host.dll','parent-archive.json'):
        require((root/'primary'/name).read_bytes()==(destination/name).read_bytes(),'candidate measurement input differs')
print(json.dumps(dict(Primary=primary,InitialFailedCandidate=initial),ensure_ascii=False,indent=2))
