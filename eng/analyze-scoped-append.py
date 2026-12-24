"""Replay function-scoped dynamic append evidence using the unchanged paired protocol."""
import argparse
import gzip
from functools import lru_cache
import json
from pathlib import Path
import runpy

SCOPE='Compile-time append copy selection with late loop cleanup only in functions retaining dynamic-append metadata; fixed DLL byte-identical to Current. Separate Rust comparisons; no new process-memory claim.'


@lru_cache(None)
def implementation(root):
    frozen=root/'sources/eng/analyze-bounded-copy.py'
    return runpy.run_path(str(frozen if frozen.exists() else Path(__file__).with_name('analyze-bounded-copy.py')))


def require(condition,message):
    if not condition:raise ValueError(message)


def read(path):
    raw=path.read_bytes()
    return json.loads(gzip.decompress(raw) if path.suffix=='.gz' else raw.decode('utf-8-sig'))


def analyze(root,worktree=None,prepared=False):
    api=implementation(root)
    origin=api['read'](root/'origin.json')
    require({'tests/Sharpest.Compiler.Tests/DynamicAppendLoopTests.cs','eng/measure-scoped-append.ps1',
             'eng/analyze-scoped-append.py'}<=origin['SourcesSHA256'].keys(),'scoped source coverage')
    require((root/'fixed/native/Candidate/O2/append.dll').read_bytes()==
            (root/'fixed/native/Current/append.dll').read_bytes(),'fixed DLL changed')
    return api['analyze'](root,worktree,prepared,scope=SCOPE,full_regression=5619,focused_regression=127)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',type=Path);parser.add_argument('--save',action='store_true');parser.add_argument('--prepared',action='store_true')
    args=parser.parse_args();root=args.directory.resolve();require(not(args.prepared and args.save),'cannot seal partial evidence')
    result=analyze(root,args.worktree.resolve() if args.worktree else None,args.prepared)
    if args.save:
        require(not (root/'archive.json').exists(),'archive already sealed')
        (root/'analysis.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
        sha=implementation(root)['sha']
        (root/'archive.json').write_text(json.dumps(dict(SHA256={p.relative_to(root).as_posix():sha(p) for p in sorted(root.rglob('*')) if p.is_file()}),indent=2)+'\n',encoding='utf-8')
    print(json.dumps(result,ensure_ascii=False,indent=2))
