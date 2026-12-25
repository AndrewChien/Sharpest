"""Independently verify reusable checker outcomes, native timing, heaps and paired statistics."""
import argparse
from collections import Counter
from datetime import datetime
from functools import cache, lru_cache
import gzip
import hashlib
import json
import math
from pathlib import Path
import runpy
import statistics
import struct

OLD=runpy.run_path(str(Path(__file__).with_name('analyze-fastenshtein-costs.py')))
PARENT='benchmarks/results/2026-12-25-owned-reusable-fastenshtein-win-x64'
PARENT_SHA='02EDC2462B18F276956742815033A86645F6733B77110B1F653C66FF84E9486C'
SOURCES={'eng/measure-reusable-fastenshtein-costs.py','eng/analyze-reusable-fastenshtein-costs.py',
    'eng/benchmark-tool-state.ps1',
    'benchmarks/fastenshtein/reusable/cost-host/main.rs','eng/measure-fastenshtein-costs.py',
    'eng/analyze-fastenshtein-costs.py','modules/Fastenshtein/ReusableLevenshtein.sp',
    'benchmarks/fastenshtein/reusable/Api.sp','benchmarks/fastenshtein/reusable/kernel.rs',
    'global.json','Directory.Build.props','AGENTS.md','.gitattributes'}
DLLS={'sharpest':('native/release/sharpest.dll',0x1070),
    'rust':('native/release/rust.dll',0x1000),'old-class':('heap/old-class.dll',0x1070)}
LOAD_ORDERS=[[0,1,2],[0,2,1],[1,0,2],[1,2,0],[2,0,1],[2,1,0]]
ROW=struct.Struct('<iiiiqqqqII')
require=OLD['require']
digest=OLD['digest']
read=OLD['read']


@cache
def cases():
    result=[]
    # Historical analyzer independently regenerates code units and a full DP matrix.
    for row in OLD['cases']():
        n,m=len(row['First']),len(row['Second'])
        for rounds in (1,16):
            calls=max(1,min(32768,2000000//max(1,rounds*n*(n+m))))
            result.append(dict(Name=row['Name']+f'-r{rounds}',First=row['First'],Second=row['Second'],
                Calls=calls,Expected=row['Expected'],Rounds=rounds))
    return result


@cache
def bundles():
    timing=struct.pack('<i',40);heap=timing
    for row in cases():
        for text in (row['First'],row['Second']):
            encoded=struct.pack('<i'+'H'*len(text),len(text),*text);timing+=encoded;heap+=encoded
        timing+=struct.pack('<iii',row['Calls'],row['Expected'],row['Rounds'])
        heap+=struct.pack('<ii',row['Rounds'],row['Expected'])
    return timing,heap


@cache
def parent_gate():
    parent=Path(PARENT)
    require(digest((parent/'archive.json').read_bytes())==PARENT_SHA,'changed parent manifest')
    checker=runpy.run_path(str(parent/'sources/eng/verify-reusable-fastenshtein.py'))
    result=checker['verify'](parent)
    require(all(result[k]==v for k,v in dict(FullTests=6933,PriorTests=6920,NewTests=13,FocusedTests=88,
        NativeExamples=30,GateInputs=630,SourceFingerprints=706,ImageFingerprints=52,
        FreshFullCompilerRegression=True,Inputs=262864).items()),'incomplete inherited compiler gate')
    return result,read(parent/'provenance.json'),read(parent/'archive.json')['Files']


def sequence(index):
    state=0x5EED7821+index
    def shuffled(n):
        nonlocal state
        values=list(range(n))
        for i in range(n-1,0,-1):
            state=(1664525*state+1013904223)&0xffffffff;j=state%(i+1)
            values[i],values[j]=values[j],values[i]
        return values
    return [(c,s,side) for s in range(12) for c in shuffled(40) for side in shuffled(3)]


def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(x) for x in logs),'invalid process statistics')
    values=sorted((math.exp(sum(n*x for n,x in zip(p,logs))/7),w) for p,w in OLD['weights']())
    def quantile(rank):
        cumulative=0
        for value,weight in values:
            cumulative+=weight
            if cumulative>rank:return value
        raise ValueError('invalid weighted rank')
    return dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
        BonferroniOneSided95Lower=quantile(math.floor(0.05/42*7**7)),
        BonferroniOneSided95Upper=quantile(math.ceil((1-0.05/42)*7**7)-1))


