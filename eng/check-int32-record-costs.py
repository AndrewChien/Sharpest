"""Replay record cost evidence, preserve GC observations and reject damaged inputs/results."""
import argparse
import base64
import gzip
import itertools
import json
import math
from pathlib import Path
import runpy
import statistics
import struct

API=runpy.run_path(str(Path(__file__).with_name('analyze-int32-record-costs.py')))


def verify(root,worktree=False,overlay=None):
    result=API['analyze'](root,overlay=overlay,worktree=worktree)
    saved=json.loads(overlay['analysis.json']) if overlay and 'analysis.json' in overlay else json.loads((root/'analysis.json').read_text(encoding='utf-8-sig'))
    API['require'](result==saved,'saved analysis differs')
    return result


def check(root,worktree=False):
    original=verify(root,worktree)
    logs=[math.log(v) for v in (.87,.93,.97,1.01,1.05,1.12,1.18)]
    ordered=sorted(math.exp(sum(logs[i] for i in draw)/7) for draw in itertools.product(range(7),repeat=7))
    reference=dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
        BonferroniOneSided95Lower=ordered[math.floor(.05/20*len(ordered))],
        BonferroniOneSided95Upper=ordered[math.ceil((1-.05/20)*len(ordered))-1])
    API['require'](all(math.isclose(v,reference[k],rel_tol=1e-12) for k,v in API['BOUNDS'](logs,20).items()),'bootstrap disagrees with ordered enumeration')
    rejected=[]
    def reject(label,name,change):
        data=json.loads(gzip.decompress((root/name).read_bytes()) if name.endswith('.gz') else (root/name).read_text(encoding='utf-8-sig'))
        change(data);raw=json.dumps(data).encode()
        if name.endswith('.gz'): raw=gzip.compress(raw,mtime=0)
        try: verify(root,overlay={name:raw})
        except (ValueError,KeyError,TypeError): rejected.append(label)
        else: raise ValueError('damaged evidence accepted: '+label)
    timing='process-sampling/0-Sharpest.json.gz'
    def wrong_outputs(data):
        row=data['Samples'][0];raw=bytearray(base64.b64decode(row['OutputsLittleEndianBase64']))
        a,b=struct.unpack_from('<ii',raw);struct.pack_into('<ii',raw,0,a+1,b-1)
        row['OutputsLittleEndianBase64']=base64.b64encode(raw).decode()
    reject('equal-sum output errors',timing,wrong_outputs)
    reject('missing batch',timing,lambda d:d['Samples'].pop())
    reject('duplicate batch',timing,lambda d:d['Samples'].append(d['Samples'][0]))
    reject('wrong input',timing,lambda d:d['Samples'][0].update(Name='unknown'))
    reject('wrong calls',timing,lambda d:d['Samples'][0].update(Calls=3))
    reject('zero ticks',timing,lambda d:d['Samples'][0].update(ElapsedTicks=0))
    reject('invalid clock',timing,lambda d:d.update(StopwatchFrequency=0))
    reject('wrong warmups',timing,lambda d:d.update(WarmupsPerCase=0))
    reject('wrong runtime',timing,lambda d:d.update(HostRuntime='.NET 10.0.14'))
    reject('wrong host',timing,lambda d:d.update(HostSHA256='0'*64))
    reject('wrong DLL',timing,lambda d:d.update(BinarySHA256='0'*64))
    reject('negative allocations',timing,lambda d:d['Samples'][0].update(ManagedAllocatedBytes=-1))
    reject('negative GC count',timing,lambda d:d['Samples'][0].update(ManagedCollections=[-1,0,0]))
    reject('changed runtime policy',timing,lambda d:d['RuntimeOverrides'].update(DOTNET_TieredCompilation='1'))
    reject('overlapping workers',timing,lambda d:d.update(CompletedAt='2099-01-01T00:00:00+00:00'))
    reject('reversed process order','process-sampling/order.json',lambda d:d.reverse())
    reject('wrong primary baseline','provenance.json',lambda d:d.update(PrimaryBaseline='NET'))
    reject('wrong saved statistic','analysis.json',lambda d:d['GeometricMean'].update(GeometricMeanPairedProcessRatio=.1))
    reject('wrong family','provenance.json',lambda d:d.update(ComparisonFamily=1))
    reject('wrong parent','provenance.json',lambda d:d.update(ParentArchiveSHA256='0'*64))
    reject('missing provenance','provenance.json',lambda d:d['SHA256'].clear())
    reject('wrong command DLL','provenance.json',lambda d:next(c for c in d['Commands'] if c['Log']=='tools/costs-0-Sharpest.txt')['Arguments'].__setitem__(3,'wrong.dll'))
    reject('missing heap input','heap/release-Rust.json.gz',lambda d:d['Rows'].pop())
    reject('inactive heap hooks','heap/release-Rust.json.gz',lambda d:d['Rows'][0]['Result']['Calibration'].update(Allocations=0))
    reject('unreported parser allocation','heap/release-Rust.json.gz',lambda d:d['Rows'][0]['Result']['Heap'].update(Allocations=1))
    reject('incorrect import-only claim','heap/release-Sharpest.json.gz',lambda d:d['Rows'][0]['Result'].update(ImportedAllocatorSlots=1))
    reject('wrong heap output','heap/dev-Rust.json.gz',lambda d:d['Rows'][0]['Result'].update(Values=[0,0,0,0]))
    reject('wrong memory output','memory/0-Rust.json.gz',lambda d:d['Observation'].update(Values=[0,0,0,0]))
    reject('missing memory stage','memory/0-Rust.json.gz',lambda d:d['Observation']['Snapshots'].pop())
    reject('impossible memory peak','memory/0-Rust.json.gz',lambda d:d['Observation']['Snapshots'][0].update(PeakPrivateCommit=0))
    for name in ('sources/benchmarks/int32-records/cost-host/Program.cs','native/release/sharpest.dll','inputs/mixed-8.tsv.gz'):
        try: verify(root,overlay={name:b'changed'})
        except ValueError: rejected.append('changed bytes: '+name)
        else: raise ValueError('changed bytes accepted: '+name)
    name='inputs/mixed-8.tsv.gz';changed_input=gzip.compress(b'changed\t1\n',mtime=0)
    origin=json.loads((root/'provenance.json').read_text());origin['SHA256'][name]=API['sha'](changed_input)
    try: verify(root,overlay={name:changed_input,'provenance.json':json.dumps(origin).encode()})
    except ValueError: rejected.append('changed input with recomputed fingerprint')
    else: raise ValueError('changed input accepted with recomputed fingerprint')
    worker=json.loads(gzip.decompress((root/timing).read_bytes()))
    worker['Samples'][0]['ManagedAllocatedBytes']+=17;worker['Samples'][0]['ManagedCollections'][2]+=1
    changed=API['analyze'](root,overlay={timing:gzip.compress(json.dumps(worker).encode(),mtime=0)})
    API['require'](changed['ManagedAllocatedBytesDuringTimedCalls']==original['ManagedAllocatedBytesDuringTimedCalls']+17 and
        changed['ManagedCollectionsDuringTimedCalls'][2]==original['ManagedCollectionsDuringTimedCalls'][2]+1,'positive GC record discarded')
    return dict(RejectedDamagedCases=rejected,IndependentOrderedResamples=len(ordered),PositiveGCRecordRetained=True,
                CheckedScalarOutputs=original['CheckedScalarOutputs'])


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',action='store_true');parser.add_argument('--save',action='store_true')
    args=parser.parse_args()
    if (args.directory/'archive.json').is_file():
        frozen=json.loads((args.directory/'archive.json').read_text(encoding='utf-8-sig'))
        API['require'](set(frozen)=={p.relative_to(args.directory).as_posix() for p in args.directory.rglob('*') if p.is_file()}-{'archive.json'},'incomplete archive')
        API['require'](all(API['sha']((args.directory/name).read_bytes())==value for name,value in frozen.items()),'archive bytes changed')
    result=check(args.directory,args.worktree)
    if args.save:
        with (args.directory/'verification/check.json').open('x',encoding='utf-8') as file:json.dump(result,file,indent=2)
    print(json.dumps(result,indent=2))
