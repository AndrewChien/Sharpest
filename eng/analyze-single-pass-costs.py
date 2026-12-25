"""Replay once/legacy costs, complete scalar outputs, native memory and inherited gate."""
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
PAIRS=runpy.run_path(str(ENG/'analyze-record-pairs.py'))
GEN=runpy.run_path(str(ENG/'measure-single-pass-costs.py'))
require=PAIRS['require'];BOUNDS=PAIRS['BOUNDS'];ROW=PAIRS['ROW'];MODES=PAIRS['MODES']
STAGES=('BeforeRead','AfterRead','AfterLoad','AfterWarmup','AfterWork')
FIELDS=('WorkingSet','PeakWorkingSet','PrivateBytes','PeakPrivateCommit')


def sha(data):return hashlib.sha256(data).hexdigest().upper()


@cache
def parent_check(parent):
    manifest=json.loads((parent/'archive.json').read_text(encoding='utf-8-sig'))
    require(set(manifest)=={p.relative_to(parent).as_posix() for p in parent.rglob('*') if p.is_file()}-{'archive.json'},'incomplete parent')
    require(all(sha((parent/n).read_bytes())==v for n,v in manifest.items()),'parent bytes changed')
    return runpy.run_path(str(parent/'sources/eng/verify-copyout-records.py'))['verify'](parent)


