"""Verify complete record outputs and paired process costs against frozen Rust DLLs."""
import argparse
import base64
from datetime import datetime
from functools import cache
import gzip
import hashlib
import json
import math
from pathlib import Path
import runpy
import statistics
import struct

ENG=Path(__file__).resolve().parent
GEN=runpy.run_path(str(ENG/'measure-int32-record-costs.py'))
ORACLE=runpy.run_path(str(ENG/'verify-int32-records.py'))['oracle']
BOUNDS=runpy.run_path(str(ENG/'analyze-variant-pattern-costs.py'))['exact_bounds']
STAGES=('BeforeRead','AfterReadAndPin','AfterLoad','AfterWarmup','AfterWork')
FIELDS=('WorkingSet','PeakWorkingSet','PrivateBytes','PeakPrivateCommit')


def require(condition,message):
    if not condition: raise ValueError(message)


def sha(data): return hashlib.sha256(data).hexdigest().upper()


@cache
def input_bytes(name):
    if name=='empty': return b''
    if name=='memory': return GEN['make_input']('mixed',1048576)
    kind,count=name.rsplit('-',1)
    return GEN['make_input'](kind,int(count))


@cache
def expected(name): return list(ORACLE(input_bytes(name)))


@cache
def parent_gate(parent):
    files=json.loads((parent/'archive.json').read_text(encoding='utf-8-sig'))
    require(set(files)=={p.relative_to(parent).as_posix() for p in parent.rglob('*') if p.is_file()}-{'archive.json'},'incomplete parent archive')
    require(all(sha((parent/name).read_bytes())==value for name,value in files.items()),'changed parent archive')
    return runpy.run_path(str(parent/'sources/eng/verify-int32-records.py'))['verify'](parent)