@lru_cache(maxsize=8)
def decoded(data): return gzip.decompress(data)


def verify(root,worktree=False,overlay=None):
    overlay=overlay or {}
    def raw(name): return overlay[name] if name in overlay else (root/name).read_bytes()
    def load(name): return json.loads(raw(name).decode('utf-8-sig'))
    origin=load('provenance.json')
    scope=dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=False,FreshFullCompilerRegression=False,
        TimingMeasured=True,NativeHeapMeasured=True,ProcessMemoryMeasured=False,BuildCostsMeasured=False,
        GCComparisonMeasured=False,ParentArchive=PARENT,ParentManifestSHA256=PARENT_SHA)
    require(all(origin[k]==v for k,v in scope.items()),'wrong evidence scope')
    inherited,prior,parent_files=parent_gate()
    require(load('inherited.json')==load('preflight/parent-verification.json')==inherited,'inherited gate differs')
    require(set(origin['SourceSHA256'])==SOURCES=={p.relative_to(root/'sources').as_posix() for p in (root/'sources').rglob('*') if p.is_file()},'source set differs')
    for name,value in origin['SourceSHA256'].items():
        require(digest(raw('sources/'+name))==value,'source differs: '+name)
        if name in prior['SourceSHA256']: require(value==prior['SourceSHA256'][name],'inherited code changed')
        if worktree: require(digest(Path(name).read_bytes())==value,'worktree differs: '+name)
    if worktree:
        for name,value in prior['SourceSHA256'].items():
            if not name.endswith('.md'):require(digest(Path(name).read_bytes())==value,'compiler/module drift: '+name)
    images={p.relative_to(root).as_posix() for folder in ('native','host','heap-host') for p in (root/folder).rglob('*') if p.is_file()}
    require(images==set(origin['ImageSHA256']),'image set differs')
    for name,value in origin['ImageSHA256'].items():require(digest(raw(name))==value,'image differs: '+name)
    for name,(source,_) in DLLS.items():
        require(digest(raw(f'native/{name}.dll'))==parent_files[source],'frozen DLL differs')
        OLD['executable_ranges'](raw(f'native/{name}.dll'))
    for path in (root/'heap-host').iterdir():
        require(digest(raw('heap-host/'+path.name))==parent_files['heap-host/'+path.name],'frozen heap host differs')
    host_ranges=OLD['executable_ranges'](raw('host/paired-host.exe'))
    require(load('heap-host/Host.runtimeconfig.json')['runtimeOptions']['framework']==
        dict(name='Microsoft.NETCore.App',version='10.0.10'),'heap host runtime differs')
    require((raw('inputs.bin'),raw('heap-inputs.bin'))==bundles() and load('inputs.json')==cases(),'corpus or matrix oracle differs')
    plan=load('plan.json')
    policy=dict(PrimaryBaseline='Rust',Carrier='Native',Processes=7,Samples=12,Warmups=10,Cases=40,
        ComparisonFamilyPerBaseline=42,Baselines=['Rust','OldClass'],OverallCaseIndices=list(range(40)),
        NonemptyCaseIndices=[i for i in range(40) if i//2 not in (15,16,17)],
        ProcessStatistic='median of 12 paired sample log(SharpestTicks/BaselineTicks)',
        OverallStatistic='equal-weight mean of all 40 case log ratios per process',
        DiagnosticStatistic='equal-weight mean of 34 nonempty case log ratios per process',
        Bootstrap='all 7^7 ordered process resamples; multinomial composition weights',
        Bounds='Bonferroni one-sided 95% lower and upper; 40 cases plus two aggregates per baseline',
        ToolPolicy='only existing nodemode tools at preflight; identical identity and CPU counters across workers required for threshold pass',
        ExploratoryOverallUpperLimit=1.10,ExplainIndividualPointRatioAbove=1.25,
        TimingIncludes='C ABI call, creation/copy, three checked queries per round, final release and output store',
        TimingExcludes='startup, loading, decoding, warmup, heap hooks, validation and serialization',
        CPUCounters='Windows 100 ns units; quantized zeros retained',FullAcceptance=False,
        FreshFullCompilerRegression=False,ProcessMemoryMeasured=False,BuildCostsMeasured=False,GCComparisonMeasured=False)
    require(plan==policy,'predeclared policy differs')
    ready=load('preflight/ready.json')
    require(ready['PlanSHA256']==digest(raw('plan.json')) and ready['InputsSHA256']==digest(raw('inputs.bin')) and
        ready['HostSHA256']==digest(raw('host/paired-host.exe')) and ready['NativeSHA256']==
        {n:digest(raw(f'native/{n}.dll')) for n in DLLS},'sealed inputs/images differ')
    require(set(origin['ToolSnapshotSHA256'])=={'preflight/tools-before.json','preflight/tools-after.json'},'tool snapshots missing')
    for name,value in origin['ToolSnapshotSHA256'].items():require(digest(raw(name))==value,'tool snapshot differs')
    tools_before=load('preflight/tools-before.json');tools_after=load('preflight/tools-after.json')
    require(all(p['NodeFlag'] and p['NodeMode'] and p['CPU100ns']>=0 for p in tools_before),'non-node tool at preflight')
    stable_tools=tools_before==tools_after
    commands=load('commands.json')
    require(commands==origin['Commands'] and all(c['ExitCode']==0 for c in commands) and
        len({c['Log'] for c in commands})==len(commands),'command ledger differs or failed')
    for c in commands:
        require((root/c['Log']).is_file(),'command log missing')
        start,end=(datetime.fromisoformat(c[k]) for k in ('StartedAt','CompletedAt'))
        require(start.tzinfo is not None and end.tzinfo is not None and start<end,'command timestamps invalid')
    require(all(datetime.fromisoformat(a['CompletedAt'])<=datetime.fromisoformat(b['StartedAt']) for a,b in zip(commands,commands[1:])),'commands overlapped')
    workers=[c for c in commands if c['Log'].startswith('timing/')]
    require([c['Log'] for c in workers]==[f'timing/{i}.log' for i in range(7)],'workers missing or reordered')
    require(datetime.fromisoformat(ready['At'])<datetime.fromisoformat(workers[0]['StartedAt']),'policy sealed after timing')
    heaps=[c for c in commands if c['Log'].startswith('heap/')]
    require([c['Log'] for c in heaps]==[f'heap/{n}.json' for n in DLLS] and
        datetime.fromisoformat(workers[-1]['CompletedAt'])<datetime.fromisoformat(heaps[0]['StartedAt']),'heap/timing overlap')
    base=Path(origin['RecordedDirectory']);ids=set();case_logs={};medians={};cpu=Counter();durations=[];metadata=[]
    checked=distance_checks=0
    for index,command in enumerate(workers):
        args=[str(base/'host/paired-host.exe'),*(str(base/f'native/{n}.dll') for n in DLLS),str(base/'inputs.bin'),
            str(index),str(index%6),str(base/f'timing/{index}.bin')]
        require(command['Arguments']==args,'worker invocation differs')
        data=decoded(raw(f'timing/{index}.bin.gz'));require(data[:8]==b'SPREUSE1','worker magic differs')
        size=struct.unpack_from('<I',data,8)[0];meta=json.loads(data[12:12+size])
        require((meta['Carrier'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'],meta['Calibrations'])==
            ('Native',index,LOAD_ORDERS[index%6],10,12,[2,2,2]),'worker policy/calibration differs')
        require(meta['PID']==command['PID'] and meta['PID'] not in ids and meta['TID']>0,'wrong/reused actual process')
        ids.add(meta['PID']);created=meta['ProcessCreationFileTime']/10000000-11644473600
        require(datetime.fromisoformat(command['StartedAt']).timestamp()-0.2<=created<=datetime.fromisoformat(command['CompletedAt']).timestamp(),'creation outside invocation')
        require(meta['Host']==str(base/'host/paired-host.exe') and meta['HostBase']>0 and
            any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host_ranges),'batch address outside host')
        require(meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'CLR carrier or invalid QPC')
        require(len(meta['Modules'])==3 and len({m['Base'] for m in meta['Modules']})==3,'modules overlap or missing')
        for module,(name,(_,rva)) in zip(meta['Modules'],DLLS.items()):
            require(module['Name']=={'sharpest':'Sharpest','rust':'Rust','old-class':'OldClass'}[name] and
                module['Path']==str(base/f'native/{name}.dll') and module['Base']>0 and module['Export']-module['Base']==rva,'actual DLL/path/export differs')
        at=12+size;last=meta['StartQpc'];times={}
        for case,sample,side in sequence(index):
            c,s,impl,count,start,end,tcpu,pcpu,firstcpu,lastcpu=ROW.unpack_from(data,at);at+=ROW.size
            require((c,s,impl,count)==(case,sample,side,cases()[case]['Calls']),'missing/reordered sample')
            require(last<=start<end and tcpu>=0 and pcpu>=0 and firstcpu<4096 and lastcpu<4096,'invalid QPC/CPU sample')
            require(data[at:at+4*count]==bytes(4*count),'wrong full timed checker outcomes');at+=4*count
            last=end;times[case,sample,side]=end-start;checked+=count;distance_checks+=3*count*cases()[case]['Rounds']
            cpu['ThreadZeroSamples']+=tcpu==0;cpu['ProcessZeroSamples']+=pcpu==0
            cpu['ProcessorChangedSamples']+=firstcpu!=lastcpu;cpu['ThreadCPU100ns']+=tcpu;cpu['ProcessCPU100ns']+=pcpu
            durations.append((end-start)/meta['Frequency']*1000)
        require(data[at:at+8]==b'SPREND01' and len(data)==at+20,'worker footer/trailing data differs')
        count,end=struct.unpack_from('<Iq',data,at+8);require(count==1440 and end>=last,'footer count/QPC invalid')
        for case in range(40):
            for side in (1,2):case_logs[index,case,side]=statistics.median(math.log(times[case,s,0]/times[case,s,side]) for s in range(12))
            for side in range(3):medians[index,case,side]=statistics.median(times[case,s,side]/meta['Frequency']*1000 for s in range(12))
        metadata.append(meta)
    results=[]
    for c,row in enumerate(cases()):
        results.append(dict(Case=c,Name=row['Name'],StoredLength=len(row['First']),QueryLength=len(row['Second']),
            Expected=row['Expected'],CallsPerBatch=row['Calls'],Rounds=row['Rounds'],
            ProcessBatchMediansMs={n:[medians[i,c,side] for i in range(7)] for side,n in enumerate(('Sharpest','Rust','OldClass'))},
            PairedProcessLogRatios={n:[case_logs[i,c,side] for i in range(7)] for side,n in ((1,'Rust'),(2,'OldClass'))},
            Ratios={n:bounds([case_logs[i,c,side] for i in range(7)]) for side,n in ((1,'Rust'),(2,'OldClass'))}))
    overall={}
    for side,name in ((1,'Rust'),(2,'OldClass')):
        overall[name]={}
        for aggregate,indices in (('All40',list(range(40))),('Nonempty34',policy['NonemptyCaseIndices'])):
            logs=[statistics.mean(case_logs[i,c,side] for c in indices) for i in range(7)]
            overall[name][aggregate]=dict(PairedProcessLogRatios=logs,**bounds(logs))
    heap_summary={}
    for name in DLLS:
        data=load(f'heap/{name}.json');require(data['SHA256']==digest(raw(f'native/{name}.dll')) and data['Runtime']=='10.0.10','observed heap image/runtime differs')
        require(len(data['Rows'])==40,'heap row count differs')
        for index,(row,case) in enumerate(zip(data['Rows'],cases())):
            n,m=len(case['First']),len(case['Second'])
            require((row['Case'],row['StoredLength'],row['QueryLength'],row['Expected'],row['Rounds'],row['WrongExpected'])==
                (index,n,m,case['Expected'],case['Rounds'],2),'heap descriptor/calibration differs')
            for observed,control in ((row['Calibration'],True),(row['Heap'],False)):
                extra=int(name=='old-class' and not control);blocks=1 if control else 2*int(n>0)+extra
                payload=17 if control else 6*n+32*extra;histogram=Counter()
                if control:histogram['17/0']=1
                else:
                    if n:histogram[f'{2*n}/{0 if name=="rust" else 8}']+=1;histogram[f'{4*n}/8']+=1
                    if extra:histogram['32/8']+=1
                expected=dict(PrimaryBaseline='Rust',Export='iat-control' if control else 'check',Count=17 if control else n,
                    Seed=0 if control else case['Rounds'],Output=0,Allocations=blocks,Frees=blocks,Reallocations=0,
                    TotalRequestedBytes=payload,TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=payload,
                    PeakLiveBlocks=blocks,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram=dict(histogram))
                require(all(observed[k]==v for k,v in expected.items()),'calibrated heap differs')
                require(observed['PeakLiveHeapBytes']>=payload and (blocks>0 or observed['PeakLiveHeapBytes']==0),'HeapSize invalid')
        heap_summary[name]=dict(Cases=40,Allocations=sum(r['Heap']['Allocations'] for r in data['Rows']),
            RequestedBytes=sum(r['Heap']['TotalRequestedBytes'] for r in data['Rows']),
            PeakHeapBytes=[r['Heap']['PeakLiveHeapBytes'] for r in data['Rows']])
    require(heap_summary['sharpest']['PeakHeapBytes']==heap_summary['rust']['PeakHeapBytes'],'HeapSize differs from Rust')
    result=dict(PrimaryBaseline='Rust',FullAcceptance=False,FreshFullCompilerRegression=False,InheritedTests=6933,
        InheritedNativeExamples=30,InheritedGateInputs=630,ParentCoveredFiles=len(parent_files),
        Processes=7,SamplesPerCase=12,TimedRows=10080,NativeCheckerOutcomes=checked,DistanceChecksInsideWrapper=distance_checks,
        CaseCount=40,ComparisonFamilyPerBaseline=42,ExactOrderedBootstrapResamples=7**7,WeightedBootstrapCompositions=1716,
        Overall=overall,Cases=results,CPUCounterSummary=dict(cpu),ProcessMetadata=metadata,HeapObservations=heap_summary,
        BatchMs=dict(Min=min(durations),Median=statistics.median(durations),Max=max(durations)),
        BackgroundToolObservations=dict(Before=tools_before,After=tools_after),BackgroundToolCPUStable=stable_tools,
        ExploratoryRustOverallThresholdPassed=stable_tools and overall['Rust']['All40']['BonferroniOneSided95Upper']<=1.10,
        CasesAboveRustPointRatio125=[r['Name'] for r in results if r['Ratios']['Rust']['GeometricMeanPairedProcessRatio']>1.25],
        ProcessMemoryMeasured=False,BuildCostsMeasured=False,GCComparisonMeasured=False,
        SourceFingerprints=len(SOURCES),ImageFingerprints=len(images))
    if (root/'verification/result.json').exists():
        saved=load('verification/result.json');saved.pop('RejectedDamagedCases',None)
        require(saved==result,'saved statistics differ from recomputation')
    if (root/'archive.json').exists() and not overlay:
        manifest=load('archive.json')['Files']
        require(set(manifest)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file() and p.name!='archive.json'},'archive file set differs')
        for name,value in manifest.items():require(digest(raw(name))==value,'archive differs: '+name)
    return result


def damage_checks(root):
    rejected=[]
    def reject(label,overlay):
        try:verify(root,overlay=overlay)
        except (ValueError,KeyError,TypeError,OSError,struct.error,IndexError,json.JSONDecodeError):rejected.append(label)
        else:raise ValueError('damaged evidence accepted: '+label)
    def change(label,name,action):
        data=read(root/name);action(data);reject(label,{name:json.dumps(data).encode()})
    for key,value in [('PrimaryBaseline','NET'),('FreshFullCompilerRegression',True),('FullAcceptance',True),('ProcessMemoryMeasured',True),('GCComparisonMeasured',True)]:
        change('false '+key,'provenance.json',lambda d,k=key,v=value:d.update({k:v}))
    change('omit empty cases','plan.json',lambda d:d.update(OverallCaseIndices=list(range(30))))
    change('missing parent tests','inherited.json',lambda d:d.update(FullTests=0))
    change('uncalibrated heap','heap/rust.json',lambda d:d['Rows'][0]['Calibration'].update(Allocations=0))
    change('wrong heap flag','heap/sharpest.json',lambda d:d['Rows'][0]['Heap'].update(AllocationHistogram={'16/0':1}))
    change('heap leak','heap/sharpest.json',lambda d:d['Rows'][0]['Heap'].update(RemainingBlocks=1))
    for name in ('sources/benchmarks/fastenshtein/reusable/cost-host/main.rs','native/sharpest.dll','native/rust.dll','native/old-class.dll','inputs.bin'):
        reject('changed '+name,{name:b'changed'})
    name='timing/0.bin.gz';data=decoded((root/name).read_bytes());size=struct.unpack_from('<I',data,8)[0];at=12+size
    def packed(label,action):
        changed=bytearray(data);action(changed);reject(label,{name:gzip.compress(changed,mtime=0)})
    packed('truncated worker',lambda d:d.pop());packed('trailing worker bytes',lambda d:d.extend(b'x'))
    packed('sample order',lambda d:struct.pack_into('<i',d,at+4,99))
    packed('zero elapsed QPC',lambda d:struct.pack_into('<q',d,at+24,struct.unpack_from('<q',d,at+16)[0]))
    packed('negative CPU',lambda d:struct.pack_into('<q',d,at+32,-1))
    packed('wrong checker status',lambda d:struct.pack_into('<i',d,at+ROW.size,1))
    packed('equal-sum wrong statuses',lambda d:struct.pack_into('<ii',d,at+ROW.size,1,-1))
    def meta_change(label,action):
        meta=json.loads(data[12:at]);action(meta);text=json.dumps(meta).encode()
        reject(label,{name:gzip.compress(data[:8]+struct.pack('<I',len(text))+text+data[at:],mtime=0)})
    for label,action in [('wrong PID',lambda d:d.update(PID=0)),('CLR carrier',lambda d:d.update(ClrModuleHandles=[1,0,0])),
        ('wrong load order',lambda d:d.update(LoadOrder=[])),('wrong batch address',lambda d:d.update(LoopEntry=0)),
        ('failed wrong-expected control',lambda d:d.update(Calibrations=[0,0,0])),
        ('wrong DLL export',lambda d:d['Modules'][0].update(Export=0)),('wrong DLL path',lambda d:d['Modules'][1].update(Path='other.dll'))]:
        meta_change(label,action)
    if (root/'verification/result.json').exists():change('wrong saved ratio','verification/result.json',lambda d:d['Overall']['Rust']['All40'].update(GeometricMeanPairedProcessRatio=0.1))
    return rejected


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',action='store_true');parser.add_argument('--damage-checks',action='store_true');parser.add_argument('--save',action='store_true')
    args=parser.parse_args();result=verify(args.directory,args.worktree)
    if args.damage_checks:result['RejectedDamagedCases']=damage_checks(args.directory)
    if args.save:
        target=args.directory/'verification/result.json';target.parent.mkdir(exist_ok=True)
        with target.open('x',encoding='utf-8') as file:json.dump(result,file,indent=2)
    print(json.dumps(result,ensure_ascii=False,indent=2))
