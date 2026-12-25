"""Replay paired measurements and reject altered outputs, addresses, CPU data and policy."""
import argparse
import gzip
import itertools
import json
import math
from pathlib import Path
import runpy
import statistics
import struct

API=runpy.run_path(str(Path(__file__).with_name('analyze-record-pairs.py')))


def verify(root,worktree=False,overlay=None):
    result=API['analyze'](root,worktree,overlay)
    data=overlay['analysis.json'] if overlay and 'analysis.json' in overlay else (root/'analysis.json').read_bytes()
    API['require'](result==json.loads(data),'saved paired analysis differs')
    return result


def reheader(raw,change):
    length=struct.unpack_from('<I',raw,8)[0];header=json.loads(raw[12:12+length]);change(header)
    encoded=json.dumps(header).encode();return raw[:8]+struct.pack('<I',len(encoded))+encoded+raw[12+length:]


def check(root,worktree=False):
    original=verify(root,worktree);rejected=[]
    logs=[math.log(v) for v in (.87,.93,.97,1.01,1.05,1.12,1.18)]
    ordered=sorted(math.exp(sum(logs[i] for i in draw)/7) for draw in itertools.product(range(7),repeat=7))
    reference=dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
        BonferroniOneSided95Lower=ordered[math.floor(.05/60*len(ordered))],
        BonferroniOneSided95Upper=ordered[math.ceil((1-.05/60)*len(ordered))-1])
    API['require'](all(math.isclose(v,reference[k],rel_tol=1e-12) for k,v in API['BOUNDS'](logs,60).items()),'paired bootstrap differs from ordered enumeration')
    def reject(label,name,data):
        try:verify(root,overlay={name:data})
        except (ValueError,KeyError,TypeError,struct.error,OverflowError,OSError):rejected.append(label)
        else:raise ValueError('damaged paired evidence accepted: '+label)
    worker='workers/0-DotNet.bin.gz';raw=gzip.decompress((root/worker).read_bytes());at=12+struct.unpack_from('<I',raw,8)[0]
    def row_change(label,index,value):
        fields=list(API['ROW'].unpack_from(raw,at));fields[index]=value
        reject(label,worker,gzip.compress(raw[:at]+API['ROW'].pack(*fields)+raw[at+API['ROW'].size:],mtime=0))
    for label,index,value in (('wrong case',0,999),('wrong sample order',1,999),('wrong mode',2,2),('wrong implementation',3,999),
        ('zero duration',4,0),('negative thread CPU',5,-1),('negative process CPU',6,-1),('invalid CPU number',7,99999),
        ('negative managed allocation',9,-1),('negative GC count',10,-1),('wrong scalar count',13,1)):
        row_change(label,index,value)
    altered=bytearray(raw);pos=at+API['ROW'].size;a,b=struct.unpack_from('<ii',altered,pos);struct.pack_into('<ii',altered,pos,a+1,b-1)
    reject('equal-sum output errors',worker,gzip.compress(altered,mtime=0))
    reject('truncated worker',worker,gzip.compress(raw[:-20],mtime=0))
    reject('trailing worker bytes',worker,gzip.compress(raw+b'extra',mtime=0))
    for label,change in (
        ('wrong carrier',lambda h:h.update(Carrier='Native')),
        ('wrong PID',lambda h:h.update(PID=0)),('wrong process creation',lambda h:h.update(ProcessCreationFileTime=0)),
        ('wrong clock',lambda h:h.update(Frequency=0)),('wrong warmups',lambda h:h.update(Warmups=0)),
        ('wrong CLR',lambda h:h.update(Runtime='.NET 0.0')),
        ('wrong runtime policy',lambda h:h['RuntimeOverrides'].update(DOTNET_TieredCompilation='1')),
        ('wrong loaded module',lambda h:h['Modules'][0].update(Path='wrong.dll')),
        ('wrong actual export',lambda h:h['Modules'][0].update(Export=h['Modules'][0]['Export']+1)),
        ('invalid module base',lambda h:h['Modules'][0].update(Base=1)),
        ('missing loop entry',lambda h:h['Loops'].pop()),('zero loop entry',lambda h:h['Loops'][0].update(Entry=0))):
        reject(label,worker,gzip.compress(reheader(raw,change),mtime=0))
    def reject_json(label,name,change):
        data=json.loads((root/name).read_text());change(data);reject(label,name,json.dumps(data).encode())
    reject_json('wrong comparison family','provenance.json',lambda d:d.update(ComparisonFamily=1))
    reject_json('wrong parent','provenance.json',lambda d:d.update(ParentArchiveSHA256='0'*64))
    reject_json('missing fingerprints','provenance.json',lambda d:d['SHA256'].clear())
    reject_json('wrong primary mode','provenance.json',lambda d:d.update(PrimaryMode='delegate'))
    reject_json('reversed carrier order','order.json',lambda d:d.reverse())
    reject_json('changed input descriptor','cases.json',lambda d:d[0].update(Calls=1))
    reject_json('wrong saved ratio','analysis.json',lambda d:d['ByMode']['native']['NonemptyGeometricMean'].update(GeometricMeanPairedProcessRatio=.1))
    for name in ('native/sharpest.dll','native-host/paired.exe','dotnet/Host.dll','sources/benchmarks/int32-records/paired-host/main.rs','inputs.bin.gz'):
        reject('changed bytes: '+name,name,b'changed')
    fields=list(API['ROW'].unpack_from(raw,at));fields[9]+=17;fields[12]+=1
    changed=API['analyze'](root,overlay={worker:gzip.compress(raw[:at]+API['ROW'].pack(*fields)+raw[at+API['ROW'].size:],mtime=0)})
    API['require'](changed['ManagedAllocatedBytes']==original['ManagedAllocatedBytes']+17 and
        changed['ManagedCollections'][2]==original['ManagedCollections'][2]+1,'positive GC record lost')
    fields=list(API['ROW'].unpack_from(raw,at));fields[5]=0;fields[6]=0
    changed=API['analyze'](root,overlay={worker:gzip.compress(raw[:at]+API['ROW'].pack(*fields)+raw[at+API['ROW'].size:],mtime=0)})
    API['require'](changed['CheckedScalarOutputs']==original['CheckedScalarOutputs'],'quantized zero CPU sample lost')
    return dict(RejectedDamagedCases=rejected,PositiveGCRecordRetained=True,ZeroCPURecordRetained=True,
        IndependentOrderedResamples=len(ordered),CheckedScalarOutputs=original['CheckedScalarOutputs'])


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path);p.add_argument('--worktree',action='store_true');p.add_argument('--save',action='store_true')
    args=p.parse_args()
    if (args.directory/'archive.json').is_file():
        manifest=json.loads((args.directory/'archive.json').read_text())
        API['require'](set(manifest)=={f.relative_to(args.directory).as_posix() for f in args.directory.rglob('*') if f.is_file()}-{'archive.json'},'incomplete paired archive')
        API['require'](all(API['sha']((args.directory/name).read_bytes())==value for name,value in manifest.items()),'paired archive changed')
    result=check(args.directory,args.worktree)
    if args.save:
        with (args.directory/'verification/check.json').open('x',encoding='utf-8') as file:json.dump(result,file,indent=2)
    print(json.dumps(result,indent=2))
