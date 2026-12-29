"""Per-task native process memory for all46 Fastenshtein tasks; no timing/adoption claim."""
from pathlib import Path
from functools import cache
import argparse,datetime,gzip,importlib.util,itertools,json,os,shutil,statistics,subprocess,tempfile,time

ROOT=Path(__file__).resolve().parents[3]
def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
N=load('task_memory_oracles',ROOT/'benchmarks/fastenshtein/single-column/native.py')
PE=load('task_memory_pe',ROOT/'benchmarks/fastenshtein/initialization/measure.py')
require,sha,read,save,inventory=N.require,N.sha,N.read,N.save,N.inventory
HERE=Path(__file__).resolve().parent
ROLES=['rust','sharpest','control'];ORDERS=list(itertools.permutations(ROLES))
STAGES=['BeforeRead','AfterRead','AfterLoad','AfterWarmup','AfterWork','AfterUnload']
FIELDS=['WorkingSet','PeakWorkingSet','PrivateUsage','PeakCommit','PageFaultCount']
FEATURES='-sse3,-ssse3,-sse4.1,-sse4.2,-avx,-avx2,-bmi,-bmi2'
SOURCES=['benchmarks/fastenshtein/task-memory/'+n for n in ['study.py','host.rs','test_study.py','README.md']]+[
    'benchmarks/fastenshtein/single-column/native.py','benchmarks/fastenshtein/initialization/measure.py',
    'eng/verify-fastenshtein.py','eng/analyze-fastenshtein-costs.py','eng/verify-ref-local-codegen.py','eng/benchmark-tool-state.ps1',
    'modules/Fastenshtein/StaticLevenshtein.sp','benchmarks/fastenshtein/main.rs','benchmarks/fastenshtein/Probe.cs',
    'benchmarks/retained-objects/host/HeapObservation.cs','third_party/fastenshtein/StaticLevenshtein.cs','third_party/fastenshtein/LICENSE',
    'Directory.Build.props','global.json']+['benchmarks/fastenshtein/'+part+'/'+n for part in ['host','heap-host'] for n in ['Host.csproj','Program.cs','packages.lock.json']]

