"""Verify paired native/delegate/calli records, CPU counters and actual loaded addresses."""
import argparse
from datetime import datetime,timezone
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
BOUNDS=runpy.run_path(str(ENG/'analyze-variant-pattern-costs.py'))['exact_bounds']
ROW=struct.Struct('<iiiiqqqIIqiiii')
MODES=('delegate','calli','native')


def require(condition,message):
    if not condition:raise ValueError(message)


def sha(data):return hashlib.sha256(data).hexdigest().upper()


@cache
def parent_check(parent):
    manifest=json.loads((parent/'archive.json').read_text(encoding='utf-8-sig'))
    require(set(manifest)=={p.relative_to(parent).as_posix() for p in parent.rglob('*') if p.is_file()}-{'archive.json'},'incomplete parent')
    require(all(sha((parent/name).read_bytes())==value for name,value in manifest.items()),'parent bytes changed')
    return runpy.run_path(str(parent/'sources/eng/check-int32-record-costs.py'))['verify'](parent)


def shuffled(count,state):
    result=list(range(count))
    for i in range(count-1,0,-1):
        state=(state*1664525+1013904223)%2**32;j=state%(i+1)
        result[i],result[j]=result[j],result[i]
    return result,state


def row_order(index,carrier):
    state=0x5EED7811+index
    for sample in range(12):
        cases,state=shuffled(19,state)
        for case in cases:
            operations,state=shuffled(4 if carrier=='DotNet' else 2,state)
            for operation in operations:
                yield case,sample,operation//2 if carrier=='DotNet' else 2,operation%2


def parse_worker(raw,cases,carrier,index):
    require(raw[:8]==b'SPPAIR01','bad worker magic')
    length=struct.unpack_from('<I',raw,8)[0];position=12+length
    require(position<len(raw),'missing worker metadata')
    metadata=json.loads(raw[12:position]);rows=[]
    for identity in row_order(index,carrier):
        fields=ROW.unpack_from(raw,position);position+=ROW.size
        require(fields[:4]==identity,'wrong/duplicate/reordered paired sample')
        case,sample,mode,impl,wall,thread,process,cpu0,cpu1,allocated,g0,g1,g2,count=fields
        require(wall>0 and thread>=0 and process>=0,'invalid clock/CPU count')
        if carrier=='DotNet':require(allocated>=0 and min(g0,g1,g2)>=0,'invalid managed counters')
        else:require((allocated,g0,g1,g2)==(-1,-1,-1,-1),'native host has managed-counter claim')
        c=cases[case];require(count==c['Calls']*2*4,'wrong paired call count')
        size=count*4;data=raw[position:position+size];position+=size
        require(data==struct.pack('<iiii',*c['Expected'])*(c['Calls']*2),'wrong paired output')
        rows.append(dict(Case=case,Sample=sample,Mode=MODES[mode],Implementation=('Sharpest','Rust')[impl],Wall=wall,
            ThreadCPU=thread,ProcessCPU=process,CPUStart=cpu0,CPUEnd=cpu1,ManagedBytes=allocated,GC=[g0,g1,g2],Scalars=count))
    require(raw[position:position+8]==b'SPEND001','missing worker footer');position+=8
    count,end=struct.unpack_from('<Iq',raw,position);position+=12
    require(count==len(rows) and position==len(raw),'incomplete/trailing worker bytes')
    return metadata,rows,end


