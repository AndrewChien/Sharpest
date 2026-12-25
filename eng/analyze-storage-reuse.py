"""Verify storage reuse against frozen Rust, previous Sharpest and shared C# JIT."""
import argparse
import base64
from datetime import datetime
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


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def analyze(root):
    origin=read(root/'provenance.json')
    require(origin['PrimaryBaseline']=='Rust' and origin['SupplementaryBaseline']=='DotNetJIT' and
            origin['CompilerChanged'] is True and origin['FullAcceptance'] is False, 'wrong scope')
    excluded={'provenance.json','analysis.json','archive.json'}
    files={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-excluded
    require(set(origin['SHA256'])==files, 'incomplete fingerprint coverage')
    for name,digest in origin['SHA256'].items():
        require(sha(root/name)==digest, 'wrong fingerprint: '+name)
    parent=(root/origin['ParentArchive']).resolve()
    require(sha(parent/'archive.json')==origin['ParentArchiveSHA256'], 'changed parent archive')
    previous=read(parent/'archive.json')
    for name,digest in previous.items():
        require(sha(parent/name)==digest, 'changed frozen parent: '+name)
    for profile in ('dev','release'):
        for name,original in (('rust.dll','rust.dll'),('previous.dll','sharpest.dll')):
            require(sha(root/f'native/{profile}/{name}')==previous[f'native/{profile}/{original}'], 'changed baseline')
    for name in ('benchmarks/borrow-projection/Kernels.sp','benchmarks/borrow-projection/main.rs',
                 'benchmarks/borrow-projection/host/Program.cs'):
        require(sha(root/'sources'/name)==previous['sources/'+name], 'changed fixed task or timing host source')
    for p in (root/'host').iterdir():
        require(sha(p)==previous['host/'+p.name], 'changed frozen timing host')
    inputs=read(root/'verification/tested-inputs.json')['SHA256']
    for name,digest in inputs.items():
        snapshot=root/('verification/assemblies' if '/bin/' in name else 'sources')/name
        require(sha(snapshot)==digest, 'regression input mismatch: '+name)
    compiler_sources={p.relative_to(root/'sources').as_posix() for p in (root/'sources/src').rglob('*')
                      if p.is_file() and p.suffix in ('.cs','.sp','.csproj') or
                      p.is_file() and p.name=='packages.lock.json'}
    require(compiler_sources=={p for p in inputs if p.startswith('src/') and '/bin/' not in p}, 'incomplete compiler inputs')
    tree=ET.parse(root/'verification/full-release.trx').getroot()
    tests=tree.findall('.//{*}UnitTestResult')
    require(len(tests)==6349 and all(t.get('outcome')=='Passed' for t in tests), 'full regression did not pass')
    require(sum('StorageReuseTests.' in t.get('testName','') for t in tests)==15, 'new safety tests missing')
    log=(root/'verification/verify-final.log').read_text(encoding='utf-8-sig')
    require(log.count('已生成 ')==26 and '验证通过：构建、回归套件与原生示例。' in log, 'native example gate missing')

    old_analysis=runpy.run_path(str(root/'sources/eng/analyze-borrow-projection-costs.py'))
    oracle=old_analysis['oracle']
    bounds=runpy.run_path(str(root/'sources/eng/analyze-variant-pattern-costs.py'))['exact_bounds']
    pe_helpers=runpy.run_path(str(root/'sources/eng/verify-ref-local-codegen.py'))
    implementations=('Sharpest','Rust','Previous','DotNetJIT')
    cases={(name,n):2048 if n==257 else 8 for name in ('fields','rebuild') for n in (257,65536)}
    pids=set(); runtimes=set(); clocks=set(); intervals=[]

    def load(path, mode, kind, index, profile='release'):
        data=json.loads(gzip.decompress((root/path).read_bytes()))
        require((data['Mode'],data['Implementation'],data['ProcessIndex'])==(mode,kind,index), 'wrong worker identity')
        require(data['PrimaryBaseline']=='Rust' and data['FullAcceptance'] is False and
                data['HostSHA256']==sha(root/'host/Host.dll'), 'wrong host or scope')
        require(data['TieredCompilation']==data['TieredPGO']=='0' and data['HostArchitecture']=='X64' and
                data['ServerGC'] is False, 'wrong runtime policy')
        expected=None if kind=='DotNetJIT' else sha(root/f'native/{profile}/{kind.lower()}.dll')
        require(data['BinarySHA256']==expected, 'wrong timed DLL')
        require(type(data['PID']) is int and data['PID']>0 and data['PID'] not in pids, 'missing or reused process')
        pids.add(data['PID']); runtimes.add(data['HostRuntime'])
        start,end=(datetime.fromisoformat(data[k]) for k in ('RecordedAt','CompletedAt'))
        require(start.utcoffset() is not None and end.utcoffset() is not None and start<end, 'invalid worker times')
        intervals.append((start,end))
        return data

    boundary=0
    for profile,kind in itertools.product(('dev','release'),implementations[:3]):
        data=load(f'check/{profile}-{kind}.json.gz','check',kind,0,profile)
        pending=set(itertools.product(('fields','rebuild'),old_analysis['COUNTS'],old_analysis['SEEDS']))
        for row in data['Rows']:
            key=row['Export'],row['Count'],row['Seed']
            require(key in pending, 'duplicate or unexpected boundary case'); pending.remove(key)
            require(row['Actual']==row['CSharpActual']==oracle(*key) and row['Heap'] is None, 'incorrect boundary output')
            boundary+=1
        require(not pending, 'missing boundary outputs')
    order=[dict(ProcessIndex=i,Implementation=implementations[(i+j)%4]) for i in range(7) for j in range(4)]
    require(read(root/'process-sampling/order.json')==order, 'wrong process order')
    medians={}; checked=0; batches=0
    gc={kind:dict(AllocatedBytes=0,Collections=[0,0,0]) for kind in implementations}
    for item in order:
        index,kind=item['ProcessIndex'],item['Implementation']
        data=load(f'process-sampling/{index}-{kind}.json.gz','costs',kind,index)
        require(data['WarmupsPerCase']==10 and data['SamplesPerCase']==15, 'wrong sample policy')
        frequency=data['StopwatchFrequency']
        require(type(frequency) is int and frequency>0, 'invalid clock'); clocks.add(frequency)
        pending={(name,n,i) for name,n in cases for i in range(15)}; times={}
        for row in data['Samples']:
            key=row['Export'],row['Count'],row['Index']
            require(key in pending, 'duplicate or unexpected timing batch'); pending.remove(key)
            require(row['Seed']==7+13*key[2] and row['Calls']==cases[key[:2]], 'changed timing input')
            output=base64.b64decode(row['OutputsLittleEndianBase64'],validate=True)
            require(len(output)==4*row['Calls'] and all(v[0]==oracle(key[0],key[1],row['Seed'])
                    for v in struct.iter_unpack('<i',output)), 'incorrect timed output')
            require(type(row['ElapsedTicks']) is int and row['ElapsedTicks']>0, 'invalid elapsed ticks')
            allocated,collections=row['ManagedAllocatedBytes'],row['ManagedCollections']
            require(type(allocated) is int and allocated>=0 and len(collections)==3 and
                    all(type(v) is int and v>=0 for v in collections), 'invalid GC counters')
            gc[kind]['AllocatedBytes']+=allocated
            gc[kind]['Collections']=[a+b for a,b in zip(gc[kind]['Collections'],collections)]
            times.setdefault(key[:2],[]).append(row['ElapsedTicks']*1000/frequency)
            checked+=row['Calls']; batches+=1
        require(not pending, 'missing timing batches')
        for key,values in times.items(): medians[kind,index,*key]=statistics.median(values)
    require(gc['DotNetJIT']['AllocatedBytes']>0 and sum(gc['DotNetJIT']['Collections'])>0, 'lost positive GC evidence')
    require(len(runtimes)==len(clocks)==1, 'mixed runtimes or clocks')
    require(all(a[1]<=b[0] for a,b in zip(intervals,intervals[1:])), 'overlapping or reordered workers')
    comparisons={}
    for baseline in implementations[1:]:
        rows=[]; all_logs=[]
        for name,n in cases:
            logs=[math.log(medians['Sharpest',i,name,n]/medians[baseline,i,name,n]) for i in range(7)]
            all_logs.append(logs)
            rows.append(dict(Export=name,Count=n,SharpestOverBaseline=bounds(logs,5),
                ProcessMediansMs={kind:[medians[kind,i,name,n] for i in range(7)] for kind in implementations}))
        comparisons[baseline]=dict(Cases=rows,GeometricMean=bounds([statistics.mean(r[i] for r in all_logs) for i in range(7)],5))

    images={}
    for kind in implementations[:3]:
        path=root/f'native/release/{kind.lower()}.dll'
        _,images[kind]=pe_helpers['pe_text'](path,('fields','rebuild'))
        images[kind]['FileBytes']=path.stat().st_size
    ir=pe_helpers['ir_functions'](root/'native/release/sharpest.codegen.ll','sharpest_export_',('fields','rebuild'))
    require(all(not v['CallTargets'] and v['AllocaInstructions']==v['LoadInstructions']==v['StoreInstructions']==0
                for v in ir.values()), 'candidate kernels are not pure scalar code')
    binary=(root/'native/release/sharpest.dll').read_bytes()
    optional=struct.unpack_from('<I',binary,0x3c)[0]+24
    for directory in (1,9,13,14):
        require(struct.unpack_from('<II',binary,optional+112+directory*8)==(0,0), 'candidate has import/TLS/CLR dependencies')
    for profile in ('dev','release'):
        manifest=read(root/f'native/{profile}/codegen/manifest.json')
        require(manifest['PrimaryBaseline']=='Rust', 'wrong disassembly baseline')
        for row in manifest['Binaries']:
            require(sha(root/f'native/{profile}/{row["Implementation"]}.dll')==row['SHA256'], 'disassembly image mismatch')
    builds=read(root/'compile-sampling/samples.json')
    expected=[(i,case,variant) for i in range(-2,7) for case in ('projection','scalar')
              for variant in (('Candidate','O2Only') if i%2==0 else ('O2Only','Candidate'))]
    require([(r['Index'],r['Case'],r['Variant']) for r in builds]==expected, 'wrong build sample order')
    build_times={}
    for row in builds:
        i,case,variant=row['Index'],row['Case'],row['Variant']
        require(row['Warmup']==(i<0) and type(row['ElapsedTicks']) is int and row['ElapsedTicks']>0 and
                type(row['Frequency']) is int and row['Frequency']>0, 'invalid build timing')
        require(row['Directory']==f'compile-sampling/{i}-{case}-{variant}', 'wrong build output')
        path=root/row['Directory']/'sharpest.dll'
        _,image=pe_helpers['pe_text'](path,('fields','rebuild') if case=='projection' else ('run',))
        if case=='projection':
            require(image['TextSHA256']==images['Sharpest' if variant=='Candidate' else 'Previous']['TextSHA256'], 'changed sampled compiler output')
        else:
            _,reference=pe_helpers['pe_text'](root/f'compile-sampling/-2-scalar-O2Only/sharpest.dll',('run',))
            require(image['TextSHA256']==reference['TextSHA256'], 'scalar control machine code changed')
        build_times[i,case,variant]=row['ElapsedTicks']*1000/row['Frequency']
    build_comparisons={case:dict(CandidateOverO2Only=bounds([
        math.log(build_times[i,case,'Candidate']/build_times[i,case,'O2Only']) for i in range(7)],2),
        CandidateMs=[build_times[i,case,'Candidate'] for i in range(7)],
        O2OnlyMs=[build_times[i,case,'O2Only'] for i in range(7)]) for case in ('projection','scalar')}
    return dict(PrimaryBaseline='Rust',SupplementaryBaseline='DotNetJIT',FullAcceptance=False,CompilerChanged=True,
        FreshFullCompilerRegression=True,Tests=len(tests),NativeExamples=26,TestedInputs=len(inputs),
        Fingerprints=len(files),BoundaryOutputs=boundary,SharedCSharpOutputs=boundary,IndependentTimingProcesses=28,
        TimingBatches=batches,CheckedTimedOutputs=checked,ComparisonFamilySize=5,ComparisonFamilies=3,
        ExactBootstrapResamples=7**7,ManagedCounters=gc,Comparisons=comparisons,Images=images,OptimizedIR=ir,
        BuildWallTime=build_comparisons,BuildTimingScope='Two warmup pairs then seven alternating CLI native-build pairs per input; no Rust build-time claim.',
        MemoryScope='Candidate import/TLS/CLR directories empty and kernels scalar; no new process-memory or allocator observation.')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path)
    parser.add_argument('--save',action='store_true')
    args=parser.parse_args(); result=analyze(args.directory.resolve())
    if args.save:
        with (args.directory/'analysis.json').open('x',encoding='utf-8') as output:
            json.dump(result,output,indent=2)
    print(json.dumps(result,indent=2))
