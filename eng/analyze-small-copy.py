"""Independently replay small-string-copy correctness, native artifacts and Rust timing."""
import argparse
import base64
from datetime import datetime
from functools import lru_cache
import gzip
import hashlib
import json
import math
from pathlib import Path
import runpy
import statistics
import struct
import xml.etree.ElementTree as ET

IMPLS=('Candidate','Current','Previous','Pad48','Rust')
COMPARISONS=(('Candidate','Rust'),('Candidate','Current'),('Candidate','Previous'),('Candidate','Pad48'),('Current','Rust'),('Pad48','Rust'))
SCOPE='Production string append short-copy candidate; full Rust timing suite and guarded raw-copy checks. No process-memory or startup claim.'
LENGTHS=(*range(34),63,64,65,127,128,129)
SOURCE=bytes((i*73+19)%256 for i in range(4096))
DESTINATION=bytes((i*29+23)%256 for i in range(4096))


def require(condition,message):
    if not condition:raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


@lru_cache(maxsize=None)
def expected_buffer(length,source_offset,destination_offset,side,mode):
    source=SOURCE
    if mode=='separate':
        destination=bytearray(DESTINATION)
        start=destination_offset if side==0 else 4096-length-destination_offset
        at=source_offset if side==0 else 4096-length-source_offset
    else:
        require(source_offset==destination_offset,'adjacent offset')
        destination=bytearray(source)
        edge=source_offset if side==0 else 4096-2*length-source_offset
        at,start=(edge,edge+length) if mode=='following' else (edge+length,edge)
    destination[start:start+length]=source[at:at+length]
    return hashlib.sha256(destination).hexdigest().upper()


