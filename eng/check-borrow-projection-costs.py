"""Recompute projected-restoration evidence and reject damaged records."""
import argparse
import base64
import gzip
import itertools
import json
import math
from pathlib import Path
import runpy
import shutil
import statistics
import struct
import tempfile

api=runpy.run_path(str(Path(__file__).with_name('analyze-borrow-projection-costs.py')))
analyze,require,read=map(api.get,('analyze','require','read'))


def verify(root):
    result=analyze(root)
    require(result==read(root/'analysis.json'),'saved analysis differs')
    return result


def check(root):
    result=verify(root)
    bounds=runpy.run_path(str(root/'sources/eng/analyze-variant-pattern-costs.py'))['exact_bounds']
    logs=[math.log(v) for v in (.87,.93,.97,1.01,1.05,1.12,1.18)]
    direct=sorted(math.exp(sum(logs[i] for i in draw)/7) for draw in itertools.product(range(7),repeat=7))
    expected=dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
        BonferroniOneSided95Lower=direct[math.floor(.05/10*len(direct))],
        BonferroniOneSided95Upper=direct[math.ceil((1-.05/10)*len(direct))-1])
    require(all(math.isclose(v,expected[k],rel_tol=1e-12) for k,v in bounds(logs,10).items()),'wrong weighted bootstrap')
    rejected=[]
    with tempfile.TemporaryDirectory(prefix='sharpest projection costs ') as temporary:
        trial=Path(temporary)/'batch';shutil.copytree(root,trial)
        origin=read(trial/'provenance.json')
        origin['PrimaryArchive']=str((root/origin['PrimaryArchive']).resolve())
        (trial/'provenance.json').write_text(json.dumps(origin),encoding='utf-8')

        def mutate(label,relative,change):
            path=trial/relative;old=path.read_bytes();compressed=relative.endswith('.gz')
            data=json.loads(gzip.decompress(old) if compressed else old.decode('utf-8-sig'))
            change(data);raw=json.dumps(data).encode('utf-8')
            path.write_bytes(gzip.compress(raw) if compressed else raw)
            try: verify(trial)
            except (ValueError,KeyError,TypeError,OSError): rejected.append(label)
            else: raise ValueError('corruption accepted: '+label)
            finally: path.write_bytes(old)

        timing='process-sampling/0-Sharpest.json.gz'
        mutate('missing-sample',timing,lambda d:d['Samples'].pop())
        mutate('duplicate-sample',timing,lambda d:d['Samples'].append(d['Samples'][0]))
        for field,value in (('ElapsedTicks',0),('Calls',1),('Seed',8),('ManagedAllocatedBytes',-1),('ManagedCollections',[0,-1,0])):
            mutate('timing-'+field,timing,lambda d,k=field,v=value:d['Samples'][0].__setitem__(k,v))
        def wrong_outputs(data):
            row=data['Samples'][0];raw=bytearray(base64.b64decode(row['OutputsLittleEndianBase64']))
            a,b=struct.unpack_from('<ii',raw);struct.pack_into('<ii',raw,0,a+1,b-1)
            row['OutputsLittleEndianBase64']=base64.b64encode(raw).decode()
        mutate('equal-sum-wrong-outputs',timing,wrong_outputs)
        for field,value in (('StopwatchFrequency',0),('HostSHA256','0'*64),('BinarySHA256','0'*64),
                            ('TieredCompilation','1'),('TieredPGO','1'),('ServerGC',True),
                            ('ProcessIndex',1),('HostRuntime','other'),('WarmupsPerCase',0),('SamplesPerCase',14),
                            ('CompletedAt','2000-01-01T00:00:00+00:00')):
            mutate('worker-'+field,timing,lambda d,k=field,v=value:d.__setitem__(k,v))
        pid=json.loads(gzip.decompress((trial/timing).read_bytes()))['PID']
        mutate('duplicate-pid','process-sampling/0-Rust.json.gz',lambda d:d.__setitem__('PID',pid))
        mutate('wrong-csharp','check/dev-Sharpest.json.gz',lambda d:d['Rows'][0].__setitem__('CSharpActual',-1))
        mutate('missing-boundary','check/release-Rust.json.gz',lambda d:d['Rows'].pop())
        mutate('wrong-heap','heap/Sharpest.json.gz',lambda d:d['Rows'][0]['Heap'].__setitem__('Allocations',0))
        mutate('wrong-heap-peak','heap/Rust.json.gz',lambda d:d['Rows'][0]['Heap'].__setitem__('PeakLiveRequestedBytes',0))
        mutate('missing-heap','heap/Rust.json.gz',lambda d:d['Rows'].pop())
        for field,value in (('PrimaryBaseline','DotNetJIT'),('FullAcceptance',True),('CompilerChanged',True),('ParentArchiveSHA256','0'*64)):
            mutate('scope-'+field,'provenance.json',lambda d,k=field,v=value:d.__setitem__(k,v))
        mutate('incomplete-fingerprints','provenance.json',lambda d:d['SHA256'].pop(next(iter(d['SHA256']))))
        mutate('wrong-statistics','analysis.json',lambda d:d.__setitem__('CheckedTimedOutputs',0))
        mutate('wrong-order','process-sampling/order.json',lambda d:d.reverse())
        path=trial/timing;old=path.read_bytes();data=json.loads(gzip.decompress(old))
        data['Samples'][0]['ManagedAllocatedBytes']+=123
        data['Samples'][0]['ManagedCollections']=[1,2,3]
        path.write_bytes(gzip.compress(json.dumps(data).encode('utf-8')))
        retained=analyze(trial)['ManagedCountersDuringTimedCalls']['Sharpest']
        original=result['ManagedCountersDuringTimedCalls']['Sharpest']
        require(retained['ManagedAllocatedBytes']==original['ManagedAllocatedBytes']+123 and
                retained['ManagedCollections']==[a+b for a,b in zip(original['ManagedCollections'],(1,2,3))],
                'positive GC counters were dropped')
        path.write_bytes(old)
    require(verify(root)==result,'original records changed')
    return dict(RejectedMutations=rejected,PositiveGCCountersRetained=True,OrderedBootstrapResamples=len(direct),
                CheckedTimedOutputs=result['CheckedTimedOutputs'],ParentTests=result['ParentTests'])


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    args=parser.parse_args();print(json.dumps(check(args.directory.resolve()),indent=2))
