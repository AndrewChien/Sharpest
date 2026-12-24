"""Replay variable UTF-8 fragments, heap requests and identical-input backend timings."""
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
import re
import struct

IMPLS=('Current','Prior','NoLate','Rust')
CASES=[(n,p) for p in range(4) for n in (257,4096)]
CHECK_COUNTS=(*range(34),63,64,65,127,128,129,257,4096)
SIZES=(1,8,32)
MODULES=tuple(f"{kind}-{n}" for kind in ("scalar","dynamic") for n in SIZES)
SCOPE='Varying-length static UTF-8 fragments with separators; paired native costs and separate identical-IR LLVM backend overhead. No new compiler or process-memory claim.'
PIECES=(('', 'INFO',' ','worker','=','42','\n','job=ok'),
        ('','中','任务完成','😀','e\u0301','\0','é','ok'),
        ('','a','abc','1234567','123456789','abcdefghijklmno','abcdefghijklmnop','abcdefghijklmnopq'),
        ('','abc','123456789','abcdefghijklmnopq','x'*31,'y'*65,'z'*257,'w'*1025))


def require(condition,message):
    if not condition:raise ValueError(message)


def read(path):
    raw=path.read_bytes()
    return json.loads(gzip.decompress(raw) if path.suffix=='.gz' else raw.decode('utf-8-sig'))


def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()


@lru_cache(None)
def oracle(count,profile):
    data=b'|'.join(PIECES[profile][(i*5+profile)&7].encode('utf-8') for i in range(count))
    value=17
    for byte in data:value=((value*16777619)^byte)&0xffffffff
    return (value^len(data))&0x7fffffff


def heap_oracle(count,profile):
    length=capacity=initial=resizes=resized=0
    for i in range(count):
        for n in ((1,) if i else ())+(len(PIECES[profile][(i*5+profile)&7].encode('utf-8')),):
            if not n:continue
            length+=n
            if length>capacity:
                capacity=max(length,2*capacity,8)
                if initial:resizes+=1;resized+=capacity
                else:initial=capacity
    blocks=int(initial>0)
    return dict(Allocations=blocks,Frees=blocks,Reallocations=resizes,TotalRequestedBytes=initial,
                TotalResizeRequestedBytes=resized,PeakLiveRequestedBytes=capacity,PeakLiveBlocks=blocks,
                RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={f'{initial}/0':1} if blocks else {})


@lru_cache(None)
def helpers(path):return runpy.run_path(str(path))