def analyze(root,parent=None,overlay=None,worktree=False):
    overlay=overlay or {};root=root.resolve()
    def raw(name): return overlay[name] if name in overlay else (root/name).read_bytes()
    def read(name): return json.loads(raw(name).decode('utf-8-sig'))
    origin=read('provenance.json')
    require((origin['PrimaryBaseline'],origin['FullAcceptance'],origin['CompilerChanged'],origin['FreshFullCompilerRegression'])==
            ('Rust',False,False,False),'wrong scope')
    require(origin['TimingProfiles']=={'dev':0,'release':2} and origin['TimingProfile']=='release' and
            (origin['PrimaryNonemptyCases'],origin['ComparisonFamily'],origin['SamplesPerCase'],origin['ProcessesEach'],origin['WarmupsPerCase'])==
            (18,20,12,7,10),'wrong measurement configuration')
    parent=(parent or root/origin['PrimaryArchive']).resolve()
    require(sha((parent/'archive.json').read_bytes())==origin['ParentArchiveSHA256'],'wrong parent archive')
    gate=parent_gate(parent)
    require((gate['Tests'],gate['NativeExamples'],gate['TestedInputs'])==(6666,28,208),'wrong inherited regression')
    own={p.relative_to(root).as_posix() for folder in ('native','host','sources','inputs') for p in (root/folder).rglob('*') if p.is_file()}
    require(set(origin['SHA256'])==own,'incomplete fingerprints')
    required={'sources/eng/'+name for name in ('measure-int32-record-costs.py','analyze-int32-record-costs.py',
        'check-int32-record-costs.py','verify-int32-records.py','verify-ref-local-codegen.py','analyze-variant-pattern-costs.py')}
    required.update('sources/benchmarks/int32-records/cost-host/'+name for name in ('Program.cs','Host.csproj','HeapRecords.cs','packages.lock.json'))
    require(required<=own,'missing measurement tools')
    for name,value in origin['SHA256'].items():
        require(sha(raw(name))==value,'changed source, image or input: '+name)
        if worktree and name.startswith('sources/'):
            require(sha(Path(name[8:]).read_bytes())==value,'worktree differs: '+name)
    if worktree:
        frozen=json.loads((parent/'verification/tested-inputs.json').read_text(encoding='utf-8-sig'))
        require(all(sha(Path(name).read_bytes())==value for name,value in frozen.items()),'compiler/test inputs changed since parent gate')
    for p in (parent/'native').rglob('*'):
        if p.is_file(): require(sha(raw('native/'+p.relative_to(parent/'native').as_posix()))==sha(p.read_bytes()),'changed frozen native product')
    require(read('host/Host.runtimeconfig.json')['runtimeOptions']['framework']=={'name':'Microsoft.NETCore.App','version':'10.0.10'},'wrong required runtime')
    cases=[f'{kind}-{count}' for kind in GEN['KINDS'] for count in GEN['COUNTS']]+['empty']
    descriptors={}
    manifest=read('inputs/manifest.json')
    require([row['Name'] for row in manifest]==cases+['memory'],'wrong input coverage/order')
    for row in manifest:
        name=row['Name'];data=input_bytes(name)
        require(gzip.decompress(raw('inputs/'+name+'.tsv.gz'))==data and row['SHA256']==sha(data),'wrong input content')
        count=1048576 if name=='memory' else 0 if name=='empty' else int(name.rsplit('-',1)[1])
        calls=4096 if name=='empty' else 1 if name=='memory' else 32768//count
        require(row==dict(Name=name,Records=count,Calls=calls,SHA256=sha(data),Expected=expected(name)),'wrong input descriptor/oracle')
        descriptors[name]=row
    commands=origin['Commands']
    logs={'verification/parent.json','tools/restore.txt','tools/build.txt','tools/machine.txt'}
    logs.update(f'tools/costs-{i}-{impl}.txt' for i in range(7) for impl in ('Sharpest','Rust'))
    logs.update(f'tools/heap-{p}-{impl}.txt' for p in ('dev','release') for impl in ('Sharpest','Rust'))
    logs.update(f'tools/memory-{i}-{impl}.txt' for i in range(7) for impl in ('Empty','Sharpest','Rust'))
    require(len(commands)==len(logs) and {c['Log'] for c in commands}==logs and all(c['ExitCode']==0 for c in commands),'incomplete/failed collection commands')
    machine=read('machine.json');overrides=machine['RuntimeOverrides']
    require(overrides.get('DOTNET_TieredCompilation')==overrides.get('DOTNET_TieredPGO')=='0' and
            machine['CPU'] and machine['OS'] and machine['PowerScheme'] and not machine['BusyTools'],'wrong machine/runtime policy')
    identities=set();intervals=[];frequencies=set()
    def load(relative,mode,impl,index,profile='release'):
        data=json.loads(gzip.decompress(raw(relative)))
        require((data['PrimaryBaseline'],data['FullAcceptance'],data['Mode'],data['Implementation'],data['ProcessIndex'])==
                ('Rust',False,mode,impl,index),'wrong worker identity')
        binary=None if impl=='Empty' else origin['SHA256'][f'native/{profile}/{impl.lower()}.dll']
        require(data['BinarySHA256']==binary and data['HostSHA256']==origin['SHA256']['host/Host.dll'],'wrong measured image/host')
        require(data['HostRuntime']=='.NET 10.0.10' and data['HostArchitecture']=='X64' and data['ServerGC'] is False and
                data['RuntimeOverrides']==overrides,'wrong worker runtime')
        start,end=(datetime.fromisoformat(data[k]) for k in ('RecordedAt','CompletedAt'))
        require(start.utcoffset() is not None and end.utcoffset() is not None and start<end,'invalid process interval')
        identity=(data['PID'],start)
        require(type(data['PID']) is int and data['PID']>0 and identity not in identities,'duplicate worker identity')
        identities.add(identity);intervals.append((start,end))
        command=next(c['Arguments'] for c in commands if c['Log']=='tools/'+
            (f'heap-{profile}-{impl}.txt' if mode=='heap' else f'{mode}-{index}-{impl}.txt'))
        require(command[2:3]==[mode] and command[4:6]==[impl,str(index)] and command[-1].replace('\\','/').endswith('/'+relative),'wrong worker command association')
        require((command[3]=='-') if impl=='Empty' else command[3].replace('\\','/').endswith(f'/native/{profile}/{impl.lower()}.dll'),'wrong actual worker DLL')
        return data
    order=[dict(ProcessIndex=i,Implementation=impl) for i in range(7) for impl in (('Sharpest','Rust') if i%2==0 else ('Rust','Sharpest'))]
    require(read('process-sampling/order.json')==order,'wrong timing order')
    medians={};outputs=allocated=0;collections=[0,0,0]
    for item in order:
        i,impl=item['ProcessIndex'],item['Implementation'];worker=load(f'process-sampling/{i}-{impl}.json.gz','costs',impl,i)
        require((worker['WarmupsPerCase'],worker['SamplesPerCase'],worker['StopwatchIsHighResolution'])==(10,12,True),'wrong warmup/sample clock policy')
        frequency=worker['StopwatchFrequency'];require(type(frequency) is int and frequency>0,'wrong clock');frequencies.add(frequency)
        pending={(name,sample) for name in cases for sample in range(12)};times={}
        for row in worker['Samples']:
            key=(row['Name'],row['Index']);require(key in pending,'duplicate or unexpected timed input');pending.remove(key)
            name=key[0];calls=descriptors[name]['Calls']
            require(row['Calls']==calls and base64.b64decode(row['OutputsLittleEndianBase64'],validate=True)==
                    struct.pack('<iiii',*expected(name))*calls,'wrong timed output/call count')
            require(type(row['ElapsedTicks']) is int and row['ElapsedTicks']>0,'invalid duration')
            require(type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes']>=0 and len(row['ManagedCollections'])==3 and
                    all(type(v) is int and v>=0 for v in row['ManagedCollections']),'invalid GC record')
            outputs+=4*calls;allocated+=row['ManagedAllocatedBytes'];collections=[a+b for a,b in zip(collections,row['ManagedCollections'])]
            times.setdefault(name,[]).append(row['ElapsedTicks']*1000/frequency)
        require(not pending,'missing timed input')
        for name,values in times.items(): medians[impl,i,name]=statistics.median(values)
    results=[];log_rows=[]
    for name in cases:
        logs=[math.log(medians['Sharpest',i,name]/medians['Rust',i,name]) for i in range(7)]
        if name!='empty': log_rows.append(logs)
        results.append(dict(Name=name,InputBytes=len(input_bytes(name)),CallsPerBatch=descriptors[name]['Calls'],
            ProcessMediansMs={impl:[medians[impl,i,name] for i in range(7)] for impl in ('Sharpest','Rust')},SharpestOverRust=BOUNDS(logs,20)))
    geometric=BOUNDS([statistics.mean(row[i] for row in log_rows) for i in range(7)],20)
    heap_rows=0;calibrations=0
    zero=dict(Allocations=0,Frees=0,Reallocations=0,TotalRequestedBytes=0,TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=0,
              PeakLiveHeapBytes=0,PeakLiveBlocks=0,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={})
    for profile in ('dev','release'):
        for impl in ('Sharpest','Rust'):
            worker=load(f'heap/{profile}-{impl}.json.gz','heap',impl,0,profile)
            require([row['Name'] for row in worker['Rows']]==cases+['memory'],'wrong heap inputs')
            for row in worker['Rows']:
                name=row['Name'];result=row['Result'];length=len(input_bytes(name));heap_rows+=1
                require(row['Length']==length and row['SHA256']==sha(input_bytes(name)) and result['Values']==expected(name),'wrong heap output/input')
                if impl=='Sharpest':
                    require(result==dict(Method='NoAllocatorImports',ImportedAllocatorSlots=0,Values=expected(name),Calibration=None,Heap=None),'wrong import-only evidence')
                else:
                    require(result['Method']=='PatchedModuleIAT' and result['ImportedAllocatorSlots']==3,'wrong allocator hook scope')
                    c=result['Calibration'];require(c['Allocations']==c['Frees']==c['Reallocations']==1 and c['TotalRequestedBytes']==17 and
                        c['TotalResizeRequestedBytes']==c['PeakLiveRequestedBytes']==33 and c['PeakLiveBlocks']==1 and c['PeakLiveHeapBytes']>=33 and
                        c['RemainingBlocks']==c['RemainingRequestedBytes']==0 and c['AllocationHistogram']=={'17/0':1},'inactive heap hooks')
                    require(result['Heap']==dict(PrimaryBaseline='Rust',Export='summarize',Count=length,Seed=0,Output=expected(name)[1],**zero),'unexpected parser heap calls')
                    calibrations+=1
    memory_order=[dict(ProcessIndex=i,Implementation=('Empty','Sharpest','Rust')[(i+step)%3]) for i in range(7) for step in range(3)]
    require(read('memory/order.json')==memory_order,'wrong memory order')
    memory={}
    for item in memory_order:
        i,impl=item['ProcessIndex'],item['Implementation'];row=load(f'memory/{i}-{impl}.json.gz','memory',impl,i)['Observation']
        values=None if impl=='Empty' else expected('memory')
        require((row['Name'],row['Length'],row['SHA256'],row['Warmups'],row['WarmupValues'],row['Values'])==
                ('memory',len(input_bytes('memory')),sha(input_bytes('memory')),1,values,values),'wrong memory workload/output')
        require([s['Stage'] for s in row['Snapshots']]==list(STAGES),'wrong memory stages')
        peak_ws=peak_commit=0
        for s in row['Snapshots']:
            require(all(type(s[f]) is int and s[f]>0 for f in FIELDS),'invalid memory counters')
            require(s['PeakWorkingSet']>=max(peak_ws,s['WorkingSet']) and s['PeakPrivateCommit']>=max(peak_commit,s['PrivateBytes']),'impossible process peak')
            peak_ws,peak_commit=s['PeakWorkingSet'],s['PeakPrivateCommit']
            for field in FIELDS: memory.setdefault((impl,s['Stage'],field),[]).append(s[field])
    require(len(frequencies)==1 and all(a[1]<=b[0] for a,b in zip(intervals,intervals[1:])),'overlapping/reordered processes or mixed clocks')
    return dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=False,FreshFullCompilerRegression=False,
        ParentRegression=dict(Tests=6666,NativeExamples=28,TestedInputs=208),VerifiedFingerprints=len(own),
        IndependentTimingProcesses=14,TimedCases=19,PrimaryNonemptyCases=18,TimedBatches=14*19*12,CheckedScalarOutputs=outputs,
        ComparisonFamily=20,ExactBootstrapResamples=7**7,ManagedAllocatedBytesDuringTimedCalls=allocated,ManagedCollectionsDuringTimedCalls=collections,
        Results=results,GeometricMean=geometric,RustExploratoryGeometricGatePassed=geometric['BonferroniOneSided95Upper']<=1.10,
        HeapObservedInputs=heap_rows,PositiveIATControls=calibrations,IndependentMemoryProcesses=21,MemoryInputBytes=len(input_bytes('memory')),
        ProcessMemoryMedians={impl:{stage:{field:statistics.median(memory[impl,stage,field]) for field in FIELDS} for stage in STAGES} for impl in ('Empty','Sharpest','Rust')},
        Scope='18 nonempty cases plus empty-call diagnostic; four calls/rescans per summary; one Windows x64 host. Timed GC events retained. Input/IO/pin/load/startup excluded from timing. Process memory includes .NET, input and images; no full-language, GC-speed or build-speed acceptance.')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--save',action='store_true');parser.add_argument('--worktree',action='store_true')
    args=parser.parse_args();result=analyze(args.directory,worktree=args.worktree)
    if args.save:
        with (args.directory/'analysis.json').open('x',encoding='utf-8') as file: json.dump(result,file,indent=2)
    print(json.dumps(result,indent=2))