def analyze(root,worktree=None):
    if (root/'archive.json').exists():
        fingerprints=read(root/'archive.json')['SHA256']
        require(set(fingerprints)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},'archive coverage')
        for name,value in fingerprints.items():
            require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/name)==value,'archive fingerprint: '+name)
    origin=read(root/'origin.json')
    require((origin['PrimaryBaseline'],origin['FullAcceptance'],origin['CompilerChanged'],origin['Scope'])==('Rust',False,True,SCOPE),'scope')
    parent=read(root/'parent-archive.json')['SHA256']
    startup=read(root/'startup-archive.json')['SHA256']
    require(sha(root/'parent-analysis.json')==parent['analysis.json'],'parent analysis')
    sources=origin['SourcesSHA256']
    require({'src/Sharpest.Compiler/LlvmEmitter.Text.cs','tests/Sharpest.Compiler.Tests/SmallStringCopyTests.cs',
             'benchmarks/memory-primitives/SmallCopyProbe.cs','benchmarks/small-copy/Program.cs',
             'eng/analyze-small-copy.py','eng/measure-small-copy.ps1','eng/test-small-copy-evidence.py'}<=sources.keys(),'source coverage')
    for name,value in sources.items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/'sources'/name)==value,'source fingerprint: '+name)
        if worktree:require(sha(worktree/name)==value,'worktree source: '+name)
    for name in ('benchmarks/strings/AppendProbe.cs','benchmarks/strings/host/Program.cs'):
        require(sources[name]==parent['sources/'+name],'frozen probe source')
    for name in IMPLS[1:]:require(sha(root/f'native/{name}/append.dll')==parent[f'native/{name}/append.dll'],'frozen control')
    require(sha(root/'timing-host/Host.dll')==parent['timing-host/Host.dll'],'timing host')
    compiler=sha(root/'host/Sharpest.Compiler.dll')
    require(compiler!=startup['hosts/Production/Sharpest.Compiler.dll'],'compiler unchanged')
    host=sha(root/'host/SmallCopyBench.dll')
    timing=runpy.run_path(str(root/'sources/eng/analyze-string-append-costs.py'))
    PE=runpy.run_path(str(root/'sources/eng/verify-stack-probes.py'))['PE']
    identities,timeline,clocks,runtimes=set(),[],set(),set()

    def load(path,mode,name,index):
        data=json.loads(gzip.decompress(path.read_bytes()))
        require((data['PrimaryBaseline'],data['FullAcceptance'],data['Mode'],data['Implementation'],data['ProcessIndex'])==('Rust',False,mode,name,index),'worker identity')
        require(data['CompilerSHA256']==compiler and data['HostSHA256']==host,'worker host')
        require(data['TieredCompilation']==data['TieredPGO']=='0' and data['ServerGC'] is False,'host configuration')
        identity=data['PID'],data['ProcessStartUtc']
        require(type(data['PID']) is int and data['PID']>0 and identity not in identities,'process identity')
        identities.add(identity)
        start,recorded,end=(datetime.fromisoformat(data[k]) for k in ('ProcessStartUtc','RecordedAt','CompletedAt'))
        require(all(x.tzinfo is not None for x in (start,recorded,end)) and start<=recorded<end,'timestamps')
        timeline.append((recorded,end))
        require(type(data['StopwatchFrequency']) is int and data['StopwatchFrequency']>0,'clock');clocks.add(data['StopwatchFrequency'])
        require(isinstance(data['HostRuntime'],str) and data['HostRuntime'].startswith('.NET '),'runtime');runtimes.add(data['HostRuntime'])
        return data

    build=load(root/'build.json.gz','build','Candidate',-1)
    check=load(root/'check.json.gz','check','Candidate',-1)
    require([x['Level'] for x in build['Builds']]==[x['Level'] for x in check['Observations']]==['O0','O2'],'optimization coverage')
    checked,buffers=0,0
    for built,observation in zip(build['Builds'],check['Observations']):
        level=built['Level'];directory=root/f'native/Candidate/{level}'
        require(built['BinarySHA256']==observation['BinarySHA256']==sha(directory/'append.dll') and built['ObjectSHA256']==sha(directory/'append.obj'),'candidate image')
        require(built['GuardSHA256']==observation['GuardSHA256']==sha(directory/'guard.dll'),'guard image')
        for filename in ('append.ll','guard.ll'):
            ir=(directory/filename).read_text()
            require('define internal void @sharpest_copy_string_bytes' in ir and 'icmp ugt i64 %length, 16' in ir and
                    'call void @sharpest_copy_string_bytes(ptr %end, ptr %bytes, i64 %wide_count)' in ir,'candidate IR')
        actual,guard=PE(directory/'append.dll'),PE(directory/'guard.dll')
        require(actual.u32(actual.optional+16)!=0 and actual.imports()==['KERNEL32.DLL'],'production closure')
        require(guard.u32(guard.optional+16)==0 and guard.export('copy_small')>0,'raw probe closure')
        if level=='O2':require('define internal void @sharpest_copy_string_bytes' not in (directory/'append.codegen.ll').read_text(),'copy helper not inlined')
        expected={(name,n,k) for name in timing['EXPORTS'] for n in ((*range(13),16) if name=='self_append' else
                  (*range(130),191,192,193,255,256,257,511,512,513,1024,4096)) for k in range(4)}
        require(observation['Strings']['Implementation']=='Candidate','string implementation')
        for row in observation['Strings']['Outputs']:
            case=row['Export'],row['Count'],row['Kind']
            require(case in expected and row['Actual']==timing['oracle'](*case),'string output');expected.remove(case);checked+=1
        require(not expected,'missing string case')
        report=observation['Buffers']
        require(report['PageBytes']==4096 and report['NullZeroLengthCalls']==1,'guard protocol')
        pending={(n,a,b,side,'separate') for n in LENGTHS for a in range(16) for b in range(16) for side in range(2)} | {
                 (n,a,a,side,mode) for n in LENGTHS for a in range(16) for side in range(2) for mode in ('following','preceding')}
        for row in report['Rows']:
            case=row['Length'],row['SourceOffset'],row['DestinationOffset'],row['Side'],row['Mode']
            require(case in pending and row['SHA256']==expected_buffer(*case),'guard buffer');pending.remove(case);buffers+=1
        require(not pending,'missing guard case')
    for name,passed in (('full',5616),('focused',124)):
        tree=ET.parse(root/f'regression/{name}.trx')
        counters=next(x for x in tree.iter() if x.tag.endswith('Counters'))
        require(int(counters.attrib['total'])==int(counters.attrib['passed'])==passed and int(counters.attrib['failed'])==0,'regression coverage')
    require('验证通过：构建、回归套件与原生示例。' in (root/'regression/full.log').read_text(encoding='utf-8-sig'),'native examples')
    images={}
    for name in IMPLS:
        path=root/('native/Candidate/O2/append.dll' if name=='Candidate' else f'native/{name}/append.dll')
        image=PE(path)
        images[name]=dict(Bytes=len(image.data),EntryRVA=image.u32(image.optional+16),Imports=image.imports(),
                         Functions={export:dict(RVA=image.function(image.export(export))[0],Bytes=len(image.function(image.export(export))[1])) for export in timing['EXPORTS']})
    order=[]
    for i in range(7):
        sequence=[IMPLS[(i+s)%len(IMPLS)] for s in range(len(IMPLS))]
        if i%2:sequence.reverse()
        order += [dict(ProcessIndex=i,Implementation=name) for name in sequence]
    require(read(root/'sampling/order.json')==order,'sampling order')
    cases,medians,timed,allocated,collections,gc_batches=timing['CASES'],{},0,0,0,[]
    for item in order:
        i,name=item['ProcessIndex'],item['Implementation'];data=load(root/f'sampling/{i}-{name}.json.gz','costs',name,i)
        path=root/('native/Candidate/O2/append.dll' if name=='Candidate' else f'native/{name}/append.dll')
        require(data['BinarySHA256']==sha(path) and data['TimingHostSHA256']==sha(root/'timing-host/Host.dll') and data['WarmupsPerCase']==10 and data['SamplesPerCase']==15,'timing protocol')
        pending,times={(*c,s) for c in cases for s in range(15)},{}
        for row in data['Samples']:
            case=row['Export'],row['Count'],row['Kind'];key=(*case,row['Index'])
            require(key in pending,'sample coverage');pending.remove(key)
            calls=2048 if case[1] in (8,257) else 8
            raw=base64.b64decode(row['OutputsLittleEndianBase64'],validate=True)
            require(row['Calls']==calls and len(raw)==calls*4 and all(v[0]==timing['oracle'](*case) for v in struct.iter_unpack('<i',raw)),'timed output')
            require(type(row['ElapsedTicks']) is int and row['ElapsedTicks']>0 and type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes']>=0 and
                    len(row['ManagedCollections'])==3 and all(type(v) is int and v>=0 for v in row['ManagedCollections']),'timing counters')
            timed+=calls;allocated+=row['ManagedAllocatedBytes'];collections+=sum(row['ManagedCollections'])
            if any(row['ManagedCollections']):gc_batches.append(dict(**item,Export=case[0],Count=case[1],Kind=case[2],SampleIndex=row['Index'],Collections=row['ManagedCollections']))
            times.setdefault(case,[]).append(row['ElapsedTicks']/data['StopwatchFrequency']/calls*1e9)
        require(not pending,'missing sample')
        for case,values in times.items():medians[name,i,*case]=statistics.median(values)
    require(len(identities)==37 and len(clocks)==len(runtimes)==1,'worker coverage')
    require(all(a[1]<=b[0] for a,b in zip(timeline,timeline[1:])),'overlapping or reordered workers')
    family=len(COMPARISONS)*(len(cases)+1)
    def bounds(logs):
        distribution=sorted((math.exp(sum(n*x for n,x in zip(counts,logs))/7),w) for counts,w in timing['weights']())
        def at(rank):
            total=0
            for value,weight in distribution:
                total+=weight
                if total>rank:return value
            raise ValueError('quantile')
        return dict(Estimate=math.exp(statistics.mean(logs)),Lower=at(math.floor(.05/family*7**7)),Upper=at(math.ceil((1-.05/family)*7**7)-1))
    comparisons={}
    for numerator,denominator in COMPARISONS:
        rows,logs=[],[]
        for case in cases:
            values=[math.log(medians[numerator,i,*case]/medians[denominator,i,*case]) for i in range(7)];logs.append(values)
            rows.append(dict(Export=case[0],Count=case[1],Kind=case[2],**bounds(values)))
        comparisons[numerator+'/'+denominator]=dict(Cases=rows,Aggregate=bounds([statistics.mean(v[i] for v in logs) for i in range(7)]))
    result=dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=True,Scope=SCOPE,FullRegressionPassed=5616,FocusedPassed=124,
                VerifiedStringOutputs=checked,VerifiedGuardBuffers=buffers,NullZeroLengthCalls=2,VerifiedTimedOutputs=timed,IndependentTimingProcesses=35,
                Images=images,Comparisons=comparisons,BonferroniFamilySize=family,ManagedAllocatedBytesInTiming=allocated,ManagedCollectionsInTiming=collections,
                BatchesWithManagedCollections=gc_batches,ProcessMediansNsPerCall={name:[[medians[name,i,*case] for i in range(7)] for case in cases] for name in IMPLS})
    if (root/'analysis.json').exists():require(read(root/'analysis.json')==result,'stored analysis')
    return result


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',type=Path);parser.add_argument('--save',action='store_true')
    args=parser.parse_args();root=args.directory.resolve();result=analyze(root,args.worktree.resolve() if args.worktree else None)
    if args.save:
        require(not (root/'archive.json').exists(),'archive already sealed')
        (root/'analysis.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
        (root/'archive.json').write_text(json.dumps(dict(SHA256={p.relative_to(root).as_posix():sha(p) for p in sorted(root.rglob('*')) if p.is_file()}),indent=2)+'\n',encoding='utf-8')
    print(json.dumps(result,ensure_ascii=False,indent=2))
