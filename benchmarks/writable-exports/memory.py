"""Native process memory observations for a frozen caller-buffer UTF protocol.

run <protocol> <new-directory>; verify <directory> is read-only and launches no DLL.
No timing/adoption decision, per-kernel heap accounting or isolated work peak.
"""
import argparse,datetime,json,shutil,statistics,struct,subprocess,sys,time
from pathlib import Path
import hot_timing as t

ROLES=['control','a','candidate','rust']
STAGES=['BeforeRead','AfterRead','AfterPools','AfterLoad','AfterWarmup','AfterWork','AfterUnload']
FIELDS=['WorkingSet','PeakWorkingSet','PrivateUsage','PeakCommit','PageFaultCount']

def policy():
    return dict(revision=1,primary='Rust',processes_per_role=7,cases=50,calls_per_window=128,warmup_windows=50,work_windows=250,
        roles=ROLES,stages=STAGES,fields=FIELDS,
        pool_and_state_bytes=sum(c['stride']*64+128*12 for c in t.cases()),
        scope='Native process snapshots, all50caller pools retained equally. Empty control performs resets but no DLL call. Current working set/private commit and lifetime peaks, not isolated-work peaks, allocator live heap, allocation requests, GC, timing or adoption. Every scalar and final64slots checked; overwritten intermediate outputs not retained. No baseline subtraction or memory acceptance threshold.')

def schedule():return [dict(index=i,role=ROLES[r]) for i in range(7) for r in t.ORDERS[i]]

def invoke(folder,index,role,input_path=None,name=None):
    path=folder/(name or f'{index}-{role}')
    args=[folder/'host.exe','-' if role=='control' else folder/'protocol/inputs'/('a.dll' if role=='a' else role+'.dll'),
        input_path or folder/'protocol/inputs/inputs.bin',str(index),role,path.with_suffix('.json')]
    begin=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
    with path.with_suffix('.log').open('xb') as log:
        process=subprocess.Popen(list(map(str,args)),stdout=log,stderr=subprocess.STDOUT);code=process.wait()
    record=dict(command=list(map(str,args)),pid=process.pid,exit_code=code,started_utc=begin,
        completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick)
    t.save(path.with_suffix('.launch.json'),record);return record

def run(protocol,folder):
    verified=t.verify_protocol(protocol);folder.mkdir(parents=True,exist_ok=False)
    shutil.copytree(protocol,folder/'protocol');shutil.copytree(protocol/'source',folder/'source')
    for name in ['memory.py','memory_host.rs','test_memory.py']:shutil.copy2(Path(__file__).with_name(name),folder/'source'/name)
    t.save(folder/'versions.json',dict(rust=subprocess.check_output(['rustc','-vV'],text=True),python=sys.version))
    options=['--edition=2024','-C','opt-level=3','-C','target-cpu=x86-64']
    t.command(folder,['rustc',folder/'source/memory_host.rs',*options,'--test','-o',folder/'unit-tests.exe'],'unit-build')
    t.command(folder,[folder/'unit-tests.exe','--test-threads=1','--nocapture'],'unit-tests')
    t.command(folder,['rustc',folder/'source/memory_host.rs',*options,'-C','panic=abort','-C','codegen-units=1','-o',folder/'host.exe'],'host-build')
    t.snapshot(folder,'environment-before')
    t.save(folder/'plan.json',dict(policy=policy(),protocol=verified,schedule=schedule(),recorded_directory=str(folder),
        frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),host_sha256=t.sha(folder/'host.exe')))
    launches=[]
    for row in schedule():
        launch=invoke(folder,row['index'],row['role']);t.require(launch['exit_code']==0,'Native memory process failed; preserve records')
        launches.append(launch);print('Completed memory process',row['index'],row['role'],launch['pid'],flush=True)
    t.save(folder/'launches.json',launches);t.snapshot(folder,'environment-after');t.save(folder/'manifest.json',t.inventory(folder))

