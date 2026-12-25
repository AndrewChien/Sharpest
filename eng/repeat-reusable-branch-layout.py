"""Repeat only runtime observations after a declared background gate failure."""
import argparse
from datetime import datetime, timezone
import gzip
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()

def mutable(name):
    return (name in ['archive.json','commands.json','provenance.json','ready.json','report.md',
            'tools/before.json','tools/after.json','verification/result.json','verification/ordered-bootstrap.json',
            'verification/ordinary.json','verification/optimized.json'] or
        name.startswith(('timing/','heap/')) or name.startswith('regression/worker-'))

def verify_inheritance(first,root):
    first=first.resolve();root=root.resolve()
    meta=json.loads((root/'repetition.json').read_text(encoding='utf-8-sig'))
    if meta['FirstManifestSHA256']!=sha(first/'archive.json') or meta['FreshFullGateReexecuted'] is not False or meta['Reason']!='predeclared background identity/CPU gate failed':raise ValueError('replication scope differs')
    source=json.loads((first/'archive.json').read_text(encoding='utf-8-sig'))['Files']
    expected={n:v for n,v in source.items() if not mutable(n)}
    if meta['InheritedFiles']!=expected:raise ValueError('inherited file set differs')
    for n,v in expected.items():
        if sha(root/n)!=v:raise ValueError('changed inherited file: '+n)
    for n in ['tools/before.json','tools/after.json']:
        if json.loads((root/n).read_text(encoding='utf-8-sig'))!=[]:raise ValueError('replication requires empty tool snapshots')
    if sha(root/'protocol/repeat-reusable-branch-layout.py')!=meta['ReplicationToolSHA256']:raise ValueError('replication tool differs')
    print(json.dumps(dict(SameRoundFreshGateInherited=True,FreshFullGateReexecuted=False,
        InheritedFiles=len(expected),EmptyToolSnapshots=True,FirstManifestSHA256=meta['FirstManifestSHA256']),indent=2))

def collect(first,root):
    first=first.resolve();root=root.resolve();origin=json.loads((first/'provenance.json').read_text(encoding='utf-8-sig'))
    result=json.loads((first/'verification/result.json').read_text(encoding='utf-8-sig'))
    if result['BackgroundToolsStable'] or result['ExploratoryDefaultRustThresholdPassed']:raise ValueError('replication requires declared failed background gate')
    files=json.loads((first/'archive.json').read_text(encoding='utf-8-sig'))['Files']
    for n,v in files.items():
        if sha(first/n)!=v:raise ValueError('first archive differs: '+n)
    root.mkdir(exist_ok=False)
    inherited={n:v for n,v in files.items() if not mutable(n)}
    for n in inherited:
        path=root/n;path.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(first/n,path)
    (root/'protocol').mkdir();shutil.copyfile(__file__,root/'protocol/repeat-reusable-branch-layout.py')
    meta=dict(Reason='predeclared background identity/CPU gate failed',FirstArchive=str(first),FirstManifestSHA256=sha(first/'archive.json'),
        FreshFullGateReexecuted=False,SameRoundFreshGateInherited=True,StrictEmptyToolSnapshots=True,
        InheritedFiles=inherited,ReplicationToolSHA256=sha(Path(__file__)))
    def save(n,value):
        path=root/n;path.parent.mkdir(parents=True,exist_ok=True);path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    save('repetition.json',meta)
    # Preserve the actual earlier build/gate command records. No compiler is rebuilt here.
    commands=[]
    for c in origin['Commands']:
        if c['Log']=='tools/before.json':break
        commands.append(c)
    def run(args,name):
        path=root/name;path.parent.mkdir(parents=True,exist_ok=True);args=list(map(str,args));start=datetime.now(timezone.utc).isoformat()
        with path.open('xb') as log:
            p=subprocess.Popen(args,stdout=log,stderr=subprocess.STDOUT);code=p.wait()
        commands.append(dict(Arguments=args,Log=name,PID=p.pid,ExitCode=code,StartedAt=start,CompletedAt=datetime.now(timezone.utc).isoformat()))
        save('commands.json',commands);print(name,code,flush=True)
        if code:raise ValueError('failed replication retained: '+name)
    run(['pwsh','-NoProfile','-File',root/'sources/eng/benchmark-tool-state.ps1'],'tools/before.json')
    if json.loads((root/'tools/before.json').read_text(encoding='utf-8-sig'))!=[]:raise ValueError('no new batch while any listed compiler tool exists')
    ready=json.loads((first/'ready.json').read_text(encoding='utf-8-sig'));ready.update(At=datetime.now(timezone.utc).isoformat(),FirstManifestSHA256=meta['FirstManifestSHA256'],StrictEmptyToolSnapshots=True)
    save('ready.json',ready)
    groups=json.loads((root/'plan.json').read_text(encoding='utf-8-sig'))['Groups']
    for group,paths in groups.items():
        for i in range(7):
            path=root/f'timing/{group}/{i}.bin'
            run([root/'host/paired-host.exe',*(root/'native'/p for p in paths),root/'inputs.bin',i,i%6,path],f'timing/{group}/{i}.log')
            path.with_suffix('.bin.gz').write_bytes(gzip.compress(path.read_bytes(),mtime=0));path.unlink()
    for i in range(7):run([sys.executable,'-X','utf8',root/'sources/eng/branch-layout-regression.py',root/'regression','--worker',i],f'regression/worker-{i}.log')
    run(['pwsh','-NoProfile','-File',root/'sources/eng/benchmark-tool-state.ps1'],'tools/after.json')
    for n,path in [('sharpest','release/sharpest.dll'),('rust','release/rust.dll'),('rust-aligned','rust-aligned/rust.dll'),('prior','prior.dll')]:
        run(['dotnet',root/'heap-host/Host.dll',root/'native'/path,root/'heap-inputs.bin'],f'heap/{n}.json')
    origin.update(RecordedDirectory=str(root),Commands=commands,TimingReplication=True,FreshFullGateReexecuted=False,
        FirstManifestSHA256=meta['FirstManifestSHA256'])
    save('provenance.json',origin)
    verify_inheritance(first,root)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('first',type=Path);parser.add_argument('directory',type=Path);parser.add_argument('--verify',action='store_true')
    args=parser.parse_args()
    if args.verify:verify_inheritance(args.first,args.directory)
    else:collect(args.first,args.directory)
