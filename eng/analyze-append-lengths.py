"""Replay dynamic-length outputs, DLL heap requests and sampled native EXE memory."""
import argparse
import base64
from collections import Counter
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

IMPLS=('Current','Previous','Rust')
LENGTHS=(0,1,2,3,4,7,8,9,15,16,17,31,32,33,63,64,65,255,256,257)
CHECK_LENGTHS=(*range(66),95,96,97,127,128,129,255,256,257)
COUNTS=(0,1,2,3,7,16,257,4096)
CASES=[(count,length) for length in LENGTHS for count in (257,4096)]
MEMORY=(('scalar',0,0),('length1',67108864,1),('length16',4194304,16),('length17',3947581,17),('length257',261124,257))
SCOPE='Dynamic ASCII suffix lengths; independent native EXE process memory and separate original-DLL heap observation. Not full language acceptance.'


def require(condition,message):
    if not condition:raise ValueError(message)


def read(path):
    raw=path.read_bytes()
    return json.loads(gzip.decompress(raw) if path.suffix=='.gz' else raw.decode('utf-8-sig'))


def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()


@lru_cache(None)
def oracle(count,length):
    value=17
    for byte in bytes(i%90+32 for i in range(length))*count:value=((value*16777619)^byte)&0xffffffff
    return (value^(count*length))&0x7fffffff


def heap_oracle(count,length):
    allocations=int(length>0);requested=length;histogram=Counter({f'{length}/8':1}) if length else Counter()
    capacity=resizes=resized=0
    if length and count:
        capacity=max(8,length);allocations+=1;requested+=capacity;histogram[f'{capacity}/0']+=1
        while capacity<count*length:
            capacity*=2;resizes+=1;resized+=capacity
    return dict(Allocations=allocations,Frees=allocations,Reallocations=resizes,TotalRequestedBytes=requested,
                TotalResizeRequestedBytes=resized,PeakLiveRequestedBytes=length+capacity,PeakLiveBlocks=allocations,
                RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram=dict(histogram))