def check_record(record,launch,index,role,recorded,folder):
    expected=[str(recorded/'host.exe'),'-' if role=='control' else str(recorded/'protocol/inputs'/('a.dll' if role=='a' else role+'.dll')),
        str(recorded/'protocol/inputs/inputs.bin'),str(index),role,str(recorded/f'{index}-{role}.json')]
    t.require(launch['command']==expected and launch['exit_code']==0 and launch['elapsed_seconds']>0,'Actual memory invocation')
    begin,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
    created=record['ProcessCreationFileTime']/10000000-11644473600
    t.require(begin<end and begin.timestamp()-.2<=created<=end.timestamp() and record['PID']==launch['pid'] and record['TID']>0,'Actual memory process identity')
    t.require((record['Revision'],record['Carrier'],record['ProcessIndex'],record['Role'])==(1,'Native',index,role),'Memory record role and revision')
    t.require(record['Host']==expected[0] and record['InputPath']==expected[2] and record['ClrModuleHandles']==[0,0,0] and record['InputUnchanged'] is True,'Actual native memory carrier and source')
    t.require(record['PoolAndStateBytes']==policy()['pool_and_state_bytes'] and record['MemoryApi']=='K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX','Exact memory workload and API')
    ranges=t.image(folder/'host.exe')[0]
    t.require(record['HostBase']>0 and any(a<=record['LoopEntry']-record['HostBase']<b for a,b in ranges),'Actual memory loop address')
    if role=='control':t.require(record['Binary']=='-' and record['ModuleBase']==0 and record['Exports']==[0,0] and record['Values']==[],'Empty control has no native library or results')
    else:
        image=t.image(folder/'protocol/inputs'/('a.dll' if role=='a' else role+'.dll'))
        t.require(record['Binary']==expected[1] and record['ModuleBase']>0 and [v-record['ModuleBase'] for v in record['Exports']]==[image[1][n] for n in ['decode','encode']],'Actual memory DLL exports')
        rows=[[i,s,c['result'],c['written'],c['error'],0,128] for s in range(6) for i,c in enumerate(t.cases())]
        t.require(record['Values']==rows,'Every memory call scalar and final source/slot comparison')
    snaps=record['Snapshots'];t.require(len(snaps)==7 and [s['Stage'] for s in snaps]==STAGES,'Complete memory stages')
    previous=record['StartQpc'];peaks=[0,0]
    for snap in snaps:
        t.require(previous<snap['Qpc']<=record['EndQpc'],'Ordered memory snapshot clocks');previous=snap['Qpc']
        t.require(all(type(snap[f]) is int and snap[f]>=0 for f in FIELDS),'Unsigned memory counters')
        t.require(0<snap['WorkingSet']<=snap['PeakWorkingSet'] and 0<snap['PrivateUsage']<=snap['PeakCommit'],'Actual current and lifetime memory counters')
        current=[snap['PeakWorkingSet'],snap['PeakCommit']]
        t.require(all(a<=b for a,b in zip(peaks,current)),'Lifetime peaks never reset');peaks=current

def summarize(records):
    def distribution(values):return dict(values=values,min=min(values),median=statistics.median(values),max=max(values))
    by_role={role:{stage:{field:distribution([r['Snapshots'][si][field] for r in records if r['Role']==role]) for field in FIELDS}
        for si,stage in enumerate(STAGES)} for role in ['rust','candidate','a','control']}
    deltas={role:{label:{field:distribution([r['Snapshots'][b][field]-r['Snapshots'][a][field] for r in records if r['Role']==role])
        for field in ['WorkingSet','PrivateUsage','PageFaultCount']} for label,a,b in [('load',2,3),('warmup',3,4),('work',4,5),('unload',5,6)]}
        for role in ['rust','candidate','a','control']}
    return dict(by_role=by_role,within_process_deltas=deltas)

def verify(folder):
    t.check_inventory(folder);plan=t.read(folder/'plan.json')
    recorded_source=t.sha(folder/'source/memory.py');active_source=t.sha(Path(__file__))
    # Initial revision1 rejected a final snapshot sharing its enclosing EndQpc
    # tick. Accept only that exact frozen verifier with the same native source.
    legacy=recorded_source=='5f580f62ea1fea2680295bffe424c980f6544f780604b20d497a9069fdc0c889'
    t.require(recorded_source==active_source or legacy,'Exact memory verifier or identified revision1 clock repair')
    t.require(t.sha(folder/'source/memory_host.rs')==t.sha(Path(__file__).with_name('memory_host.rs')),'Exact frozen memory native source')
    t.require(plan['policy']==policy() and plan['schedule']==schedule(),'Fixed complete memory plan')
    protocol=t.verify_protocol(folder/'protocol');t.require(protocol==plan['protocol'],'Exact inherited behavior/protocol evidence')
    for name in ['hot_timing.py','hot_host.rs','study.py']:t.require(t.sha(folder/'source'/name)==t.sha(folder/'protocol/source'/name),'Exact reused memory dependency '+name)
    t.require(t.sha(folder/'host.exe')==plan['host_sha256'],'Exact observed memory host')
    for name in ['unit-build','unit-tests','host-build']:t.require(t.read(folder/(name+'.command.json'))['exit_code']==0,'Actual successful native memory build/test '+name)
    t.require('6 passed; 0 failed' in (folder/'unit-tests.log').read_text(encoding='utf-8'),'Five reused checks and live native memory calibration')
    launches=t.read(folder/'launches.json');t.require(len(launches)==28,'All28actual memory launches')
    records=[];pids=set();previous=datetime.datetime.fromisoformat(plan['frozen_utc']);recorded=Path(plan['recorded_directory'])
    for row,launch in zip(schedule(),launches):
        name=f"{row['index']}-{row['role']}";record=t.read(folder/(name+'.json'))
        t.require(launch==t.read(folder/(name+'.launch.json')),'Exact individual memory launch')
        begin,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
        t.require(previous<=begin<end and launch['pid'] not in pids,'Sequential distinct native memory processes');previous=end;pids.add(launch['pid'])
        check_record(record,launch,row['index'],row['role'],recorded,folder);records.append(record)
    before,after=(t.read(folder/(name+'.log')) for name in ['environment-before','environment-after'])
    for key in ['computer','memoryBytes','os','cpu','power','environment']:t.require(before[key]==after[key],'Stable memory observation environment '+key)
    t.require(datetime.datetime.fromisoformat(before['utc'])<=datetime.datetime.fromisoformat(plan['frozen_utc']) and previous<=datetime.datetime.fromisoformat(after['utc']),'Environment brackets memory observations')
    return dict(policy=policy(),manifest_sha256=t.sha(folder/'manifest.json'),protocol_manifest_sha256=protocol['manifest_sha256'],
        verifier_sha256=active_source,recorded_verifier_sha256=recorded_source,final_clock_boundary_repair=legacy and recorded_source!=active_source,
        host_sha256=t.sha(folder/'host.exe'),native_processes=28,checked_windows=21*300,checked_calls=21*300*128,
        final_output_slots=21*300*64,records=records,summary=summarize(records))

