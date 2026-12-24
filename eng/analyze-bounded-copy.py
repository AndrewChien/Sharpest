"""Replay both bounded-copy suites from frozen binaries, raw outputs and process samples."""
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

IMPLS=('Candidate','Current','Previous','Rust')
COMPARISONS=(('Candidate','Rust'),('Candidate','Current'),('Candidate','Previous'))
SCOPE='Compile-time selected append copy, early empty return and late loop unswitch cleanup; separate fixed-fragment and dynamic-length Rust comparisons. No new process-memory claim.'


def require(condition,message):
    if not condition:raise ValueError(message)


def read(path):
    raw=path.read_bytes()
    return json.loads(gzip.decompress(raw) if path.suffix=='.gz' else raw.decode('utf-8-sig'))


def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()


@lru_cache(None)
def helpers(path):return runpy.run_path(str(path))


def analyze(root,worktree=None,prepared=False,*,scope=SCOPE,full_regression=5616,focused_regression=124):
    if (root/'archive.json').exists():
        seal=read(root/'archive.json')['SHA256']
        require(set(seal)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},'archive coverage')
        for name,value in seal.items():require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/name)==value,'archive: '+name)
    origin=read(root/'origin.json')
    require((origin['PrimaryBaseline'],origin['FullAcceptance'],origin['CompilerChanged'],origin['Scope'])==('Rust',False,True,scope),'scope')
    sources=origin['SourcesSHA256']
    require({'src/Sharpest.Compiler/LlvmEmitter.Text.cs','src/Sharpest.Compiler/NativeLlvm.cs','tests/Sharpest.Compiler.Tests/SmallStringCopyTests.cs',
             'benchmarks/strings/AppendKernels.sp','benchmarks/append-lengths/Kernels.sp','benchmarks/append-lengths/kernels.rs',
             'benchmarks/small-copy/Program.cs','benchmarks/append-lengths/Program.cs','benchmarks/memory-primitives/SmallCopyProbe.cs',
             'eng/analyze-bounded-copy.py','eng/test-bounded-copy-evidence.py','eng/measure-bounded-copy.ps1'}<=sources.keys(),'source coverage')
    for name,value in sources.items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/'sources'/name)==value,'source: '+name)
        if worktree:require(sha(worktree/name)==value,'worktree: '+name)
    fixed=read(root/'baselines/fixed.json')['SHA256'];dynamic=read(root/'baselines/dynamic.json')['SHA256']
    for name in ('benchmarks/small-copy/Program.cs','benchmarks/strings/AppendProbe.cs','benchmarks/memory-primitives/SmallCopyProbe.cs'):
        require(sources[name]==fixed['sources/'+name],'fixed protocol changed')
    for name in ('benchmarks/append-lengths/Program.cs','benchmarks/append-lengths/Kernels.sp','benchmarks/append-lengths/kernels.rs'):
        require(sources[name]==dynamic['sources/'+name],'dynamic protocol changed')
    require(sha(root/'fixed/timing-host/Host.dll')==fixed['timing-host/Host.dll'],'frozen timing host')
    for name,value in sources.items():
        if name.startswith('src/') and name not in ('src/Sharpest.Compiler/LlvmEmitter.Text.cs','src/Sharpest.Compiler/NativeLlvm.cs'):
            require(value==fixed['sources/'+name],'unrelated compiler source changed')
    for name,old in (('Current','Candidate/O2'),('Previous','Current'),('Rust','Rust')):
        require(sha(root/f'fixed/native/{name}/append.dll')==fixed[f'native/{old}/append.dll'],'fixed control')
    for name in IMPLS[1:]:require(sha(root/f'dynamic/native/{name}/O2/length.dll')==dynamic[f'native/{name}/O2/length.dll'],'dynamic control')
    dynamic_matches=(root/'dynamic/native/Candidate/O2/length.dll').read_bytes()==(root/'dynamic/native/Previous/O2/length.dll').read_bytes()
    executable_matches={name:sha(root/f'dynamic/native/Candidate/{name}.exe')==dynamic[f'native/Current/{name}.exe']
                        for name in ('scalar','length1','length16','length17','length257')}
    for label,expected in (('full',full_regression),('focused',focused_regression)):
        counters=next(x for x in ET.parse(root/f'regression/{label}.trx').iter() if x.tag.endswith('Counters')).attrib
        require(int(counters['total'])==int(counters['passed'])==expected and counters['failed']=='0','regression: '+label)
    require('验证通过：构建、回归套件与原生示例。' in (root/'regression/full.log').read_text(encoding='utf-8-sig'),'native examples')
    timing=helpers(root/'sources/eng/analyze-string-append-costs.py')
    lengths=helpers(root/'sources/eng/analyze-append-lengths.py')
    guards=helpers(root/'sources/eng/analyze-small-copy.py')
    PE=helpers(root/'sources/eng/verify-stack-probes.py')['PE']
    identities,timeline,clocks,runtimes=set(),[],set(),set()
    compiler=sha(root/'fixed/host/Sharpest.Compiler.dll')
    require(compiler==sha(root/'dynamic/host/Sharpest.Compiler.dll'),'mixed candidate compiler')
    family=len(COMPARISONS)*(len(timing['CASES'])+len(lengths['CASES'])+2)

    def load(suite,relative,mode,name,index):
        data=read(root/suite/relative)
        host='SmallCopyBench.dll' if suite=='fixed' else 'LengthBench.dll'
        require((data['PrimaryBaseline'],data['FullAcceptance'],data['Mode'],data['Implementation'],data['ProcessIndex'])==('Rust',False,mode,name,index),'worker identity')
        require(data['HostSHA256']==sha(root/suite/'host'/host) and data['CompilerSHA256']==compiler,'worker host')
        require(data['TieredCompilation']==data['TieredPGO']=='0' and data['ServerGC'] is False,'worker configuration')
        identity=data['PID'],data['ProcessStartUtc']
        require(type(data['PID']) is int and data['PID']>0 and identity not in identities,'process identity');identities.add(identity)
        start,recorded,end=(datetime.fromisoformat(data[k]) for k in ('ProcessStartUtc','RecordedAt','CompletedAt'))
        require(all(t.tzinfo is not None for t in (start,recorded,end)) and start<=recorded<end,'worker timestamps');timeline.append((recorded,end))
        require(type(data['StopwatchFrequency']) is int and data['StopwatchFrequency']>0,'worker clock');clocks.add(data['StopwatchFrequency'])
        require(data['HostRuntime'].startswith('.NET '),'worker runtime');runtimes.add(data['HostRuntime'])
        return data

    def bounds(logs):
        distribution=sorted((math.exp(sum(n*x for n,x in zip(counts,logs))/7),w) for counts,w in timing['weights']())
        def at(rank):
            total=0
            for value,weight in distribution:
                total+=weight
                if total>rank:return value
            raise ValueError('quantile')
        return dict(Estimate=math.exp(statistics.mean(logs)),Lower=at(math.floor(.05/family*7**7)),Upper=at(math.ceil((1-.05/family)*7**7)-1))

    result=dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=True,Scope=scope,FullRegressionPassed=full_regression,FocusedPassed=focused_regression,
                BonferroniFamilySize=family,DynamicDllMatchesPrevious=dynamic_matches,ConstantExecutablesMatchCurrent=executable_matches,Suites={})
    for suite in ('fixed','dynamic'):
        stem='append' if suite=='fixed' else 'length'
        def binary(name):return root/suite/'native'/name/('O2/'+stem+'.dll' if name=='Candidate' or suite=='dynamic' else stem+'.dll')
        build=load(suite,'build.json.gz','build','Candidate',-1)
        check=load(suite,'check.json.gz','check','Candidate',-1)
        checked=buffers=0
        if suite=='fixed':
            require([b['Level'] for b in build['Builds']]==[b['Level'] for b in check['Observations']]==['O0','O2'],'build levels')
            for built,observation in zip(build['Builds'],check['Observations']):
                directory=root/suite/'native/Candidate'/built['Level']
                require(built['BinarySHA256']==observation['BinarySHA256']==sha(directory/'append.dll') and built['ObjectSHA256']==sha(directory/'append.obj'),'build identity')
                require(built['GuardSHA256']==observation['GuardSHA256']==sha(directory/'guard.dll'),'guard identity')
                pending={(name,count,kind) for name in timing['EXPORTS'] for count in ((*range(13),16) if name=='self_append' else
                         (*range(130),191,192,193,255,256,257,511,512,513,1024,4096)) for kind in range(4)}
                require(observation['Strings']['Implementation']=='Candidate','check implementation')
                for row in observation['Strings']['Outputs']:
                    case=row['Export'],row['Count'],row['Kind']
                    require(case in pending and row['Actual']==timing['oracle'](*case),'fixed output');pending.remove(case);checked+=1
                require(not pending,'fixed coverage')
                report=observation['Buffers'];require(report['PageBytes']==4096 and report['NullZeroLengthCalls']==1,'guard protocol')
                pending={(n,a,b,side,'separate') for n in guards['LENGTHS'] for a in range(16) for b in range(16) for side in range(2)} | {
                         (n,a,a,side,mode) for n in guards['LENGTHS'] for a in range(16) for side in range(2) for mode in ('following','preceding')}
                for row in report['Rows']:
                    case=row['Length'],row['SourceOffset'],row['DestinationOffset'],row['Side'],row['Mode']
                    require(case in pending and row['SHA256']==guards['expected_buffer'](*case),'guard buffer');pending.remove(case);buffers+=1
                require(not pending,'guard coverage')
        else:
            require(set(build['Binaries'])=={'O0/length.dll','O2/length.dll'}|{c[0]+'.exe' for c in lengths['MEMORY']},'dynamic build coverage')
            for relative,value in build['Binaries'].items():require(sha(root/suite/'native/Candidate'/relative)==value,'dynamic build identity')
            pending={(level,count,length) for level in ('O0','O2') for count in lengths['COUNTS'] for length in lengths['CHECK_LENGTHS']}
            for row in check['Rows']:
                case=row['Level'],row['Count'],row['Length']
                require(case in pending and row['Actual']==lengths['oracle'](*case[1:]) and
                        row['BinarySHA256']==sha(root/suite/f'native/Candidate/{case[0]}/length.dll'),'dynamic output');pending.remove(case);checked+=1
            require(not pending,'dynamic coverage')
            heap=load(suite,'heap.json.gz','heap','Candidate',-1);require(heap['BinarySHA256']==sha(binary('Candidate')),'heap binary')
            pending={(n,l) for l in lengths['LENGTHS'] for n in (0,1,257,4096)} | {(n,l) for _,n,l in lengths['MEMORY'] if n}
            for row in heap['Rows']:
                case=row['Count'],row['Length'];observation=row['Observation']
                require(case in pending and (observation['PrimaryBaseline'],observation['Export'],observation['Count'],observation['Seed'],observation['Output'])==
                        ('Rust','append_length',*case,lengths['oracle'](*case)),'heap output');pending.remove(case)
                for key,value in lengths['heap_oracle'](*case).items():require(observation[key]==value,'heap requests: '+key)
                require(observation['PeakLiveHeapBytes']>=observation['PeakLiveRequestedBytes'],'heap extent')
            require(not pending,'heap coverage')
        images={}
        for name in IMPLS:
            image=PE(binary(name));exports=timing['EXPORTS'] if suite=='fixed' else ('append_length',)
            images[name]=dict(Bytes=len(image.data),Imports=image.imports(),Functions={e:dict(RVA=image.function(image.export(e))[0],Bytes=len(image.function(image.export(e))[1])) for e in exports})
            if name=='Candidate':require(image.imports()==['KERNEL32.DLL'] and image.u32(image.optional+16)!=0,'candidate closure')
        if prepared:
            result['Suites'][suite]=dict(VerifiedOutputs=checked,VerifiedGuardBuffers=buffers,Images=images)
            continue
        order=[]
        for i in range(7):
            sequence=[IMPLS[(i+s)%4] for s in range(4)]
            if i%2:sequence.reverse()
            order += [dict(ProcessIndex=i,Implementation=name) for name in sequence]
        require(read(root/suite/'sampling/order.json')==order,'sampling order')
        cases=timing['CASES'] if suite=='fixed' else lengths['CASES']
        medians={};timed=allocated=collections=0;gc_batches=[]
        for item in order:
            name,index=item['Implementation'],item['ProcessIndex'];data=load(suite,f'sampling/{index}-{name}.json.gz','costs',name,index)
            require(data['BinarySHA256']==sha(binary(name)) and data['WarmupsPerCase']==10 and data['SamplesPerCase']==15,'timing protocol')
            if suite=='fixed':require(data['TimingHostSHA256']==sha(root/'fixed/timing-host/Host.dll'),'timing host')
            pending={(*case,sample) for case in cases for sample in range(15)};times={}
            for row in data['Samples' if suite=='fixed' else 'Rows']:
                case=(row['Export'],row['Count'],row['Kind']) if suite=='fixed' else (row['Count'],row['Length'])
                key=(*case,row['Index']);require(key in pending,'timing coverage');pending.remove(key)
                calls=(2048 if case[1] in (8,257) else 8) if suite=='fixed' else (128 if case[0]==257 else 8)
                oracle=timing['oracle'] if suite=='fixed' else lengths['oracle'];raw=base64.b64decode(row['OutputsLittleEndianBase64'],validate=True)
                require(row['Calls']==calls and len(raw)==calls*4 and all(v[0]==oracle(*case) for v in struct.iter_unpack('<i',raw)),'timed output')
                require(type(row['ElapsedTicks']) is int and row['ElapsedTicks']>0 and type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes']>=0 and
                        len(row['ManagedCollections'])==3 and all(type(v) is int and v>=0 for v in row['ManagedCollections']),'timing counters')
                times.setdefault(case,[]).append(row['ElapsedTicks']/calls/data['StopwatchFrequency']*1e9)
                timed+=calls;allocated+=row['ManagedAllocatedBytes'];collections+=sum(row['ManagedCollections'])
                if any(row['ManagedCollections']):gc_batches.append(dict(**item,Case=case,SampleIndex=row['Index'],Collections=row['ManagedCollections']))
            require(not pending,'missing sample')
            for case,values in times.items():medians[name,index,*case]=statistics.median(values)
        comparisons={}
        for numerator,denominator in COMPARISONS:
            rows,logs=[],[]
            for case in cases:
                values=[math.log(medians[numerator,i,*case]/medians[denominator,i,*case]) for i in range(7)];logs.append(values)
                rows.append(dict(Case=case,**bounds(values)))
            comparisons[numerator+'/'+denominator]=dict(Cases=rows,Aggregate=bounds([statistics.mean(v[i] for v in logs) for i in range(7)]))
        result['Suites'][suite]=dict(VerifiedOutputs=checked,VerifiedGuardBuffers=buffers,VerifiedTimedOutputs=timed,Images=images,Comparisons=comparisons,
                                   ManagedAllocatedBytesInTiming=allocated,ManagedCollectionsInTiming=collections,BatchesWithManagedCollections=gc_batches,
                                   ProcessMediansNsPerCall={name:[[medians[name,i,*case] for i in range(7)] for case in cases] for name in IMPLS})
    require(len(identities)==(5 if prepared else 61) and len(clocks)==len(runtimes)==1,'worker coverage')
    timeline.sort();require(all(a[1]<=b[0] for a,b in zip(timeline,timeline[1:])),'overlapping workers')
    if not prepared and (root/'analysis.json').exists():require(read(root/'analysis.json')==json.loads(json.dumps(result)),'stored analysis')
    return result


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',type=Path);parser.add_argument('--save',action='store_true');parser.add_argument('--prepared',action='store_true')
    args=parser.parse_args();root=args.directory.resolve();require(not(args.prepared and args.save),'cannot seal partial evidence')
    result=analyze(root,args.worktree.resolve() if args.worktree else None,args.prepared)
    if args.save:
        require(not (root/'archive.json').exists(),'archive already sealed')
        (root/'analysis.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
        (root/'archive.json').write_text(json.dumps(dict(SHA256={p.relative_to(root).as_posix():sha(p) for p in sorted(root.rglob('*')) if p.is_file()}),indent=2)+'\n',encoding='utf-8')
    print(json.dumps(result,ensure_ascii=False,indent=2))
