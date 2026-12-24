"""Verify the shipped dynamic-append change, its paired Rust evidence and preflight history."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy
import zipfile


def require(condition,message):
    if not condition:raise ValueError(message)


parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path);parser.add_argument('--worktree',type=Path)
args=parser.parse_args();root=args.directory.resolve()
seal=json.loads((root/'archive.json').read_text(encoding='utf-8'))['SHA256']
require(set(seal)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},'archive coverage')
for name,value in seal.items():
    require(not Path(name).is_absolute() and '..' not in Path(name).parts and
            hashlib.sha256((root/name).read_bytes()).hexdigest().upper()==value,'archive: '+name)
if args.worktree:
    for name in seal:
        if name.startswith('sources/'):
            require((root/name).read_bytes()==(args.worktree/name.removeprefix('sources/')).read_bytes(),'worktree document: '+name)
api=runpy.run_path(str(root/'primary/verify.py'))
result=api['analyze'](root/'primary',args.worktree)
require(not any(row['Lower']>1 for suite in result['Suites'].values()
                for row in suite['Comparisons']['Candidate/Current']['Cases']),'current regression')
require(result['Suites']['dynamic']['Comparisons']['Candidate/Current']['Aggregate']['Upper']<1,'dynamic improvement')
with zipfile.ZipFile(root/'validation/preflights.zip') as archive:
    inventory=json.loads(archive.read('inventory.json'))
    require(inventory['TimingPerformed'] is False,'preflight scope')
    require(set(archive.namelist())==set(inventory['SHA256'])|{'inventory.json'},'preflight coverage')
    for name,value in inventory['SHA256'].items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and
                hashlib.sha256(archive.read(name)).hexdigest().upper()==value,'preflight: '+name)
for name in ('plain','optimized'):
    text=(root/f'validation/corruption-{name}.log').read_text(encoding='utf-8-sig')
    require('Passed 43 corruption checks and restored both suites.' in text and
            text.count('Verified 823543 ordered bootstrap resamples:')==2,'corruption validation: '+name)
print(json.dumps(dict(ShippedCompilerChanged=True,FullLanguageAcceptance=False,Evidence=result),ensure_ascii=False,indent=2))