def controls(folder,output):
    verify(folder);output.mkdir(parents=True,exist_ok=False);target=output/'copy';shutil.copytree(folder,target)
    path=target/'0-candidate.json';original=path.read_bytes();manifest=(target/'manifest.json').read_bytes();reports=[]
    changes=[('scalar','Every memory call'),('final-slot','Every memory call'),('last-count','Every memory call'),
        ('source','native memory carrier'),('clr','native memory carrier'),('export','DLL exports'),
        ('missing-stage','Complete memory stages'),('current-above-peak','current and lifetime'),('reset-peak','Lifetime peaks')]
    for name,reason in changes:
        record=json.loads(original)
        if name in ['scalar','final-slot','last-count']:record['Values'][-1][{'scalar':4,'final-slot':5,'last-count':6}[name]]+=1
        elif name=='source':record['InputUnchanged']=False
        elif name=='clr':record['ClrModuleHandles'][0]=1
        elif name=='export':record['Exports'][1]+=1
        elif name=='missing-stage':record['Snapshots'].pop()
        elif name=='current-above-peak':record['Snapshots'][-1]['PrivateUsage']=record['Snapshots'][-1]['PeakCommit']+1
        else:
            record['Snapshots'][-1]['PeakCommit']=record['Snapshots'][-2]['PeakCommit']-1
            record['Snapshots'][-1]['PrivateUsage']=min(record['Snapshots'][-1]['PrivateUsage'],record['Snapshots'][-1]['PeakCommit'])
        path.write_text(json.dumps(record),encoding='utf-8');shutil.copy2(path,output/(name+'.json'))
        (target/'manifest.json').write_text(json.dumps(t.inventory(target)),encoding='utf-8')
        for optimized in [False,True]:
            args=[sys.executable,'-B',*(['-O'] if optimized else []),'-X','utf8',Path(__file__),'verify',target]
            process=subprocess.run(list(map(str,args)),stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
            (output/(name+('-optimized' if optimized else '')+'.log')).write_bytes(process.stdout)
            t.require(process.returncode!=0 and reason.encode() in process.stdout,'Explicit refingerprinted memory record rejection '+name)
            reports.append(dict(name=name,optimized=optimized,exit_code=process.returncode,reason=reason,command=list(map(str,args))))
    path.write_bytes(original);(target/'manifest.json').write_bytes(manifest);t.check_inventory(target)
    bad=bytearray((folder/'protocol/inputs/inputs.bin').read_bytes());kind,_,n,_,_,_=struct.unpack_from('<iiiiii',bad,8)
    bad[32+n*(1 if kind==0 else 2)]^=1;damaged=output/'wrong-expected.bin';damaged.write_bytes(bad)
    for role in ['a','candidate','rust']:
        name='native-'+role;launch=invoke(target,0,role,damaged,name)
        t.require(launch['exit_code']!=0 and b'Complete memory output/state mismatch' in (target/(name+'.log')).read_bytes(),'Actual native memory comparison rejects wrong expected '+role)
        for suffix in ['.log','.launch.json']:shutil.copy2(target/(name+suffix),output/(name+suffix))
        reports.append(dict(name=name,exit_code=launch['exit_code'],reason='Complete memory output/state mismatch',command=launch['command']))
    t.save(output/'report.json',reports);return reports

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify','controls']);parser.add_argument('paths',nargs='+',type=Path)
    args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='run':t.require(len(paths)==2,'run <protocol> <new-directory>');run(*paths)
    elif args.action=='controls':t.require(len(paths)==2,'controls <directory> <new-directory>');print(json.dumps(controls(*paths),indent=2))
    else:t.require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),indent=2))
