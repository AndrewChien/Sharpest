"""Verify three rejected copy strategies and the unchanged production compiler."""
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
seal=json.loads((root/'archive.json').read_text(encoding='utf-8'))['SHA256']
require(set(seal)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},'archive coverage')
for name,value in seal.items():
    require(not Path(name).is_absolute() and '..' not in Path(name).parts and hashlib.sha256((root/name).read_bytes()).hexdigest().upper()==value,'archive: '+name)
production=('src/Sharpest.Compiler/LlvmEmitter.Text.cs','src/Sharpest.Compiler/NativeLlvm.cs')
baseline=json.loads((root/'primary/baselines/fixed.json').read_text(encoding='utf-8-sig'))['SHA256']
for name in production:
    require(hashlib.sha256((root/'production'/name).read_bytes()).hexdigest().upper()==baseline['sources/'+name],'production compiler differs from baseline')
if args.worktree:
    for name in seal:
        if name.startswith('sources/'):
            require((root/name).read_bytes()==(args.worktree/name.removeprefix('sources/')).read_bytes(),'worktree document: '+name)
    origin=json.loads((root/'primary/origin.json').read_text(encoding='utf-8-sig'))
    for name in origin['SourcesSHA256']:
        expected=root/('production' if name in production else 'sources')/name
        if not expected.exists():expected=root/'primary/sources'/name
        require(expected.read_bytes()==(args.worktree/name).read_bytes(),'worktree source: '+name)
api=runpy.run_path(str(root/'primary/sources/eng/analyze-bounded-copy.py'))
primary=api['analyze'](root/'primary')
require(any(row['Lower']>1 for suite in primary['Suites'].values() for row in suite['Comparisons']['Candidate/Current']['Cases']),'missing third-candidate rejection evidence')
rejected={}
for name,folder in (('initial','bounded-copy-primary'),('second','bounded-copy-final-strategy')):
    with tempfile.TemporaryDirectory(prefix='Sharpest rejected copy strategy ') as temporary:
        destination=Path(temporary)
        with zipfile.ZipFile(root/f'validation/{name}.zip') as archive:
            for member in archive.namelist():
                path=Path(member)
                require(not path.is_absolute() and '..' not in path.parts,'invalid rejected member')
            archive.extractall(destination)
        initial_root=destination/folder
        initial_api=runpy.run_path(str(initial_root/'verify.py'))
        rejected[name]=initial_api['analyze'](initial_root)
        for suite,stem in (('fixed','append'),('dynamic','length')):
            for control in ('Current','Previous','Rust'):
                relative=f'{suite}/native/{control}/'+('O2/' if suite=='dynamic' else '')+stem+'.dll'
                require((root/'primary'/relative).read_bytes()==(initial_root/relative).read_bytes(),'candidate control differs')
            host='SmallCopyBench.dll' if suite=='fixed' else 'LengthBench.dll'
            require((root/'primary'/suite/'host'/host).read_bytes()==(initial_root/suite/'host'/host).read_bytes(),'candidate host differs')
            require((root/f'primary/baselines/{suite}.json').read_bytes()==(initial_root/f'baselines/{suite}.json').read_bytes(),'candidate baseline differs')
        require((root/'primary/fixed/timing-host/Host.dll').read_bytes()==(initial_root/'fixed/timing-host/Host.dll').read_bytes(),'candidate timing helper differs')
print(json.dumps(dict(ShippedCompilerChanged=False,ProductionCommit=(root/'production/commit.txt').read_text().strip(),
                      ThirdRejectedCandidate=primary,EarlierRejectedCandidates=rejected),ensure_ascii=False,indent=2))