def analyze(root,worktree=None,prepared=False):
    if (root/'archive.json').exists():
        seal=read(root/'archive.json')['SHA256']
        require(set(seal)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},'archive coverage')
        for name,value in seal.items():require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/name)==value,'archive: '+name)
    origin=read(root/'origin.json')
    require((origin['PrimaryBaseline'],origin['FullAcceptance'],origin['CompilerChanged'],origin['Scope'])==('Rust',False,False,SCOPE),'scope')
    require(any(line.startswith('rustc 1.98.1 ') for line in origin['RustVersion']),'Rust version')
    sources=origin['SourcesSHA256']
    require({'benchmarks/varying-append/Kernels.sp','benchmarks/varying-append/kernels.rs','benchmarks/varying-append/Program.cs',
             'benchmarks/varying-append/protocol.md','benchmarks/append-lengths/Kernels.sp','eng/analyze-varying-append.py','eng/test-varying-append-evidence.py',
             'eng/measure-varying-append.ps1','eng/analyze-string-append-costs.py','eng/verify-stack-probes.py',
             'benchmarks/retained-objects/host/HeapObservation.cs'}<=sources.keys(),'source coverage')
    for name,value in sources.items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/'sources'/name)==value,'source: '+name)
        if worktree:require(sha(worktree/name)==value,'worktree: '+name)
    baseline=read(root/'baselines/current.json')['SHA256'];prior=read(root/'baselines/prior.json')['SHA256']
    for name,value in origin['CompilerSourcesSHA256'].items():
        if name.startswith('src/'):
            require(value==baseline['sources/'+name],'compiler changed')
            if worktree:require(sha(worktree/name)==value,'worktree compiler: '+name)
    require(sha(root/'host/current/Sharpest.Compiler.dll')==baseline['fixed/host/Sharpest.Compiler.dll'],'current compiler assembly')
    require(sha(root/'host/prior/Sharpest.Compiler.dll')==prior['host/Sharpest.Compiler.dll'],'prior compiler assembly')
    require(sha(root/'host/current/VaryingAppendBench.dll')==sha(root/'host/prior/VaryingAppendBench.dll'),'mixed host')
    PE=helpers(root/'sources/eng/verify-stack-probes.py')['PE']
    weights=helpers(root/'sources/eng/analyze-string-append-costs.py')['weights']
    identities,timeline,clocks,runtimes=set(),[],set(),set()

    def load(relative,mode,name,index):
        data=read(root/relative)
        require((data['PrimaryBaseline'],data['FullAcceptance'],data['Mode'],data['Implementation'],data['ProcessIndex'])==('Rust',False,mode,name,index),'worker identity')
        host='prior' if name=='Prior' and mode in ('build','check','heap') else 'current'
        require(data['HostSHA256']==sha(root/f'host/{host}/VaryingAppendBench.dll') and
                data['CompilerSHA256']==sha(root/f'host/{host}/Sharpest.Compiler.dll'),'worker assemblies')
        require(data['RequestedPasses']==('default<O2>' if name=='NoLate' and mode in ('build','check','heap','backend') else None),'worker passes')
        require(data['TieredCompilation']==data['TieredPGO']=='0' and data['ServerGC'] is False,'worker configuration')
        require(type(data['PID']) is int and data['PID']>0,'PID')
        identity=data['PID'],data['ProcessStartUtc'];require(identity not in identities,'duplicate worker');identities.add(identity)
        start,recorded,end=(datetime.fromisoformat(data[k]) for k in ('ProcessStartUtc','RecordedAt','CompletedAt'))
        require(all(t.tzinfo is not None for t in (start,recorded,end)) and start<=recorded<end,'worker timestamps');timeline.append((recorded,end))
        require(type(data['StopwatchFrequency']) is int and data['StopwatchFrequency']>0,'worker clock');clocks.add(data['StopwatchFrequency'])
        require(data['HostRuntime'].startswith('.NET '),'worker runtime');runtimes.add(data['HostRuntime'])
        return data

    def bounds(logs,family):
        distribution=sorted((math.exp(sum(n*x for n,x in zip(counts,logs))/7),w) for counts,w in weights())
        def at(rank):
            total=0
            for value,weight in distribution:
                total+=weight
                if total>rank:return value
            raise ValueError('quantile')
        return dict(Estimate=math.exp(statistics.mean(logs)),Lower=at(math.floor(.05/family*7**7)),Upper=at(math.ceil((1-.05/family)*7**7)-1))

    def counters(row):
        require(type(row['ElapsedTicks']) is int and row['ElapsedTicks']>0 and type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes']>=0 and
                len(row['ManagedCollections'])==3 and all(type(v) is int and v>=0 for v in row['ManagedCollections']),'sample counters')

    outputs=heaps=0;images={}
    for name in IMPLS:
        build=load(f'build-{name}.json.gz','build',name,-1)
        require(set(build['Binaries'])=={'O0/render.dll','O2/render.dll'},'build coverage')
        for relative,value in build['Binaries'].items():require(sha(root/'native'/name/relative)==value,'build artifact')
        check=load(f'check-{name}.json.gz','check',name,-1)
        pending={(level,n,p) for level in ('O0','O2') for n in CHECK_COUNTS for p in range(4)}
        for row in check['Rows']:
            case=row['Level'],row['Count'],row['Profile']
            require(case in pending and row['Actual']==oracle(*case[1:]) and row['BinarySHA256']==sha(root/f'native/{name}/{case[0]}/render.dll'),'correctness output');pending.remove(case);outputs+=1
        require(not pending,'check coverage')
        heap=load(f'heap-{name}.json.gz','heap',name,-1);require(heap['BinarySHA256']==sha(root/f'native/{name}/O2/render.dll'),'heap binary')
        pending={(n,p) for n in (0,1,2,7,8,9,257,4096) for p in range(4)}
        for row in heap['Rows']:
            case=row['Count'],row['Profile'];observed=row['Observation']
            require(case in pending and (observed['PrimaryBaseline'],observed['Export'],observed['Count'],observed['Seed'],observed['Output'])==('Rust','render',*case,oracle(*case)),'heap output')
            pending.remove(case);heaps+=1
            for key,value in heap_oracle(*case).items():require(observed[key]==value,'heap requests: '+key)
            require(observed['PeakLiveHeapBytes']>=observed['PeakLiveRequestedBytes'],'heap extent')
        require(not pending,'heap coverage')
        image=PE(root/f'native/{name}/O2/render.dll')
        images[name]=dict(Bytes=len(image.data),Imports=image.imports(),FunctionBytes=len(image.function(image.export('render'))[1]))
        if name!='Rust':require(image.imports()==['KERNEL32.DLL'] and image.u32(image.optional+16)!=0,'native closure')
    for key in MODULES:
        require((root/f'backend-inputs/{key}.ll').is_file() and (root/f'backend-inputs/{key}.sp').is_file(),'backend input')
    result=dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=False,Scope=SCOPE,VerifiedOutputs=outputs,VerifiedHeapObservations=heaps,
                Images=images,CurrentDllMatchesNoLate=(root/'native/Current/O2/render.dll').read_bytes()==(root/'native/NoLate/O2/render.dll').read_bytes())
    if not prepared:
        order=[]
        for i in range(7):
            sequence=[IMPLS[(i+s)%4] for s in range(4)]
            if i%2:sequence.reverse()
            order += [dict(ProcessIndex=i,Implementation=name) for name in sequence]
        require(read(root/'sampling/order.json')==order,'runtime order')
        medians={};timed=0;gc=[]
        for item in order:
            name,index=item['Implementation'],item['ProcessIndex'];data=load(f'sampling/{index}-{name}.json.gz','costs',name,index)
            require(data['BinarySHA256']==sha(root/f'native/{name}/O2/render.dll') and data['WarmupsPerCase']==10 and data['SamplesPerCase']==15,'runtime protocol')
            pending={(*case,s) for case in CASES for s in range(15)};times={}
            for row in data['Rows']:
                case=row['Count'],row['Profile'];key=(*case,row['Index']);require(key in pending,'runtime sample coverage');pending.remove(key)
                raw=base64.b64decode(row['OutputsLittleEndianBase64'],validate=True);calls=128 if case[0]==257 else 8
                require(row['Calls']==calls and len(raw)==calls*4 and all(v[0]==oracle(*case) for v in struct.iter_unpack('<i',raw)),'timed output')
                counters(row);timed+=calls
                times.setdefault(case,[]).append(row['ElapsedTicks']/calls/data['StopwatchFrequency']*1e9)
                if any(row['ManagedCollections']):gc.append(dict(**item,Case=case,SampleIndex=row['Index'],Collections=row['ManagedCollections']))
            require(not pending,'missing runtime sample')
            for case,values in times.items():medians[name,index,*case]=statistics.median(values)
        comparisons={};family=3*(len(CASES)+1)
        for other in ('Rust','Prior','NoLate'):
            logs=[[math.log(medians['Current',i,*case]/medians[other,i,*case]) for i in range(7)] for case in CASES]
            comparisons['Current/'+other]=dict(Cases=[dict(Case=case,**bounds(v,family)) for case,v in zip(CASES,logs)],
                Aggregate=bounds([statistics.mean(v[i] for v in logs) for i in range(7)],family))
        result['Runtime']=dict(BonferroniFamilySize=family,VerifiedTimedOutputs=timed,Comparisons=comparisons,BatchesWithManagedCollections=gc,
            ProcessMediansNsPerCall={name:[[medians[name,i,*case] for i in range(7)] for case in CASES] for name in IMPLS})
        order=[dict(ProcessIndex=i,Implementation=name) for i in range(7) for name in (('NoLate','Current') if i%2 else ('Current','NoLate'))]
        require(read(root/'backend-sampling/order.json')==order,'backend order')
        medians={};gc=[];hashes={}
        for item in order:
            name,index=item['Implementation'],item['ProcessIndex'];data=load(f'backend-sampling/{index}-{name}.json.gz','backend',name,index)
            require(data['WarmupsPerCase']==2 and data['SamplesPerCase']==5,'backend protocol')
            pending={(key,s) for key in MODULES for s in range(5)};times={}
            for row in data['Rows']:
                n,s=row['Module'],row['Index'];require((n,s) in pending,'backend sample coverage');pending.remove((n,s));counters(row)
                codegen=(root/f'backend/{index}-{name}/{n}.codegen.ll').read_text()
                selected=sum('!sharpest.dynamic.append' in f for f in re.findall(r'^define .*?^\}',codegen,re.M|re.S))
                require(row['SelectedFunctions']==selected and (selected>0)==n.startswith('dynamic-'),'backend marker coverage')
                path=root/f'backend/{index}-{name}/{n}-{s}.obj'
                require(row['InputSHA256']==sha(root/f'backend-inputs/{n}.ll') and row['ObjectSHA256']==sha(path) and row['ObjectBytes']==path.stat().st_size>0,'backend artifact')
                hashes.setdefault((name,n),set()).add(row['ObjectSHA256']);times.setdefault(n,[]).append(row['ElapsedTicks']/data['StopwatchFrequency']*1e3)
                if any(row['ManagedCollections']):gc.append(dict(**item,Module=n,SampleIndex=s,Collections=row['ManagedCollections']))
            require(not pending,'missing backend sample')
            for n,values in times.items():medians[name,index,n]=statistics.median(values)
        require(all(len(h)==1 for h in hashes.values()),'nondeterministic backend objects')
        backend_cases=[];groups={}
        for kind in ('scalar','dynamic'):
            keys=[f'{kind}-{n}' for n in SIZES]
            logs=[[math.log(medians['Current',i,n]/medians['NoLate',i,n]) for i in range(7)] for n in keys]
            backend_cases += [dict(Module=n,**bounds(v,8)) for n,v in zip(keys,logs)]
            groups[kind]=bounds([statistics.mean(v[i] for v in logs) for i in range(7)],8)
        result['Backend']=dict(BonferroniFamilySize=8,Cases=backend_cases,Aggregates=groups,BatchesWithManagedCollections=gc,
            ObjectHashes={name:{n:next(iter(hashes[name,n])) for n in MODULES} for name in ('Current','NoLate')},
            ProcessMediansMs={name:[[medians[name,i,n] for i in range(7)] for n in MODULES] for name in ('Current','NoLate')})
    require(len(identities)==(12 if prepared else 54) and len(clocks)==len(runtimes)==1,'worker coverage')
    timeline.sort();require(all(a[1]<=b[0] for a,b in zip(timeline,timeline[1:])),'overlapping workers')
    if not prepared and (root/'analysis.json').exists():require(read(root/'analysis.json')==json.loads(json.dumps(result)),'stored analysis')
    return result


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',type=Path);parser.add_argument('--prepared',action='store_true');parser.add_argument('--save',action='store_true')
    args=parser.parse_args();root=args.directory.resolve();require(not(args.prepared and args.save),'cannot seal partial evidence')
    result=analyze(root,args.worktree.resolve() if args.worktree else None,args.prepared)
    if args.save:
        require(not (root/'archive.json').exists(),'archive already sealed')
        (root/'analysis.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
        (root/'archive.json').write_text(json.dumps(dict(SHA256={p.relative_to(root).as_posix():sha(p) for p in sorted(root.rglob('*')) if p.is_file()}),indent=2)+'\n',encoding='utf-8')
    print(json.dumps(result,ensure_ascii=False,indent=2))
