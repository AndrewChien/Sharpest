"""Check saved single-pass costs, corruption rejection, positive GC and exact statistics."""
import argparse
import gzip
import itertools
import json
import math
from pathlib import Path
import runpy
import statistics
import struct

API=runpy.run_path(str(Path(__file__).with_name('analyze-single-pass-costs.py')))
require=API['require'];ROW=API['ROW']


def verify(root,worktree=False,overlay=None):
    result=API['analyze'](root,worktree,overlay)
    saved=overlay['analysis.json'] if overlay and 'analysis.json' in overlay else (root/'analysis.json').read_bytes()
    require(result==json.loads(saved),'saved analysis differs')
    return result


def check(root,worktree=False):
    original=verify(root,worktree);rejected=[]
    logs=[math.log(v) for v in (.87,.93,.97,1.01,1.05,1.12,1.18)]
    ordered=sorted(math.exp(sum(logs[i] for i in draw)/7) for draw in itertools.product(range(7),repeat=7))
    reference=dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
        BonferroniOneSided95Lower=ordered[math.floor(.05/120*len(ordered))],
        BonferroniOneSided95Upper=ordered[math.ceil((1-.05/120)*len(ordered))-1])
    require(all(math.isclose(v,reference[k],rel_tol=1e-12) for k,v in API['BOUNDS'](logs,120).items()),'bootstrap differs from independent ordered enumeration')
    def reject(label,name,data):
        try:verify(root,overlay={name:data})
        except (ValueError,KeyError,TypeError,IndexError,struct.error,OverflowError,OSError):rejected.append(label)
        else:raise ValueError('damaged evidence accepted: '+label)
    def change(label,name,action):
        value=json.loads((root/name).read_text(encoding='utf-8-sig'));action(value);reject(label,name,json.dumps(value).encode())
    worker='workers/0-once-DotNet.bin.gz';raw=gzip.decompress((root/worker).read_bytes());at=12+struct.unpack_from('<I',raw,8)[0]
    def row_change(label,index,value):
        fields=list(ROW.unpack_from(raw,at));fields[index]=value
        reject(label,worker,gzip.compress(raw[:at]+ROW.pack(*fields)+raw[at+ROW.size:],mtime=0))
    for label,index,value in (('wrong case',0,999),('wrong sample order',1,999),('wrong mode',2,2),('wrong implementation',3,999),
        ('zero duration',4,0),('negative thread CPU',5,-1),('negative process CPU',6,-1),('invalid CPU number',7,99999),
        ('negative allocation',9,-1),('negative GC',10,-1),('wrong output count',13,1)):
        row_change(label,index,value)
    changed=bytearray(raw);pos=at+ROW.size;a,b=struct.unpack_from('<ii',changed,pos);struct.pack_into('<ii',changed,pos,a+1,b-1)
    reject('equal-sum output corruption',worker,gzip.compress(changed,mtime=0))
    reject('truncated worker',worker,gzip.compress(raw[:-20],mtime=0))
    reject('trailing worker bytes',worker,gzip.compress(raw+b'extra',mtime=0))
    for label,action in (
        ('wrong interface',lambda h:h.update(Interface='legacy')),('wrong PID',lambda h:h.update(PID=0)),
        ('wrong creation',lambda h:h.update(ProcessCreationFileTime=0)),('wrong clock',lambda h:h.update(Frequency=0)),
        ('wrong CLR',lambda h:h.update(Runtime='.NET 0.0')),('wrong runtime policy',lambda h:h['RuntimeOverrides'].update(DOTNET_TieredCompilation='1')),
        ('wrong export',lambda h:h['Modules'][0].update(Export=h['Modules'][0]['Export']+1)),
        ('wrong loaded path',lambda h:h['Modules'][0].update(Path='wrong.dll')),('missing loop',lambda h:h['Loops'].pop())):
        length=struct.unpack_from('<I',raw,8)[0];header=json.loads(raw[12:12+length]);action(header);encoded=json.dumps(header).encode()
        reject(label,worker,gzip.compress(raw[:8]+struct.pack('<I',len(encoded))+encoded+raw[12+length:],mtime=0))
    for key,value in [('PrimaryInterface','legacy'),('RustComparisonFamily',1),('ProtocolComparisonFamily',1),('ParentArchiveSHA256','0'*64)]:
        change('wrong '+key,'provenance.json',lambda d,k=key,v=value:d.update({k:v}))
    change('missing fingerprints','provenance.json',lambda d:d['SHA256'].clear())
    change('wrong timing order','order.json',lambda d:d.reverse())
    change('wrong memory order','memory/order.json',lambda d:d.reverse())
    change('wrong saved ratio','analysis.json',lambda d:d['ByInterfaceAndMode']['once-native']['NonemptyGeometricMean'].update(GeometricMeanPairedProcessRatio=.1))
    memory='memory/0-Sharpest.json'
    for label,action in (
        ('changed memory input',lambda d:d.update(InputUnchanged=False)),('wrong memory output',lambda d:d.update(Values=[0,0,0,0])),
        ('wrong memory export',lambda d:d.update(Export=d['Export']+1)),('missing memory stage',lambda d:d['Snapshots'].pop()),
        ('negative memory',lambda d:d['Snapshots'][0].update(PrivateBytes=-1)),('invalid peak',lambda d:d['Snapshots'][-1].update(PeakWorkingSet=0))):
        change(label,memory,action)
    for name in ('native/sharpest.dll','native-host/paired.exe','dotnet/Host.dll','sources/benchmarks/int32-records/paired-host/main.rs','inputs.bin.gz'):
        reject('changed '+name,name,b'changed')
    fields=list(ROW.unpack_from(raw,at));fields[9]+=17;fields[12]+=1
    result=API['analyze'](root,overlay={worker:gzip.compress(raw[:at]+ROW.pack(*fields)+raw[at+ROW.size:],mtime=0)})
    require(result['ManagedAllocatedBytes']==original['ManagedAllocatedBytes']+17 and result['ManagedCollections'][2]==original['ManagedCollections'][2]+1,'positive GC record lost')
    fields=list(ROW.unpack_from(raw,at));fields[5]=fields[6]=0
    result=API['analyze'](root,overlay={worker:gzip.compress(raw[:at]+ROW.pack(*fields)+raw[at+ROW.size:],mtime=0)})
    require(result['CheckedScalarOutputs']==original['CheckedScalarOutputs'],'quantized zero CPU sample lost')
    return dict(RejectedDamagedCases=rejected,PositiveGCRecordRetained=True,ZeroCPURecordRetained=True,
        IndependentOrderedResamples=len(ordered),CheckedScalarOutputs=original['CheckedScalarOutputs'])


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path);p.add_argument('--worktree',action='store_true');p.add_argument('--save',action='store_true')
    args=p.parse_args()
    if (args.directory/'archive.json').is_file():
        manifest=json.loads((args.directory/'archive.json').read_text(encoding='utf-8'))
        require(set(manifest)=={f.relative_to(args.directory).as_posix() for f in args.directory.rglob('*') if f.is_file()}-{'archive.json'},'incomplete archive')
        require(all(API['sha']((args.directory/n).read_bytes())==v for n,v in manifest.items()),'archive changed')
    result=check(args.directory,args.worktree)
    if args.save:
        with (args.directory/'verification/check.json').open('x',encoding='utf-8') as file:json.dump(result,file,indent=2)
    print(json.dumps(result,indent=2))
