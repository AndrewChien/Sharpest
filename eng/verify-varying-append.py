"""Verify the varying-fragment archive, independent batches and unchanged compiler."""
import argparse
import base64
import hashlib
import json
from pathlib import Path
import runpy
import re
import struct
import tempfile
import zipfile


def require(condition,message):
    if not condition:raise ValueError(message)


def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def extract(path,directory):
    with zipfile.ZipFile(path) as archive:
        for name in archive.namelist():require(not Path(name).is_absolute() and '..' not in Path(name).parts,'unsafe zip member')
        archive.extractall(directory)


parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path);parser.add_argument('--worktree',type=Path)
args=parser.parse_args();root=args.directory.resolve()
seal=json.loads((root/'archive.json').read_text())['SHA256']
require(set(seal)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},'archive coverage')
for name,value in seal.items():require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/name)==value,'archive: '+name)
if args.worktree:
    for name in seal:
        if name.startswith('sources/'):
            require((root/name).read_bytes()==(args.worktree/name.removeprefix('sources/')).read_bytes(),'worktree document: '+name)
api=runpy.run_path(str(root/'primary/verify.py'))
result=api['analyze'](root/'primary',args.worktree)
baseline=api['read'](root/'primary/baselines/current.json')['SHA256']
diagnostic=api['read'](root/'diagnostics/lengths.json')
for name,value in diagnostic['Files'].items():
    require(value==baseline[name] and sha(root/'diagnostics/prior-lengths'/name)==value,'diagnostic original: '+name)
for loop in diagnostic['Loops']:
    lines=(root/'diagnostics/prior-lengths'/loop['File']).read_text(encoding='utf-8-sig').splitlines()
    actual=[]
    for line in lines:
        match=re.match(r'\s*([0-9A-F]{16}):',line)
        if match and loop['Start']<=int(match[1],16)<=loop['End']:actual.append(line)
    require(actual==loop['Lines'] and len(actual)==loop['InstructionLines'],'diagnostic loop excerpt')
earlier={}
for label in ('initial','marker-failed','prepare-failed'):
    with tempfile.TemporaryDirectory(prefix='Sharpest varying append history ') as temporary:
        directory=Path(temporary);extract(root/f'validation/{label}.zip',directory)
        if label=='initial':
            frozen=runpy.run_path(str(directory/'verify.py'));earlier[label]=frozen['analyze'](directory)
        elif label=='marker-failed':
            frozen=runpy.run_path(str(directory/'sources/eng/analyze-varying-append.py'));prepared=frozen['analyze'](directory,prepared=True)
            order=frozen['read'](directory/'sampling/order.json');expected=[];identities=set();total=0
            for i in range(7):
                sequence=[frozen['IMPLS'][(i+s)%4] for s in range(4)]
                if i%2:sequence.reverse()
                expected += [dict(ProcessIndex=i,Implementation=name) for name in sequence]
            require(order==expected,'historical runtime order')
            for item in order:
                name,index=item['Implementation'],item['ProcessIndex'];data=frozen['read'](directory/f'sampling/{index}-{name}.json.gz')
                require((data['Mode'],data['Implementation'],data['ProcessIndex'],data['PrimaryBaseline'],data['FullAcceptance'])==('costs',name,index,'Rust',False),'historical identity')
                identity=data['PID'],data['ProcessStartUtc'];require(identity not in identities,'historical duplicate process');identities.add(identity)
                require(data['BinarySHA256']==sha(directory/f'native/{name}/O2/render.dll') and data['HostSHA256']==sha(directory/'host/current/VaryingAppendBench.dll') and
                        data['CompilerSHA256']==sha(directory/'host/current/Sharpest.Compiler.dll') and data['WarmupsPerCase']==10 and data['SamplesPerCase']==15,'historical protocol')
                pending={(*case,s) for case in frozen['CASES'] for s in range(15)}
                for row in data['Rows']:
                    case=row['Count'],row['Profile'];key=(*case,row['Index']);require(key in pending,'historical sample coverage');pending.remove(key)
                    calls=128 if case[0]==257 else 8;raw=base64.b64decode(row['OutputsLittleEndianBase64'],validate=True)
                    require(row['Calls']==calls and len(raw)==calls*4 and all(v[0]==frozen['oracle'](*case) for v in struct.iter_unpack('<i',raw)),'historical timed output')
                    require(row['ElapsedTicks']>0 and row['ManagedAllocatedBytes']>=0 and len(row['ManagedCollections'])==3 and all(v>=0 for v in row['ManagedCollections']),'historical counters');total+=calls
                require(not pending,'historical missing sample')
            require('Backend marker coverage mismatch.' in (directory/'measure-failed.log').read_text(encoding='utf-8-sig'),'historical backend failure')
            earlier[label]=dict(Prepared=prepared,VerifiedTimedOutputs=total,CompletedBackendTiming=False)
        else:
            require('ValueError: current compiler assembly' in (directory/'prepare-failed.log').read_text(encoding='utf-8-sig'),'historical preparation failure')
            require(not any((directory/'sampling').glob('*.gz')),'unexpected rejected preparation timing')
            earlier[label]=dict(TimingPerformed=False,RejectedReason='Current compiler assembly fingerprint mismatch')
for batch,count in (('final',45),('initial',44)):
    for mode in ('plain','optimized'):
        log=(root/f'validation/{batch}-corruption-{mode}.log').read_text(encoding='utf-8-sig')
        require(f'Passed {count} corruption checks and restored runtime/backend evidence.' in log and
                log.count('Verified 823543 ordered bootstrap resamples:')==2,'corruption validation: '+batch+'/'+mode)
print(json.dumps(dict(CompilerChanged=False,FullLanguageAcceptance=False,FinalBatch=result,SeparateHistoricalBatches=earlier),ensure_ascii=False,indent=2))