def analyze(root,worktree=False,overlay=None):
    root=root.resolve();overlay=overlay or {}
    def raw(name):return overlay[name] if name in overlay else (root/name).read_bytes()
    def read(name):return json.loads(raw(name).decode('utf-8-sig'))
    origin=read('provenance.json')
    require((origin['PrimaryBaseline'],origin['FullAcceptance'],origin['CompilerChanged'],origin['FreshFullCompilerRegression'])==
        ('Rust',False,False,False),'wrong scope')
    require((origin['PrimaryMode'],origin['Modes'],origin['SamplesPerCase'],origin['ProcessesEachCarrier'],origin['ComparisonFamily'],origin['CallsScale'])==
        ('native',list(MODES),12,7,60,2),'wrong paired policy')
    parent=(root/origin['PrimaryArchive']).resolve()
    require(sha((parent/'archive.json').read_bytes())==origin['ParentArchiveSHA256'],'wrong parent')
    previous=parent_check(parent)
    require(previous['CheckedScalarOutputs']==19529664 and previous['RustExploratoryGeometricGatePassed'] is False,'wrong inherited cost batch')
    files={p.relative_to(root).as_posix() for folder in ('sources','native','dotnet','native-host') for p in (root/folder).rglob('*') if p.is_file()}
    require(set(origin['SHA256'])==files,'missing source/host/image provenance')
    required={'sources/eng/'+name for name in ('measure-record-pairs.py','analyze-record-pairs.py','check-record-pairs.py','analyze-variant-pattern-costs.py')}
    required.update('sources/benchmarks/int32-records/paired-host/'+name for name in ('Program.cs','main.rs','Host.csproj','packages.lock.json'))
    require(required<=files,'missing paired host sources')
    for name,value in origin['SHA256'].items():
        require(sha(raw(name))==value,'changed paired source/host/image: '+name)
        if worktree and name.startswith('sources/'):require(sha(Path(name[8:]).read_bytes())==value,'paired worktree differs')
    if worktree:
        runpy.run_path(str(parent/'sources/eng/analyze-int32-record-costs.py'))['analyze'](parent,worktree=True)
    for impl in ('sharpest','rust'):
        require(sha(raw(f'native/{impl}.dll'))==sha((parent/f'native/release/{impl}.dll').read_bytes()),'changed frozen parser DLL')
    native_host=raw('native-host/paired.exe');pe=struct.unpack_from('<I',native_host,0x3c)[0];optional=pe+24
    require(struct.unpack_from('<H',native_host,pe+4)[0]==0x8664 and struct.unpack_from('<H',native_host,optional)[0]==0x20b and
        struct.unpack_from('<II',native_host,optional+224)==(0,0),'native carrier architecture/CLR directory differs')
    require(read('dotnet/Host.runtimeconfig.json')['runtimeOptions']['framework']=={'name':'Microsoft.NETCore.App','version':'10.0.10'},'wrong .NET requirement')
    cases=[row for row in json.loads((parent/'inputs/manifest.json').read_text()) if row['Name']!='memory']
    require(read('cases.json')==cases and len(cases)==19,'wrong paired input descriptors')
    bundle=bytearray(struct.pack('<i',19))
    for c in cases:
        data=gzip.decompress((parent/f"inputs/{c['Name']}.tsv.gz").read_bytes())
        bundle+=struct.pack('<ii4i',len(data),c['Calls']*2,*c['Expected'])+data
    require(gzip.decompress(raw('inputs.bin.gz'))==bundle,'paired input bundle differs')
    commands=origin['Commands'];worker_commands=[c for c in commands if 'Worker' in c]
    expected_logs={'verification/parent.json','tools/restore.txt','tools/dotnet-build.txt','tools/rust-version.txt','tools/native-build.txt','tools/machine.txt'}
    expected_logs.update(f'tools/worker-{i}-{carrier}.txt' for i in range(7) for carrier in ('DotNet','Native'))
    require(len(commands)==len(expected_logs) and {c['Log'] for c in commands}==expected_logs and all(c['ExitCode']==0 for c in commands),'incomplete/failed paired commands')
    rust=raw('tools/rust-version.txt').decode('utf-8-sig')
    require('release: 1.98.1' in rust and 'LLVM version: 22.1.8' in rust,'wrong native-host compiler')
    build=next(c['Arguments'] for c in commands if c['Log']=='tools/native-build.txt')
    require('opt-level=2' in build and 'panic=abort' in build and 'target-cpu=x86-64' in build,'wrong native-host options')
    machine=read('machine.json');overrides=machine['RuntimeOverrides']
    require(machine['CPU'] and machine['OS'] and machine['PowerScheme'] and not machine['BusyTools'] and
        overrides.get('DOTNET_TieredCompilation')==overrides.get('DOTNET_TieredPGO')=='0','wrong paired machine policy')
    cpus=sum(c['NumberOfLogicalProcessors'] for c in machine['CPU'])
    order=[dict(ProcessIndex=i,Carrier=carrier,LoadOrder=i%2) for i in range(7)
        for carrier in (('DotNet','Native') if i%2==0 else ('Native','DotNet'))]
    require(read('order.json')==order and len(worker_commands)==14,'wrong carrier process order')
    frequencies=set();identities=set();intervals=[];measurements={};addresses=[];scalars=allocated=migrated=zero_thread=0;gc=[0,0,0]
    for item in order:
        index,carrier=item['ProcessIndex'],item['Carrier'];name=f'workers/{index}-{carrier}.bin.gz'
        command=next(c for c in worker_commands if c['Worker']==name)
        meta,rows,end=parse_worker(gzip.decompress(raw(name)),cases,carrier,index)
        require((meta['Carrier'],meta['ProcessIndex'],meta['LoadOrder'],meta['PID'],meta['Warmups'],meta['Samples'],meta['CallsScale'])==
            (carrier,index,index%2,command['PID'],10,12,2),'wrong paired worker identity')
        creation=meta['ProcessCreationFileTime'];identity=(meta['PID'],creation)
        require(type(meta['PID']) is int and meta['PID']>0 and type(meta['TID']) is int and meta['TID']>0 and identity not in identities,'duplicate/invalid paired process')
        identities.add(identity)
        begin,finish=(datetime.fromisoformat(command[k]) for k in ('StartedAt','EndedAt'))
        created=datetime.fromtimestamp((creation-116444736000000000)/10000000,timezone.utc)
        require(begin.utcoffset() is not None and finish.utcoffset() is not None and begin<finish and
            begin.timestamp()-.1<=created.timestamp()<=finish.timestamp()+.1,'wrong process creation/interval')
        intervals.append((begin,finish))
        require(type(meta['Frequency']) is int and meta['Frequency']>0 and meta['StartQpc']>0 and end>meta['StartQpc'],'invalid paired clock')
        frequencies.add(meta['Frequency'])
        if carrier=='DotNet':require(meta['Runtime']=='.NET 10.0.10' and meta['ServerGC'] is False and meta['RuntimeOverrides']==overrides,'wrong paired CLR policy')
        else:require(meta['Runtime']=='Rust native host' and meta['ServerGC'] is None and meta['RuntimeOverrides'] is None,'wrong native carrier policy')
        normalize=lambda s:s.replace('\\','/').lower()
        expected_host='dotnet/Host.dll' if carrier=='DotNet' else 'native-host/paired.exe'
        require(normalize(meta['Host']).endswith('/'+expected_host.lower()),'wrong worker host path')
        args=command['Arguments'];offset=2 if carrier=='DotNet' else 1
        require(normalize(args[offset-1]).endswith('/'+expected_host.lower()) and
            [normalize(args[offset+j]).endswith('/native/'+impl+'.dll') for j,impl in enumerate(('sharpest','rust'))]==[True,True] and
            args[offset+3:offset+5]==[str(index),str(index%2)],'wrong paired invocation')
        require([m['Name'] for m in meta['Modules']]==['Sharpest','Rust'],'wrong loaded-module set')
        for m in meta['Modules']:
            require(type(m['Base']) is int and m['Base']>0 and m['Base']%4096==0 and m['Export']-m['Base']==4096 and
                normalize(m['Path'])==normalize(args[offset+(0 if m['Name']=='Sharpest' else 1)]),'wrong actual loaded module/export address')
        modes=['delegate','calli'] if carrier=='DotNet' else ['native']
        require([l['Mode'] for l in meta['Loops']]==modes and all(type(l['Entry']) is int and l['Entry']>0 for l in meta['Loops']) and
            len({l['Entry'] for l in meta['Loops']})==len(modes),'wrong measured-loop entries')
        addresses.append(dict(Carrier=carrier,ProcessIndex=index,LoadOrder=index%2,PID=meta['PID'],TID=meta['TID'],Modules=meta['Modules'],Loops=meta['Loops']))
        for row in rows:
            require(0<=row['CPUStart']<cpus and 0<=row['CPUEnd']<cpus,'invalid sampled CPU number')
            key=(row['Mode'],index,row['Case'],row['Sample'],row['Implementation']);require(key not in measurements,'duplicate paired observation')
            measurements[key]=row|dict(Ms=row['Wall']*1000/meta['Frequency']);scalars+=row['Scalars']
            migrated+=row['CPUStart']!=row['CPUEnd'];zero_thread+=row['ThreadCPU']==0
            if carrier=='DotNet':allocated+=row['ManagedBytes'];gc=[a+b for a,b in zip(gc,row['GC'])]
    require(len(frequencies)==1 and all(a[1]<=b[0] for a,b in zip(intervals,intervals[1:])),'overlapping/reordered paired workers')
    results={}
    for mode in MODES:
        log_cases=[];out=[]
        for c,case in enumerate(cases):
            logs=[];cpu_ratios=[];medians={impl:[] for impl in ('Sharpest','Rust')}
            for index in range(7):
                sides={impl:[measurements[mode,index,c,s,impl] for s in range(12)] for impl in ('Sharpest','Rust')}
                logs.append(statistics.median(math.log(a['Wall']/b['Wall']) for a,b in zip(sides['Sharpest'],sides['Rust'])))
                cpu={impl:sum(r['ThreadCPU'] for r in sides[impl]) for impl in sides}
                cpu_ratios.append(cpu['Sharpest']/cpu['Rust'] if min(cpu.values())>0 else None)
                for impl in sides:medians[impl].append(statistics.median(r['Ms'] for r in sides[impl]))
            if case['Name']!='empty':log_cases.append(logs)
            out.append(dict(Name=case['Name'],CallsPerBatch=case['Calls']*2,SharpestOverRust=BOUNDS(logs,60),
                ProcessMedianMs=medians,PairedProcessRatios=[math.exp(v) for v in logs],ThreadCPUProcessRatios=cpu_ratios))
        geometric=BOUNDS([statistics.mean(row[i] for row in log_cases) for i in range(7)],60)
        results[mode]=dict(Results=out,NonemptyGeometricMean=geometric,
            RustExploratoryGeometricGatePassed=geometric['BonferroniOneSided95Upper']<=1.10)
    return dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=False,FreshFullCompilerRegression=False,
        ParentRegression=previous['ParentRegression'],PreviousNonemptyGeometricMean=previous['GeometricMean'],
        VerifiedFingerprints=len(files),IndependentDotNetProcesses=7,IndependentNativeProcesses=7,PairedModes=list(MODES),
        SampleRows=len(measurements),CheckedScalarOutputs=scalars,ComparisonFamily=60,ExactBootstrapResamples=7**7,
        ManagedAllocatedBytes=allocated,ManagedCollections=gc,RowsWithCPUMigration=migrated,RowsWithZeroThreadCPU=zero_thread,
        PrimaryMode='native',ByMode=results,LoadedAddresses=addresses,
        Scope='19 cases, one Windows x64 host, four C ABI rescans per summary; native direct calls are primary, CLR delegate/calli diagnose adoption boundary. CPU is scheduled time, quantized and includes counter-boundary overhead. Managed loop entries may be precode, not interop-stub body addresses. No new memory/build/GC-speed/full-language acceptance.')


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path);p.add_argument('--worktree',action='store_true');p.add_argument('--save',action='store_true')
    args=p.parse_args();result=analyze(args.directory,args.worktree)
    if args.save:
        with (args.directory/'analysis.json').open('x',encoding='utf-8') as file:json.dump(result,file,indent=2)
    print(json.dumps(result,indent=2))