@cache
def cases():return [dict(c,Calls=((c['Calls']+47)//48)*48) for c in N.cases()]
def policy():
    return dict(revision=1,primary='Rust',tasks=46,roles=ROLES,processes_per_task_role=7,warmup_calls=8,work_calls=32,
        stages=STAGES,fields=FIELDS,
        scope='One task per native process. Retain only its raw input file, two UTF16 vectors and40scalar slots. Same host for Rust/Sharpest/control. Control never loads a DLL. All40complete returns and original input checked; serialization follows last snapshot. WorkingSet is Windows resident working set; PrivateUsage is private commit; PeakCommit records PeakPagefileUsage. Peaks are lifetime through the unload snapshot, not work-isolated or final-process peaks. No cross-process baseline subtraction, throughput, GC, adoption threshold or full-language claim. Seven observations are descriptive; preserve every task and signed difference. Original timing Calls are retained as metadata, not executed by this memory protocol.')
def schedule():
    return [dict(case=c,index=i,role=role) for c in range(46) for i in range(7) for role in ORDERS[(c+i)%6]]
def source_hashes():return {n:sha(ROOT/n) for n in SOURCES}
def command(folder,args,name,env=None,expected=0):
    N.command(folder,args,name,env,expected)
def native_host(folder,heap=False):return ['dotnet','--fx-version','10.0.10',folder/('heap-host' if heap else 'value-host')/'Host.dll']

def native_checks(folder,output):
    output.mkdir(parents=True,exist_ok=False);expected=N.ORACLE.expected_records();digest=N.ORACLE.sha(expected)
    for profile in ['dev','release']:
        for side in ['sharpest','rust']:
            name=profile+'-'+side;dll=folder/profile/(side+'.dll');record=output/(name+'.gz')
            command(output,[*native_host(folder),dll,name,record],name+'.json')
            require(gzip.decompress(record.read_bytes())==expected,'Every complete native return '+name)
            require(read(output/(name+'.json'))==dict(Implementation=name,Inputs=262864,ResultsSHA256=digest),'Complete native return digest')
            for mode,want in [('guard',N.expected_guards()),('aliases',N.expected_aliases())]:
                command(output,[*native_host(folder),mode,dll],name+'-'+mode+'.json');require(read(output/(name+'-'+mode+'.json'))==want,'Actual protected/aliased source '+name)
            for kind in range(8):command(output,[*native_host(folder),'invalid',dll,kind],name+'-invalid-'+str(kind)+'.log',expected=70)
            command(output,[*native_host(folder,True),dll,folder/'inputs.bin'],name+'-heap.json');N.inspect_heap(read(output/(name+'-heap.json')))
    result=dict(native_results=4*262864,guard_cases=256,alias_cases=80,invalid_processes=32,heap_windows=184,heap_positive_controls=184,results_sha256=digest)
    save(output/'summary.json',result);return result

def prepare(cli,folder):
    folder.mkdir(parents=True,exist_ok=False);before=source_hashes()
    for name in SOURCES:
        p=folder/'source'/name;p.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(ROOT/name,p)
    identity=N.cli_identity(cli);save(folder/'compiler.json',identity)
    save(folder/'versions.json',dict(rust=subprocess.check_output(['rustc','-vV'],text=True),dotnet=subprocess.check_output(['dotnet','--info'],text=True),
        rustc_sha256=sha(Path(subprocess.check_output(['rustup','which','rustc'],text=True).strip())),cpu='x86-64',features=FEATURES))
    save(folder/'cases.json',cases());(folder/'inputs.bin').write_bytes(N.encode(cases()));(folder/'tasks').mkdir()
    for i,c in enumerate(cases()):(folder/'tasks'/f'{i:02d}.bin').write_bytes(N.encode([c]))
    for label,project in [('value-host','host'),('heap-host','heap-host')]:
        command(folder,['dotnet','build',ROOT/'benchmarks/fastenshtein'/project/'Host.csproj','-c','Release','-p:RestoreLockedMode=true','-t:Rebuild','-o',folder/label],label+'.log')
    flags=['--edition=2024','--target=x86_64-pc-windows-msvc','-D','warnings','-C','opt-level=2','-C','target-cpu=x86-64']
    command(folder,['rustc',folder/'source/benchmarks/fastenshtein/task-memory/host.rs',*flags,'--test','-o',folder/'host-tests.exe'],'host-test-build.log')
    command(folder,[folder/'host-tests.exe','--test-threads=1','--nocapture'],'host-tests.log')
    command(folder,['rustc',folder/'source/benchmarks/fastenshtein/task-memory/host.rs',*flags,'-C','panic=abort','-C','codegen-units=1','-o',folder/'host.exe'],'host-build.log')
    env=os.environ.copy();env.update(SHARPEST_TARGET_CPU='x86-64',SHARPEST_TARGET_FEATURES=FEATURES);env.pop('SHARPEST_LLVM_PASSES',None)
    for profile,level in [('dev',0),('release',2)]:
        (folder/profile).mkdir()
        require(N.cli_identity(cli)==identity,'Compiler stable before native builds')
        command(folder,['dotnet','--fx-version','10.0.10',cli,'build-library',folder/'source/modules/Fastenshtein/StaticLevenshtein.sp',
            '--export','distance=Fastenshtein.Levenshtein.Distance','--profile',profile,'-o',folder/profile/'sharpest.dll'],profile+'-sharpest.log',env)
        command(folder,['rustc',folder/'source/benchmarks/fastenshtein/main.rs','--edition=2024','--target=x86_64-pc-windows-msvc','--crate-type=cdylib',
            '--crate-name=fastenshtein','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+FEATURES,
            '--emit=link='+str(folder/profile/'rust.dll')+',obj='+str(folder/profile/'rust.obj')+',llvm-ir='+str(folder/profile/'rust.ll')+',asm='+str(folder/profile/'rust.s')],profile+'-rust.log')
    require(N.cli_identity(cli)==identity,'Compiler stable after native builds')
    native_checks(folder,folder/'native-checks')
    controls=folder/'negative-controls';controls.mkdir();bad=dict(cases()[0],Expected=cases()[0]['Expected']+1)
    (controls/'wrong-expected.bin').write_bytes(N.encode([bad]))
    for role in ['sharpest','rust']:
        launch=invoke(folder,dict(case=0,index=0,role=role),controls,controls/'wrong-expected.bin')
        require(launch['exit_code']!=0 and not (controls/('00-0-'+role+'.json')).exists(),'Actual memory host rejects wrong full return')
    require(before==source_hashes(),'Frozen preparation source inputs')
    save(folder/'plan.json',dict(policy=policy(),sources=before,recorded_directory=str(folder)))
    save(folder/'manifest.json',inventory(folder));return verify_prepared(folder)

def verify_prepared(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact prepared inventory')
    plan=read(folder/'plan.json');require(plan['policy']==policy(),'Exact memory policy')
    require(plan['sources']==source_hashes()=={n:sha(folder/'source'/n) for n in SOURCES},'Exact active and frozen memory sources')
    require(read(folder/'cases.json')==cases() and (folder/'inputs.bin').read_bytes()==N.encode(cases()),'All46 exact original tasks')
    for i,c in enumerate(cases()):require((folder/'tasks'/f'{i:02d}.bin').read_bytes()==N.encode([c]),'One complete task per file')
    require('6 passed; 0 failed' in (folder/'host-tests.log').read_text(encoding='utf-8'),'Real memory calibration and native unit tests')
    receipts=list(folder.rglob('*.receipt.json'));require(len(receipts)==57,'Every actual preparation command receipt')
    for path in receipts:
        receipt=read(path);require(receipt['exit_code']==(70 if '-invalid-' in path.name else 0),'Exact actual preparation exit status '+path.name)
        require(receipt['command'] and datetime.datetime.fromisoformat(receipt['started_utc'])<=datetime.datetime.fromisoformat(receipt['completed_utc']),'Actual preparation command and chronology')
    controls=folder/'negative-controls';bad=dict(cases()[0],Expected=cases()[0]['Expected']+1)
    require((controls/'wrong-expected.bin').read_bytes()==N.encode([bad]),'Exact actual wrong-answer control')
    original=Path(plan['recorded_directory'])
    for role in ['sharpest','rust']:
        launch=read(controls/('00-0-'+role+'.launch.json'))
        require(launch['command']==list(map(str,[original/'host.exe',original/'release'/(role+'.dll'),original/'negative-controls/wrong-expected.bin',0,0,role,original/'negative-controls'/('00-0-'+role+'.json')])) and
            launch['exit_code']!=0 and not (controls/('00-0-'+role+'.json')).exists(),'Actual wrong complete native return was rejected')
    expected=N.ORACLE.expected_records();digest=N.ORACLE.sha(expected)
    for profile in ['dev','release']:
        for side in ['sharpest','rust']:
            name=profile+'-'+side;values=folder/'native-checks'/(name+'.gz')
            require(gzip.decompress(values.read_bytes())==expected,'Saved complete native returns')
            require(read(values.with_suffix('.json'))==dict(Implementation=name,Inputs=262864,ResultsSHA256=digest),'Saved native return digest')
            N.inspect_heap(read(folder/'native-checks'/(name+'-heap.json')))
            for mode,want in [('guard',N.expected_guards()),('aliases',N.expected_aliases())]:require(read(folder/'native-checks'/(name+'-'+mode+'.json'))==want,'Saved protected/aliased buffers')
            for k in range(8):require(read(folder/'native-checks'/(name+'-invalid-'+str(k)+'.log.receipt.json'))['exit_code']==70,'Saved actual invalid call')
    images={name:dict(ranges=[list(pair) for pair in r],exports=e) for name,(r,e) in [(s,PE.image(folder/('host.exe' if s=='host' else 'release/'+s+'.dll'))) for s in ['host','sharpest','rust']]}
    require(all(set(images[s]['exports'])=={'distance'} for s in ['sharpest','rust']),'Native distance export sets')
    return dict(manifest_sha256=sha(folder/'manifest.json'),host_sha256=sha(folder/'host.exe'),images=images,native_checks=read(folder/'native-checks/summary.json'))

def snapshot(folder,name):
    text="$o=Get-CimInstance Win32_OperatingSystem;$c=Get-CimInstance Win32_Processor;@{Computer=$env:COMPUTERNAME;OS=$o.Version;MemoryKB=$o.TotalVisibleMemorySize;FreeKB=$o.FreePhysicalMemory;CPU=@($c|Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);Power=@(powercfg /getactivescheme)}|ConvertTo-Json -Depth 4 -Compress"
    command(folder,['pwsh','-NoProfile','-Command',text],name+'.json')
    command(folder,['pwsh','-NoProfile','-File',ROOT/'eng/benchmark-tool-state.ps1'],name+'-tools.json')
    require(not any(not p['NodeFlag'] for p in read(folder/(name+'-tools.json'))),'No active build/test tools during memory observation')

def invoke(prepared,row,output,input_path=None):
    name=f"{row['case']:02d}-{row['index']}-{row['role']}";args=[prepared/'host.exe','-' if row['role']=='control' else prepared/'release'/(row['role']+'.dll'),
        input_path or prepared/'tasks'/f"{row['case']:02d}.bin",row['case'],row['index'],row['role'],output/(name+'.json')]
    start=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
    with (output/(name+'.log')).open('xb') as log:p=subprocess.Popen(list(map(str,args)),stdout=log,stderr=subprocess.STDOUT);code=p.wait()
    receipt=dict(command=list(map(str,args)),pid=p.pid,exit_code=code,started_utc=start,completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick)
    save(output/(name+'.launch.json'),receipt);return receipt

def run(prepared,folder):
    receipt=verify_prepared(prepared);folder.mkdir(parents=True,exist_ok=False);shutil.copytree(prepared,folder/'prepared');(folder/'records').mkdir()
    snapshot(folder,'environment-before');save(folder/'plan.json',dict(policy=policy(),prepared=receipt,schedule=schedule(),recorded_directory=str(folder),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    for row in schedule():
        result=invoke(folder/'prepared',row,folder/'records');require(result['exit_code']==0,'Memory process failed; preserve every output')
        if row['index']==6 and row['role']==ORDERS[(row['case']+6)%6][-1]:print('Completed task',row['case'],flush=True)
    snapshot(folder,'environment-after');save(folder/'manifest.json',inventory(folder))

def check_record(r,launch,row,c,recorded,images):
    case,index,role=row['case'],row['index'],row['role'];name=f'{case:02d}-{index}-{role}'
    args=[str(recorded/'prepared/host.exe'),'-' if role=='control' else str(recorded/'prepared/release'/(role+'.dll')),
        str(recorded/'prepared/tasks'/f'{case:02d}.bin'),str(case),str(index),role,str(recorded/'records'/(name+'.json'))]
    require(launch['command']==args and launch['exit_code']==0 and launch['elapsed_seconds']>0,'Exact actual native memory invocation')
    begin,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
    created=r['ProcessCreationFileTime']/10000000-11644473600
    require(begin<end and begin.timestamp()-.2<=created<=end.timestamp() and launch['pid']==r['PID'] and r['TID']>0,'Actual native memory creation/PID/TID')
    require((r['Revision'],r['Carrier'],r['Case'],r['ProcessIndex'],r['Role'])==(1,'Native',case,index,role),'Exact native role/task identity')
    require(r['Host']==args[0] and r['InputPath']==args[2] and r['Binary']==args[1] and r['ClrModuleHandles']==[0,0,0],'Actual native host, module and input paths')
    require(r['InputUnchanged'] is True and r['Unloaded'] is True and r['OriginalTimingCalls']==c['Calls'],'Source checks and actual unload')
    require(r['InputBytes']==len(N.encode([c])) and r['InputFileCapacityBytes']>=r['InputBytes'] and r['InputCapacityBytes']==2*(len(c['First'])+len(c['Second'])),'Exact single-task input storage')
    require(r['HostBase']>0 and any(a<=r['LoopEntry']-r['HostBase']<b for a,b in images['host']['ranges']),'Actual native loop PE range')
    if role=='control':require(r['ModuleBase']==r['Export']==0,'Empty control has no target module')
    else:require(r['ModuleBase']>0 and r['Export']-r['ModuleBase']==images[role]['exports']['distance'],'Actual native distance export RVA')
    require(r['Values']==[(~c['Expected']) if role=='control' else c['Expected']]*40,'Every complete native value or untouched control sentinel')
    require(r['MemoryApi']=='K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX','Exact memory counter API')
    snaps=r['Snapshots'];require(len(snaps)==6 and [s['Stage'] for s in snaps]==STAGES,'Complete memory stages')
    previous=r['StartQpc'];peaks=[0,0,0]
    for s in snaps:
        q=s['Qpc'];require(len(q)==2 and all(type(v) is int for v in q) and 0<previous<=q[0]<=q[1]<=r['EndQpc'],'Ordered bracketed snapshot clocks');previous=q[1]
        require(all(type(s[f]) is int and s[f]>=0 for f in FIELDS),'Unsigned memory counters')
        require(0<s['WorkingSet']<=s['PeakWorkingSet'] and 0<s['PrivateUsage']<=s['PeakCommit'],'Current memory and lifetime counter bounds')
        current=[s['PeakWorkingSet'],s['PeakCommit'],s['PageFaultCount']];require(all(a<=b for a,b in zip(peaks,current)),'Lifetime peak/fault counters never reset');peaks=current

def summarize(records):
    def dist(v):return dict(values=v,min=min(v),median=statistics.median(v),max=max(v))
    result=[]
    for case,c in enumerate(cases()):
        rows={(r['Role'],r['ProcessIndex']):r for r in records if r['Case']==case}
        by_role={role:{stage:{f:dist([rows[role,i]['Snapshots'][si][f] for i in range(7)]) for f in FIELDS} for si,stage in enumerate(STAGES)} for role in ROLES}
        paired={stage:{f:dist([rows['sharpest',i]['Snapshots'][si][f]-rows['rust',i]['Snapshots'][si][f] for i in range(7)]) for f in FIELDS} for si,stage in enumerate(STAGES)}
        result.append(dict(case=case,name=c['Name'],first_length=len(c['First']),second_length=len(c['Second']),by_role=by_role,sharpest_minus_rust=paired))
    return result

def verify(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact complete memory inventory')
    plan=read(folder/'plan.json');prepared=verify_prepared(folder/'prepared')
    require(plan['policy']==policy() and plan['prepared']==prepared and plan['schedule']==schedule(),'Exact frozen memory policy/preparation/schedule')
    recorded=Path(plan['recorded_directory']);records=[];identities=set();previous=datetime.datetime.fromisoformat(plan['frozen_utc'])
    for row in schedule():
        name=f"{row['case']:02d}-{row['index']}-{row['role']}";r=read(folder/'records'/(name+'.json'));launch=read(folder/'records'/(name+'.launch.json'))
        check_record(r,launch,row,cases()[row['case']],recorded,prepared['images'])
        begin,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
        identity=(r['PID'],r['ProcessCreationFileTime']);require(identity not in identities and previous<=begin<end,'Distinct sequential process creations; allow legitimate PID reuse')
        identities.add(identity);previous=end;records.append(r)
    a,b=(read(folder/(n+'.json')) for n in ['environment-before','environment-after'])
    require(all(a[k]==b[k] for k in ['Computer','OS','MemoryKB','CPU','Power']),'Stable machine, OS, memory capacity, CPU and power')
    return dict(primary='Rust',policy=policy(),manifest_sha256=sha(folder/'manifest.json'),native_processes=len(records),native_values=46*7*2*40,
        control_processes=46*7,summary=summarize(records),timed=False,adopted=False,fresh_full_compiler_gate=False)

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('mode',choices=['prepare','run','verify','replay']);p.add_argument('paths',nargs='+',type=Path);args=p.parse_args();paths=[n.resolve() for n in args.paths]
    if args.mode=='prepare':require(len(paths)==2,'prepare <cli.dll> <new-prepared>');print(json.dumps(prepare(*paths),indent=2))
    elif args.mode=='run':require(len(paths)==2,'run <prepared> <new-run>');run(*paths)
    elif args.mode=='replay':
        require(len(paths)==1,'replay <prepared>');verify_prepared(paths[0])
        with tempfile.TemporaryDirectory(prefix='sharpest-memory-replay-') as name:print(json.dumps(native_checks(paths[0],Path(name)/'replay'),indent=2))
    else:require(len(paths)==1,'verify <run>');print(json.dumps(verify(paths[0]),indent=2))