@cache
def descriptors():
    rows=[];bundle=bytearray(struct.pack('<i',19));inputs={}
    cases=[(f'{kind}-{n}',kind,n,32768//n) for kind in GEN['GEN']['KINDS'] for n in GEN['GEN']['COUNTS']]+[('empty','empty',0,4096),('memory','mixed',1048576,1)]
    for name,kind,n,calls in cases:
        data=b'' if kind=='empty' else GEN['GEN']['make_input'](kind,n);expected=list(GEN['ORACLE'](data));inputs[name]=data
        rows.append(dict(Name=name,Records=n,Calls=calls,SHA256=sha(data),Expected=expected))
        if name!='memory':bundle+=struct.pack('<ii4i',len(data),calls*2,*expected)+data
    return rows,bytes(bundle),inputs


def analyze(root,worktree=False,overlay=None):
    root=root.resolve();overlay=overlay or {}
    def raw(name):return overlay[name] if name in overlay else (root/name).read_bytes()
    def read(name):return json.loads(raw(name).decode('utf-8-sig'))
    origin=read('provenance.json')
    require((origin['PrimaryBaseline'],origin['FullAcceptance'],origin['CompilerChanged'],origin['FreshFullCompilerRegression'])==('Rust',False,False,False),'wrong scope')
    require((origin['PrimaryMode'],origin['PrimaryInterface'],origin['Interfaces'],origin['Modes'],origin['SamplesPerCase'],
        origin['ProcessesEachGroup'],origin['RustComparisonFamily'],origin['ProtocolComparisonFamily'],origin['CallsScale'])==
        ('native','once',['once','legacy'],list(MODES),12,7,120,120,2),'wrong measurement policy')
    parent=(root/origin['PrimaryArchive']).resolve()
    require(sha((parent/'archive.json').read_bytes())==origin['ParentArchiveSHA256'],'wrong parent')
    gate=parent_check(parent)
    require((gate['Tests'],gate['NativeExamples'],gate['TestedInputs'])==(6684,28,210),'wrong inherited regression')
    if worktree:
        before=json.loads((parent/'verification/tested-inputs.json').read_text(encoding='utf-8-sig'))
        require(all(sha(Path(n).read_bytes())==v for n,v in before.items()),'compiler/test inputs changed')
    own={p.relative_to(root).as_posix() for folder in ('sources','native','dotnet','native-host','inputs') for p in (root/folder).rglob('*') if p.is_file()}
    require(set(origin['SHA256'])==own and {'sources/'+n for n in GEN['SOURCES']}<=own,'incomplete fingerprints')
    for name,value in origin['SHA256'].items():
        require(sha(raw(name))==value,'changed source/image/input: '+name)
        if worktree and name.startswith('sources/'):require(sha(Path(name[8:]).read_bytes())==value,'worktree differs: '+name)
    for impl in ('sharpest','rust'):require(raw(f'native/{impl}.dll')==(parent/f'native/release/{impl}.dll').read_bytes(),'changed frozen DLL')
    image=raw('native-host/paired.exe');pe=struct.unpack_from('<I',image,0x3c)[0]
    require(struct.unpack_from('<H',image,pe+4)[0]==0x8664 and struct.unpack_from('<H',image,pe+24)[0]==0x20b and
        struct.unpack_from('<II',image,pe+24+224)==(0,0),'wrong native host architecture/runtime')
    require(read('dotnet/Host.runtimeconfig.json')['runtimeOptions']['framework']=={'name':'Microsoft.NETCore.App','version':'10.0.10'},'wrong .NET requirement')
    manifest,bundle,inputs=descriptors();cases=manifest[:-1]
    require(read('inputs/manifest.json')==manifest and gzip.decompress(raw('inputs.bin.gz'))==bundle,'wrong inputs or calls')
    for name,data in inputs.items():require(gzip.decompress(raw(f'inputs/{name}.tsv.gz'))==data,'wrong input bytes')
    commands=origin['Commands'];require(commands==read('commands.json'),'command journal differs')
    order=[];pairs=[('once','Native'),('once','DotNet'),('legacy','Native'),('legacy','DotNet')]
    for i in range(7):
        offset=i%4
        order.extend(dict(ProcessIndex=i,Interface=interface,Carrier=carrier,LoadOrder=i%2) for interface,carrier in pairs[offset:]+pairs[:offset])
    memory_order=[dict(ProcessIndex=i,Implementation=('Empty','Sharpest','Rust')[(i+step)%3]) for i in range(7) for step in range(3)]
    require(read('order.json')==order and read('memory/order.json')==memory_order,'wrong worker order')
    logs={'verification/parent.json','tools/restore.txt','tools/dotnet-build.txt','tools/rust-version.txt','tools/native-build.txt','tools/machine.txt'}
    logs.update(f"tools/{r['ProcessIndex']}-{r['Interface']}-{r['Carrier']}.txt" for r in order)
    logs.update(f"tools/memory-{r['ProcessIndex']}-{r['Implementation']}.txt" for r in memory_order)
    require(len(commands)==len(logs) and {c['Log'] for c in commands}==logs and all(c['ExitCode']==0 for c in commands),'incomplete/failed commands')
    worker_commands=[c for c in commands if 'Worker' in c]
    workers=[f"workers/{r['ProcessIndex']}-{r['Interface']}-{r['Carrier']}.bin.gz" for r in order]+[
        f"memory/{r['ProcessIndex']}-{r['Implementation']}.json" for r in memory_order]
    require([c['Worker'] for c in worker_commands]==workers,'wrong actual execution order')
    rust=raw('tools/rust-version.txt').decode('utf-8-sig')
    build=next(c['Arguments'] for c in commands if c['Log']=='tools/native-build.txt')
    require('release: 1.98.1' in rust and 'LLVM version: 22.1.8' in rust and all(n in build for n in ('opt-level=2','panic=abort','target-cpu=x86-64')),'wrong host compiler')
    machine=read('machine.json');overrides=machine['RuntimeOverrides'];cpus=sum(c['NumberOfLogicalProcessors'] for c in machine['CPU'])
    require(machine['OS'] and machine['PowerScheme'] and not machine['BusyTools'] and
        overrides.get('DOTNET_TieredCompilation')==overrides.get('DOTNET_TieredPGO')=='0','wrong host policy')
    identities=set();intervals=[];frequencies=set();measurements={};addresses=[];scalars=allocated=migrated=zero_thread=0;gc=[0,0,0]
    normalize=lambda s:s.replace('\\','/').lower()
    def identity(meta,command):
        creation=meta['ProcessCreationFileTime'];key=(meta['PID'],creation)
        require(type(meta['PID']) is int and meta['PID']>0 and meta['PID']==command['PID'] and key not in identities,'wrong/duplicate PID')
        identities.add(key)
        begin,finish=(datetime.fromisoformat(command[k]) for k in ('StartedAt','EndedAt'))
        created=datetime.fromtimestamp((creation-116444736000000000)/10000000,timezone.utc)
        require(begin.utcoffset() is not None and finish.utcoffset() is not None and begin<finish and
            begin.timestamp()-.1<=created.timestamp()<=finish.timestamp()+.1,'wrong process interval')
        intervals.append((begin,finish))
    for item in order:
        index,interface,carrier=(item[k] for k in ('ProcessIndex','Interface','Carrier'))
        name=f'workers/{index}-{interface}-{carrier}.bin.gz';command=next(c for c in worker_commands if c['Worker']==name)
        meta,rows,end=PAIRS['parse_worker'](gzip.decompress(raw(name)),cases,carrier,index);identity(meta,command)
        require((meta['Carrier'],meta['Interface'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'],meta['CallsScale'])==
            (carrier,interface,index,index%2,10,12,2),'wrong timing worker')
        require(type(meta['TID']) is int and meta['TID']>0 and type(meta['Frequency']) is int and meta['Frequency']>0 and end>meta['StartQpc']>0,'wrong timing clock/thread')
        frequencies.add(meta['Frequency'])
        if carrier=='DotNet':require(meta['Runtime']=='.NET 10.0.10' and meta['ServerGC'] is False and meta['RuntimeOverrides']==overrides,'wrong CLR policy')
        else:require(meta['Runtime']=='Rust native host' and meta['ServerGC'] is None and meta['RuntimeOverrides'] is None,'wrong native runtime')
        args=command['Arguments'];offset=2 if carrier=='DotNet' else 1;host='dotnet/Host.dll' if carrier=='DotNet' else 'native-host/paired.exe'
        require(normalize(meta['Host']).endswith('/'+host.lower()) and normalize(args[offset-1]).endswith('/'+host.lower()) and
            args[offset+3:offset+5]==[str(index),str(index%2)] and ('--single-pass' in args)==(interface=='once'),'wrong timing invocation')
        require([m['Name'] for m in meta['Modules']]==['Sharpest','Rust'],'wrong loaded-module set')
        for i,m in enumerate(meta['Modules']):
            impl=m['Name'].lower();export='summarize_once' if interface=='once' else 'summarize'
            rva=int(gate['Native'][impl+'-release']['ExportRVAs'][export],16)
            require(type(m['Base']) is int and m['Base']>0 and m['Base']%4096==0 and m['Export']-m['Base']==rva and
                normalize(m['Path'])==normalize(args[offset+i]) and normalize(m['Path']).endswith('/native/'+impl+'.dll'),'wrong actual module/export')
        modes=['delegate','calli'] if carrier=='DotNet' else ['native']
        require([l['Mode'] for l in meta['Loops']]==modes and all(type(l['Entry']) is int and l['Entry']>0 for l in meta['Loops']) and
            len({l['Entry'] for l in meta['Loops']})==len(modes),'wrong loop entries')
        addresses.append(dict(Interface=interface,Carrier=carrier,ProcessIndex=index,PID=meta['PID'],Modules=meta['Modules'],Loops=meta['Loops']))
        for row in rows:
            require(0<=row['CPUStart']<cpus and 0<=row['CPUEnd']<cpus,'wrong CPU number')
            key=(interface,row['Mode'],index,row['Case'],row['Sample'],row['Implementation']);require(key not in measurements,'duplicate timing observation')
            measurements[key]=row|dict(Ms=row['Wall']*1000/meta['Frequency']);scalars+=row['Scalars']
            migrated+=row['CPUStart']!=row['CPUEnd'];zero_thread+=row['ThreadCPU']==0
            if carrier=='DotNet':allocated+=row['ManagedBytes'];gc=[a+b for a,b in zip(gc,row['GC'])]
    memory={impl:[] for impl in ('Empty','Sharpest','Rust')}
    for item in memory_order:
        index,impl=item['ProcessIndex'],item['Implementation'];name=f'memory/{index}-{impl}.json'
        command=next(c for c in worker_commands if c['Worker']==name);meta=read(name);identity(meta,command);args=command['Arguments']
        require((meta['Carrier'],meta['Interface'],meta['ProcessIndex'],meta['InputBytes'],meta['InputUnchanged'])==
            ('Native','once',index,len(inputs['memory']),True) and meta['EndQpc']>meta['StartQpc']>0,'wrong native memory identity/input')
        require(args[1]=='memory' and args[3]==meta['InputPath'] and args[4]==str(index) and args[-4:]==[str(v) for v in manifest[-1]['Expected']] and
            normalize(meta['Host']).endswith('/native-host/paired.exe'),'wrong memory invocation')
        if impl=='Empty':require(meta['Binary']==args[2]=='-' and meta['ModuleBase']==meta['Export']==0 and meta['Values'] is None and meta['WarmupValues'] is None,'empty host called parser')
        else:
            rva=int(gate['Native'][impl.lower()+'-release']['ExportRVAs']['summarize_once'],16)
            require(normalize(meta['Binary'])==normalize(args[2]) and normalize(meta['Binary']).endswith('/native/'+impl.lower()+'.dll') and
                meta['ModuleBase']>0 and meta['ModuleBase']%4096==0 and meta['Export']-meta['ModuleBase']==rva and
                meta['Values']==meta['WarmupValues']==manifest[-1]['Expected'],'wrong memory module/output')
        snapshots=meta['Snapshots'];require([s['Stage'] for s in snapshots]==list(STAGES),'wrong memory stages')
        for s in snapshots:require(all(type(s[f]) is int and s[f]>=0 for f in FIELDS) and s['PeakWorkingSet']>=s['WorkingSet'] and s['PeakPrivateCommit']>=s['PrivateBytes'],'invalid memory counter')
        require(all(a['PeakWorkingSet']<=b['PeakWorkingSet'] and a['PeakPrivateCommit']<=b['PeakPrivateCommit'] for a,b in zip(snapshots,snapshots[1:])),'decreasing memory peak')
        memory[impl].append(snapshots)
    require(len(identities)==49 and len(frequencies)==1 and all(a[1]<=b[0] for a,b in zip(intervals,intervals[1:])),'overlapping/reused processes')
    def summarize(series):
        nonempty=[];results=[]
        for c,case in enumerate(cases):
            logs,ms=series(c)
            if case['Name']!='empty':nonempty.append(logs)
            results.append(dict(Name=case['Name'],CompleteResultsPerBatch=case['Calls']*2,Ratio=BOUNDS(logs,120),
                ProcessRatios=[math.exp(v) for v in logs],ProcessMedianMs=ms))
        overall=BOUNDS([statistics.mean(row[i] for row in nonempty) for i in range(7)],120)
        return dict(Results=results,NonemptyGeometricMean=overall)
    rust_results={};protocol_results={}
    for interface in ('once','legacy'):
        for mode in MODES:
            def series(c):
                logs=[];medians={impl:[] for impl in ('Sharpest','Rust')}
                for index in range(7):
                    sides={impl:[measurements[interface,mode,index,c,s,impl] for s in range(12)] for impl in medians}
                    logs.append(statistics.median(math.log(a['Wall']/b['Wall']) for a,b in zip(sides['Sharpest'],sides['Rust'])))
                    for impl in medians:medians[impl].append(statistics.median(r['Ms'] for r in sides[impl]))
                return logs,medians
            group=summarize(series);group['RustExploratoryGeometricGatePassed']=group['NonemptyGeometricMean']['BonferroniOneSided95Upper']<=1.10
            rust_results[interface+'-'+mode]=group
    for impl in ('Sharpest','Rust'):
        for mode in MODES:
            def series(c):
                medians={interface:[statistics.median(measurements[interface,mode,i,c,s,impl]['Ms'] for s in range(12)) for i in range(7)] for interface in ('once','legacy')}
                return [math.log(a/b) for a,b in zip(medians['once'],medians['legacy'])],medians
            protocol_results[impl+'-'+mode]=summarize(series)
    memory_summary={impl:{stage:{field:statistics.median(rows[i][field] for rows in memory[impl]) for field in FIELDS} for i,stage in enumerate(STAGES)} for impl in memory}
    cpu_quantum=math.gcd(*(row['ThreadCPU'] for row in measurements.values()))
    return dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=False,FreshFullCompilerRegression=False,
        ParentRegression=dict(Tests=6684,NativeExamples=28,TestedInputs=210),VerifiedFingerprints=len(own),
        IndependentTimingProcesses=28,IndependentNativeMemoryProcesses=21,SampleRows=len(measurements),CheckedScalarOutputs=scalars,
        RustComparisonFamily=120,ProtocolComparisonFamily=120,PrimaryMode='native',PrimaryInterface='once',ByInterfaceAndMode=rust_results,
        OnceOverLegacy=protocol_results,NativeMemory=memory_summary,NativeMemoryInputBytes=len(inputs['memory']),
        ManagedAllocatedBytes=allocated,ManagedCollections=gc,RowsWithCPUMigration=migrated,RowsWithZeroThreadCPU=zero_thread,
        ThreadCPUQuantum100ns=cpu_quantum,LoadedAddresses=addresses,
        Scope='Single-pass Rust main comparison; legacy controls share DLL bytes, protocol ratios pair separate process indices. Native memory includes host/input/images, not isolated live heap. No compiler speedup, GC competitor, new heap-hook, full language, cross-host or build-speed acceptance.')


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path);p.add_argument('--worktree',action='store_true');p.add_argument('--save',action='store_true')
    args=p.parse_args();result=analyze(args.directory,args.worktree)
    if args.save:
        with (args.directory/'analysis.json').open('x',encoding='utf-8') as file:json.dump(result,file,indent=2)
    print(json.dumps(result,indent=2))