def analyze(root,worktree=None,prepared=False):
    if (root/'archive.json').exists():
        fingerprints=read(root/'archive.json')['SHA256']
        require(set(fingerprints)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},'archive coverage')
        for name,value in fingerprints.items():
            require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/name)==value,'archive fingerprint: '+name)
    origin=read(root/'origin.json')
    require((origin['PrimaryBaseline'],origin['FullAcceptance'],origin['CompilerChanged'],origin['FreshFullCompilerRegression'],origin['Scope'])==
            ('Rust',False,False,False,SCOPE),'scope')
    require('release: 1.98.1' in origin['RustVersion'] and 'LLVM version: 22.1.8' in origin['RustVersion'],'Rust version')
    current=read(root/'baselines/current.json')['SHA256'];previous=read(root/'baselines/previous.json')['SHA256']
    sources=origin['SourcesSHA256']
    require({'benchmarks/append-lengths/Kernels.sp','benchmarks/append-lengths/kernels.rs','benchmarks/append-lengths/Program.cs',
             'benchmarks/append-lengths/protocol.md','eng/analyze-append-lengths.py','eng/measure-append-lengths.ps1',
             'eng/test-append-length-evidence.py','benchmarks/retained-objects/host/HeapObservation.cs'}<=sources.keys(),'source coverage')
    for name,value in sources.items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/'sources'/name)==value,'source fingerprint')
        if worktree:require(sha(worktree/name)==value,'worktree source: '+name)
        if name.startswith('src/'):
            require(current['sources/'+name]==value,'current compiler source')
            if name!='src/Sharpest.Compiler/LlvmEmitter.Text.cs':require(previous['sources/'+name]==value,'previous compiler source')
    require(sha(root/'baselines/Previous.Text.cs')==previous['sources/src/Sharpest.Compiler/LlvmEmitter.Text.cs'],'previous text source')
    for name in ('full.trx','full.log'):require(sha(root/'baselines'/name)==current['regression/'+name],'inherited regression')
    counters=next(x for x in ET.parse(root/'baselines/full.trx').iter() if x.tag.endswith('Counters')).attrib
    require(counters['total']==counters['passed']=='5616' and counters['failed']=='0','inherited regression count')
    compiler={name:sha(root/f'hosts/{name}/Sharpest.Compiler.dll') for name in ('Current','Previous')}
    require(compiler['Current']==current['host/Sharpest.Compiler.dll'] and compiler['Previous']==previous['hosts/Production/Sharpest.Compiler.dll'],'compiler identities')
    require(sha(root/'hosts/Current/Sharpest.Ownership.dll')==current['host/Sharpest.Ownership.dll'],'ownership dependency')
    files={p.name for p in (root/'hosts/Current').iterdir() if p.is_file()}
    require(files=={p.name for p in (root/'hosts/Previous').iterdir() if p.is_file()},'host coverage')
    for name in files-{'Sharpest.Compiler.dll'}:
        require((root/'hosts/Current'/name).read_bytes()==(root/'hosts/Previous'/name).read_bytes(),'shared host differs')
    timing=runpy.run_path(str(root/'sources/eng/analyze-string-append-costs.py'))
    PE=runpy.run_path(str(root/'sources/eng/verify-stack-probes.py'))['PE']
    identities,timeline,frequencies,runtimes=set(),[],set(),set()

    def identity(data):
        key=data['PID'],data['ProcessStartUtc']
        require(type(key[0]) is int and key[0]>0 and key not in identities,'process identity');identities.add(key)
        start=datetime.fromisoformat(key[1]);require(start.tzinfo is not None,'process start');return start

    def load(path,mode,name,index):
        data=read(root/path)
        require((data['PrimaryBaseline'],data['FullAcceptance'],data['Mode'],data['Implementation'],data['ProcessIndex'])==('Rust',False,mode,name,index),'worker identity')
        host='Previous' if name=='Previous' else 'Current'
        require(data['HostSHA256']==sha(root/f'hosts/{host}/LengthBench.dll') and data['CompilerSHA256']==compiler[host],'worker images')
        require(data['TieredCompilation']==data['TieredPGO']=='0' and data['ServerGC'] is False,'host configuration')
        require(isinstance(data['HostRuntime'],str) and data['HostRuntime'].startswith('.NET '),'runtime');runtimes.add(data['HostRuntime'])
        require(type(data['StopwatchFrequency']) is int and data['StopwatchFrequency']>0,'clock');frequencies.add(data['StopwatchFrequency'])
        start=identity(data);recorded,end=(datetime.fromisoformat(data[k]) for k in ('RecordedAt','CompletedAt'))
        require(recorded.tzinfo is not None and end.tzinfo is not None and start<=recorded<end,'worker timestamps');timeline.append((recorded,end))
        return data

    checked=heaps=0;images={}
    for name in IMPLS:
        build=load(f'build/{name}.json.gz','build',name,-1)
        require(set(build['Binaries'])=={'O0/length.dll','O2/length.dll'}|{c[0]+'.exe' for c in MEMORY},'build coverage')
        for relative,value in build['Binaries'].items():require(sha(root/f'native/{name}'/relative)==value,'build image')
        check=load(f'build/{name}-check.json.gz','check',name,-1)
        pending={(level,count,length) for level in ('O0','O2') for count in COUNTS for length in CHECK_LENGTHS}
        for row in check['Rows']:
            case=row['Level'],row['Count'],row['Length']
            require(case in pending and row['Actual']==oracle(*case[1:]) and row['BinarySHA256']==build['Binaries'][case[0]+'/length.dll'],'correctness output');pending.remove(case);checked+=1
        require(not pending,'missing correctness case')
        heap=load(f'heap/{name}.json.gz','heap',name,-1)
        require(heap['BinarySHA256']==build['Binaries']['O2/length.dll'],'heap image')
        pending={(count,length) for count in (0,1,257,4096) for length in LENGTHS}|{c[1:] for c in MEMORY if c[0]!='scalar'}
        for row in heap['Rows']:
            case=row['Count'],row['Length'];value=row['Observation']
            require(case in pending and (value['PrimaryBaseline'],value['Export'],value['Count'],value['Seed'],value['Output'])==('Rust','append_length',*case,oracle(*case)),'heap output');pending.remove(case)
            wanted=heap_oracle(*case)
            require(all(value[k]==v for k,v in wanted.items()),'heap requests: '+str((name,case,value,wanted)))
            require(value['PeakLiveHeapBytes']>=value['PeakLiveRequestedBytes'],'heap block extent');heaps+=1
        require(not pending,'missing heap case')
        image=PE(root/f'native/{name}/O2/length.dll');rva,code=image.function(image.export('append_length'))
        require(image.u32(image.optional+16)>0,'DLL initialization')
        images[name]=dict(DllBytes=len(image.data),Imports=image.imports(),FunctionRVA=rva,FunctionBytes=len(code),
                          Executables={c[0]:dict(Bytes=(root/f'native/{name}/{c[0]}.exe').stat().st_size,
                              Imports=PE(root/f'native/{name}/{c[0]}.exe').imports()) for c in MEMORY})
        if name!='Rust':require(image.imports()==['KERNEL32.DLL'],'Sharpest DLL closure')
    if prepared:return dict(Prepared=True,CorrectnessOutputs=checked,HeapObservations=heaps,Images=images)
    order=[]
    for i in range(7):
        sequence=[IMPLS[(i+j)%3] for j in range(3)]
        if i%2:sequence.reverse()
        order += [dict(ProcessIndex=i,Implementation=name) for name in sequence]
    for directory in ('memory','timing'):require(read(root/f'{directory}/order.json')==order,'sampling order')
    memory_rows={name:[] for name in IMPLS};child_outputs=0
    for item in order:
        name,index=item['Implementation'],item['ProcessIndex'];data=load(f'memory/{index}-{name}.json.gz','memory',name,index)
        require(data['MemoryApi']=='K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX','memory API')
        require([(r['Name'],r['Count'],r['Length']) for r in data['Rows']]==list(MEMORY),'memory coverage')
        for row in data['Rows']:
            start=identity(row);require(datetime.fromisoformat(data['RecordedAt'])<=start<datetime.fromisoformat(data['CompletedAt']),'child timestamps')
            expected=10000000*9999999//2%97 if row['Name']=='scalar' else oracle(row['Count'],row['Length'])
            require(row['ExitCode']==row['Expected']==expected and row['BinarySHA256']==sha(root/f"native/{name}/{row['Name']}.exe"),'memory child output')
            samples=row['Samples'];require(samples and type(row['ElapsedTicks']) is int and row['ElapsedTicks']>0,'memory samples')
            last=0
            for sample in samples:
                tick=sample['TicksSinceLaunch'];require(type(tick) is int and last<tick<=row['ElapsedTicks'],'memory sample time');last=tick
                require(sample['Stage'] in ('Alive','AfterExit') and all(type(sample[k]) is int and sample[k]>=0 for k in ('WorkingSet','PeakWorkingSet','PrivateBytes','PeakPrivateCommit')) and
                        sample['PeakWorkingSet']>=sample['WorkingSet'] and sample['PeakPrivateCommit']>=sample['PrivateBytes'],'memory counters')
            require([s['Stage'] for s in samples]==['Alive']*(len(samples)-int(row['FinalQuerySucceeded']))+(['AfterExit'] if row['FinalQuerySucceeded'] else []),'memory stages')
            require(max(s['WorkingSet'] for s in samples)>0 and max(s['PrivateBytes'] for s in samples)>0,'missing live memory sample')
            memory_rows[name].append(dict(ProcessIndex=index,Name=row['Name'],Samples=len(samples),FirstSampleTicks=samples[0]['TicksSinceLaunch'],
                MaxSampledWorkingSet=max(s['WorkingSet'] for s in samples),MaxObservedPeakWorkingSet=max(s['PeakWorkingSet'] for s in samples),
                MaxSampledPrivateBytes=max(s['PrivateBytes'] for s in samples),MaxObservedPeakPrivateCommit=max(s['PeakPrivateCommit'] for s in samples)));child_outputs+=1
    medians={};timed=allocated=collections=0;gc_rows=[]
    for item in order:
        name,index=item['Implementation'],item['ProcessIndex'];data=load(f'timing/{index}-{name}.json.gz','costs',name,index)
        require(data['BinarySHA256']==sha(root/f'native/{name}/O2/length.dll') and data['WarmupsPerCase']==10 and data['SamplesPerCase']==15,'timing protocol')
        pending={(count,length,sample) for count,length in CASES for sample in range(15)};times={}
        for row in data['Rows']:
            case=row['Count'],row['Length'];key=(*case,row['Index']);require(key in pending,'timing coverage');pending.remove(key)
            calls=128 if case[0]==257 else 8;raw=base64.b64decode(row['OutputsLittleEndianBase64'],validate=True)
            require(row['Calls']==calls and len(raw)==calls*4 and all(v[0]==oracle(*case) for v in struct.iter_unpack('<i',raw)),'timed output')
            require(type(row['ElapsedTicks']) is int and row['ElapsedTicks']>0 and type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes']>=0 and
                    len(row['ManagedCollections'])==3 and all(type(v) is int and v>=0 for v in row['ManagedCollections']),'timing counters')
            times.setdefault(case,[]).append(row['ElapsedTicks']/calls/data['StopwatchFrequency']*1e9);timed+=calls;allocated+=row['ManagedAllocatedBytes'];collections+=sum(row['ManagedCollections'])
            if any(row['ManagedCollections']):gc_rows.append(dict(Implementation=name,ProcessIndex=index,Count=case[0],Length=case[1],Index=row['Index'],Collections=row['ManagedCollections']))
        require(not pending,'missing timing sample')
        for case,values in times.items():medians[name,index,*case]=statistics.median(values)
    require(len(frequencies)==len(runtimes)==1,'mixed worker clock/runtime')
    timeline.sort();require(all(a[1]<=b[0] for a,b in zip(timeline,timeline[1:])),'overlapping workers')
    family=3*(len(CASES)+1)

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
    for numerator,denominator in (('Current','Rust'),('Current','Previous'),('Previous','Rust')):
        values=[[math.log(medians[numerator,i,*case]/medians[denominator,i,*case]) for i in range(7)] for case in CASES]
        comparisons[numerator+'/'+denominator]=dict(Cases=[dict(Count=c[0],Length=c[1],**bounds(v)) for c,v in zip(CASES,values)],
            Aggregate=bounds([statistics.mean(v[i] for v in values) for i in range(7)]))
    memory={name:{case[0]:{metric:dict(Median=statistics.median(v),Minimum=min(v),Maximum=max(v))
        for metric in ('MaxSampledWorkingSet','MaxObservedPeakWorkingSet','MaxSampledPrivateBytes','MaxObservedPeakPrivateCommit')
        for v in [[r[metric] for r in memory_rows[name] if r['Name']==case[0]]]} for case in MEMORY} for name in IMPLS}
    result=dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=False,FreshFullCompilerRegression=False,InheritedRegressionPassed=5616,
        CorrectnessOutputs=checked,HeapObservations=heaps,NativeProcessOutputs=child_outputs,VerifiedTimedOutputs=timed,TimingProcesses=21,
        BonferroniFamilySize=family,Comparisons=comparisons,Images=images,NativeProcessMemory=memory,NativeProcessRows=memory_rows,
        ManagedAllocatedBytesInTiming=allocated,ManagedCollectionsInTiming=collections,BatchesWithManagedCollections=gc_rows,
        ProcessMediansNsPerCall={name:[[medians[name,i,*case] for i in range(7)] for case in CASES] for name in IMPLS})
    if (root/'analysis.json').exists():require(read(root/'analysis.json')==result,'stored analysis')
    return result


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',type=Path);parser.add_argument('--save',action='store_true');parser.add_argument('--prepared',action='store_true')
    args=parser.parse_args();root=args.directory.resolve();result=analyze(root,args.worktree.resolve() if args.worktree else None,args.prepared)
    if args.save:
        require(not args.prepared and not (root/'archive.json').exists(),'archive already sealed or incomplete')
        (root/'analysis.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
        (root/'archive.json').write_text(json.dumps(dict(SHA256={p.relative_to(root).as_posix():sha(p) for p in sorted(root.rglob('*')) if p.is_file()}),indent=2)+'\n',encoding='utf-8')
    print(json.dumps(result,ensure_ascii=False,indent=2))
