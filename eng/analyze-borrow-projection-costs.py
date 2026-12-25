"""Verify frozen projected-restoration timings, real heap calls and Rust primary ratios."""
import argparse
import base64
from datetime import datetime
from functools import cache
import gzip
import hashlib
import itertools
import json
import math
from pathlib import Path
import runpy
import statistics
import struct
import xml.etree.ElementTree as ET

EXPORTS=('fields','rebuild')
IMPLEMENTATIONS=('Sharpest','Rust','DotNetJIT')
COUNTS=(-1,0,1,2,31,257,4096,65536,262144)
SEEDS=(-2147483648,-17,0,7,2147483647)
CASES={(name,n):2048 if n==257 else 8 for name in EXPORTS for n in (257,65536)}


def require(condition,message):
    if not condition: raise ValueError(message)


def read(path): return json.loads(path.read_text(encoding='utf-8-sig'))
def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest().upper()


@cache
def oracle(name,n,seed):
    a,b,c,d=seed%65536,3,5,7
    for i in range(max(0,n)):
        if i%2==0:
            a=(17*a+i)%65536
            if name=='rebuild': b=(b+i+3)%65536
        else:
            c=(17*c+i)%65536
            if name=='rebuild': d=(d+i+3)%65536
    return a^b^c^d


def analyze(root):
    origin=read(root/'provenance.json')
    require(origin['PrimaryBaseline']=='Rust' and origin['SupplementaryBaseline']=='DotNetJIT' and
            origin['FullAcceptance'] is False and origin['CompilerChanged'] is False,'wrong scope')
    expected={p.relative_to(root).as_posix() for directory in ('sources','host','native')
              for p in (root/directory).rglob('*') if p.is_file()}
    require(set(origin['SHA256'])==expected,'incomplete fingerprints')
    for path,digest in origin['SHA256'].items(): require(sha(root/path)==digest,'wrong fingerprint: '+path)
    parent=(root/origin['PrimaryArchive']).resolve()
    require(sha(parent/'archive.json')==origin['ParentArchiveSHA256'],'wrong parent archive')
    archive=read(parent/'archive.json')
    for path in ('verification/result.json','verification/final/tested-inputs.json','verification/final/full-release.trx'):
        require(sha(parent/path)==archive[path],'changed parent gate')
    gate=read(parent/'verification/result.json')
    require(gate['GatePassed'] is True and gate['Counters']['total']==gate['Counters']['passed']=='6334' and
            gate['Counters']['failed']==gate['Counters']['notExecuted']=='0' and gate['NativeExamples']==26,'parent gate not passed')
    tree=ET.parse(parent/'verification/final/full-release.trx').getroot()
    rows=tree.findall('.//{*}UnitTestResult')
    require(len(rows)==6334 and all(row.get('outcome')=='Passed' for row in rows),'incomplete parent regression')
    inputs={row['Input']:row['SHA256'] for row in read(parent/'verification/final/tested-inputs.json')}
    required={p for p in inputs if p in ('Directory.Build.props','global.json') or
              p.startswith('src/') and p.endswith(('.cs','.csproj','packages.lock.json'))}
    matched={p.removeprefix('sources/'):digest for p,digest in origin['SHA256'].items()
             if p.removeprefix('sources/') in required}
    require(set(matched)==required and all(inputs[p]==digest for p,digest in matched.items()),'compiler inputs changed')
    compiler_files={p.removeprefix('sources/') for p in expected if p.startswith('sources/src/')}
    require(compiler_files=={p for p in required if p.startswith('src/')},'incomplete compiler source set')
    for relative in (p for p in expected if p.startswith('native/')):
        require(sha(root/relative)==archive['primary/'+relative],'changed primary native artifact')
    for relative in ('benchmarks/borrow-projection/Kernels.sp','benchmarks/borrow-projection/main.rs'):
        require(sha(root/'sources'/relative)==archive['primary/sources/'+relative],'changed workload')
    bounds=runpy.run_path(str(root/'sources/eng/analyze-variant-pattern-costs.py'))['exact_bounds']
    identities,runtimes,frequencies,intervals=set(),set(),set(),[]
    host_sha=sha(root/'host/Host.dll')

    def load(relative,mode,impl,index,profile='release'):
        data=json.loads(gzip.decompress((root/relative).read_bytes()))
        require((data['Mode'],data['Implementation'],data['ProcessIndex'])==(mode,impl,index),'wrong worker')
        require(data['PrimaryBaseline']=='Rust' and data['SupplementaryBaseline']=='DotNetJIT' and
                data['FullAcceptance'] is False,'wrong worker scope')
        require(data['HostSHA256']==host_sha and data['HostArchitecture']=='X64' and
                data['TieredCompilation']==data['TieredPGO']=='0' and data['ServerGC'] is False,'wrong host policy')
        expected_sha=None if impl=='DotNetJIT' else sha(root/f'native/{profile}/{impl.lower()}.dll')
        require(data['BinarySHA256']==expected_sha,'wrong worker binary')
        pid=data['PID']
        require(type(pid) is int and pid>0 and pid not in identities,'missing or repeated PID')
        identities.add(pid);runtimes.add(data['HostRuntime'])
        start,end=(datetime.fromisoformat(data[key]) for key in ('RecordedAt','CompletedAt'))
        require(start.utcoffset() is not None and end.utcoffset() is not None and start<end,'wrong timestamps')
        intervals.append((start,end))
        return data

    boundary=0
    for profile,impl in itertools.product(('dev','release'),('Sharpest','Rust')):
        data=load(f'check/{profile}-{impl}.json.gz','check',impl,0,profile)
        pending=set(itertools.product(EXPORTS,COUNTS,SEEDS))
        for row in data['Rows']:
            key=row['Export'],row['Count'],row['Seed']
            require(key in pending,'unexpected boundary case');pending.remove(key)
            require(row['Actual']==row['CSharpActual']==oracle(*key) and row['Heap'] is None,'wrong boundary output')
            boundary+=1
        require(not pending,'missing boundary cases')
    order=[dict(ProcessIndex=i,Implementation=IMPLEMENTATIONS[(i+j)%3]) for i in range(7) for j in range(3)]
    require(read(root/'process-sampling/order.json')==order,'wrong timing order')
    medians,checked,samples={},0,0
    gc={impl:dict(ManagedAllocatedBytes=0,ManagedCollections=[0,0,0]) for impl in IMPLEMENTATIONS}
    for item in order:
        i,impl=item['ProcessIndex'],item['Implementation']
        data=load(f'process-sampling/{i}-{impl}.json.gz','costs',impl,i)
        require(data['WarmupsPerCase']==10 and data['SamplesPerCase']==15,'wrong warmups or samples')
        frequency=data['StopwatchFrequency']
        require(type(frequency) is int and frequency>0,'invalid clock');frequencies.add(frequency)
        pending={(name,n,s) for name,n in CASES for s in range(15)}
        times={}
        for row in data['Samples']:
            key=row['Export'],row['Count'],row['Index']
            require(key in pending,'unexpected timing sample');pending.remove(key)
            require(row['Seed']==7+13*key[2] and row['Calls']==CASES[key[:2]],'wrong timing input')
            raw=base64.b64decode(row['OutputsLittleEndianBase64'],validate=True)
            require(len(raw)==4*row['Calls'] and all(value[0]==oracle(key[0],key[1],row['Seed'])
                    for value in struct.iter_unpack('<i',raw)),'wrong timed output')
            require(type(row['ElapsedTicks']) is int and row['ElapsedTicks']>0,'invalid duration')
            allocated,collections=row['ManagedAllocatedBytes'],row['ManagedCollections']
            require(type(allocated) is int and allocated>=0 and len(collections)==3 and
                    all(type(n) is int and n>=0 for n in collections),'invalid GC counters')
            gc[impl]['ManagedAllocatedBytes']+=allocated
            gc[impl]['ManagedCollections']=[a+b for a,b in zip(gc[impl]['ManagedCollections'],collections)]
            times.setdefault(key[:2],[]).append(row['ElapsedTicks']*1000/frequency)
            checked+=row['Calls'];samples+=1
        require(not pending,'missing timing samples')
        for key,values in times.items(): medians[impl,i,*key]=statistics.median(values)
    comparisons={}
    for baseline in ('Rust','DotNetJIT'):
        results,all_logs=[],[]
        for (name,n),calls in CASES.items():
            logs=[math.log(medians['Sharpest',i,name,n]/medians[baseline,i,name,n]) for i in range(7)]
            all_logs.append(logs)
            results.append(dict(Export=name,Count=n,CallsPerBatch=calls,
                ProcessMediansMs={impl:[medians[impl,i,name,n] for i in range(7)] for impl in IMPLEMENTATIONS},
                SharpestOverBaseline=bounds(logs,10)))
        comparisons[baseline]=dict(Cases=results,GeometricMean=bounds([statistics.mean(r[i] for r in all_logs) for i in range(7)],10))
    heaps={}
    for impl in ('Sharpest','Rust'):
        data=load(f'heap/{impl}.json.gz','heap',impl,0)
        pending=set(itertools.product(EXPORTS,COUNTS[:7],(7,)))
        for row in data['Rows']:
            key=row['Export'],row['Count'],row['Seed']
            require(key in pending,'unexpected heap case');pending.remove(key)
            name,n,seed=key
            require(row['Actual']==oracle(*key) and row['CSharpActual'] is None,'wrong heap output')
            heap=row['Heap'];initial,per_step=(2,1) if name=='fields' else (4,2)
            allocations=initial+per_step*max(0,n);peak=initial+per_step if n>0 else initial
            expected_heap=dict(PrimaryBaseline='Rust',Export=name,Count=n,Seed=seed,Output=oracle(*key),
                Allocations=allocations,Frees=allocations,Reallocations=0,TotalRequestedBytes=4*allocations,
                TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=4*peak,PeakLiveBlocks=peak,
                RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={'4/'+('8' if impl=='Sharpest' else '0'):allocations})
            require(all(heap[k]==v for k,v in expected_heap.items()),'wrong heap counts or peaks: '+str(key))
            require(type(heap['PeakLiveHeapBytes']) is int and heap['PeakLiveHeapBytes']>=heap['PeakLiveRequestedBytes'],'wrong heap extent')
        require(not pending,'missing heap cases')
        heaps[impl]=data['Rows']
    require(len(runtimes)==len(frequencies)==1 and next(iter(runtimes)).startswith('.NET '),'mixed runtime or clocks')
    require(all(a[1]<=b[0] for a,b in zip(intervals,intervals[1:])),'overlapping or reordered workers')
    return dict(PrimaryBaseline='Rust',SupplementaryBaseline='DotNetJIT',FullAcceptance=False,CompilerChanged=False,
        FreshFullCompilerRegression=False,ParentTests=6334,ParentNativeExamples=26,MatchedCompilerInputs=len(matched),
        VerifiedFingerprints=len(expected),BoundaryOutputs=boundary,SharedCSharpOutputs=boundary,
        IndependentTimingProcesses=21,TimingSamples=samples,CheckedTimedOutputs=checked,HeapInvocations=28,
        ComparisonFamily=10,ExactBootstrapResamples=7**7,HostRuntime=next(iter(runtimes)),
        ManagedCountersDuringTimedCalls=gc,Comparisons=comparisons,Heaps=heaps)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path);parser.add_argument('--save',action='store_true')
    args=parser.parse_args();result=analyze(args.directory.resolve())
    if args.save:
        with (args.directory/'analysis.json').open('x',encoding='utf-8') as file: json.dump(result,file,indent=2)
    print(json.dumps(result,indent=2))
