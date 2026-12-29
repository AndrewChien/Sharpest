"""Measure all32 ordered-insertion tasks in independent native processes; retain descriptive memory distributions."""
from pathlib import Path
from functools import cache
import argparse,datetime,importlib.util,itertools,json,shutil,statistics,struct,subprocess,time

ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
P=load('insert_memory_values',HERE/'probe.py')
S=load('insert_memory_study',HERE/'study.py')
PE=load('range_memory_pe',ROOT/'benchmarks/interface-borrows/timing/measure.py')
require,sha,read,save,inventory=P.require,P.sha,P.read,P.save,P.inventory
ROLES=['rust','sharpest','control'];ORDERS=list(itertools.permutations(ROLES))
STAGES=['BeforeRead','AfterRead','AfterLoad','AfterWarmup','AfterWork','AfterUnload']
FIELDS=['WorkingSet','PeakWorkingSet','PrivateUsage','PeakCommit','PageFaultCount']
SOURCES=['benchmarks/list-insert/'+n for n in ['memory.py','memory-host.rs','test_memory.py','probe.py','codegen.py','study.py','Kernels.sp','main.rs']]+[
    'benchmarks/named-arguments/probe.py','benchmarks/interface-borrows/timing/measure.py','eng/analyze-fastenshtein-costs.py',
    'eng/benchmark-tool-state.ps1','Directory.Build.props','global.json','benchmarks/list-insert/heap.py',
    'benchmarks/list-insert/test_heap.py','benchmarks/list-insert/heap-host/Program.cs','benchmarks/list-insert/heap-host/Host.csproj','benchmarks/list-insert/heap-host/packages.lock.json']

@cache
def cases():
    return [{k:c[k] for k in ['Name','Export','Width','Index','Seed','Calls','Expected']} for c in S.cases()]


def encode(c):return struct.pack('<7i',1,*[c[k] for k in ['Export','Width','Index','Seed','Calls','Expected']])

def policy():
    return dict(revision=1,primary='Rust',tasks=32,roles=ROLES,processes_per_task_role=7,warmup_calls=8,work_calls=32,stages=STAGES,fields=FIELDS,
        scope='One complete task per native process, same Rust host for Sharpest/Rust/control. Retain one28B input file and40scalar result slots; parameters are24B of scalar fields. All40returns and input checked, serialization after final snapshot. Control never loads a target DLL. WorkingSet is resident working set, PrivateUsage is private commit, PeakCommit is PeakPagefileUsage. Lifetime peaks stop at unload snapshot, include startup/loading/warmup, exclude later reporting. Preserve all seven values, every stage, signed pair differences and empty controls. No cross-process control subtraction, isolated allocation/phase/RSS attribution, timing, GC or full-language acceptance. Original timing Calls are metadata only; work is one complete three-int List.Insert task per call.')

def schedule():return [dict(case=c,index=i,role=role) for c in range(32) for i in range(7) for role in ORDERS[(c+i)%6]]

def invoke(prepared,row,output,input_path=None):
    name=f"{row['case']:02d}-{row['index']}-{row['role']}";args=[prepared/'host.exe','-' if row['role']=='control' else prepared/'release'/(row['role']+'.dll'),
        input_path or prepared/'tasks'/f"{row['case']:02d}.bin",row['case'],row['index'],row['role'],output/(name+'.json')]
    start=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
    with (output/(name+'.log')).open('xb') as log:p=subprocess.Popen(list(map(str,args)),stdout=log,stderr=subprocess.STDOUT);code=p.wait()
    receipt=dict(command=list(map(str,args)),pid=p.pid,exit_code=code,started_utc=start,completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick)
    save(output/(name+'.launch.json'),receipt);return receipt

def prepare(native,folder):
    require(inventory(native)==read(native/'manifest.json'),'Exact prepared native probe first')
    folder.mkdir(parents=True,exist_ok=False);before={n:sha(ROOT/n) for n in SOURCES}
    for name in SOURCES:
        p=folder/'source'/name;p.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(ROOT/name,p)
    save(folder/'cases.json',cases());(folder/'tasks').mkdir();(folder/'release').mkdir()
    for i,c in enumerate(cases()):(folder/'tasks'/f'{i:02d}.bin').write_bytes(encode(c))
    shutil.copy2(native/'manifest.json',folder/'native-source-manifest.json')
    shutil.copy2(native/'tools.json',folder/'native-tools.json');shutil.copy2(native/'compiler.json',folder/'native-compiler.json')
    for side in ['sharpest','rust']:shutil.copy2(native/'release'/(side+'.dll'),folder/'release'/(side+'.dll'))
    save(folder/'host-tools.json',dict(rustc=subprocess.check_output(['rustc','-vV'],text=True),
        rustc_sha256=sha(Path(subprocess.check_output(['rustup','which','rustc'],text=True).strip()))))
    flags=['--edition=2024','--target=x86_64-pc-windows-msvc','-D','warnings','-C','opt-level=2','-C','target-cpu=x86-64']
    source=folder/'source/benchmarks/list-insert/memory-host.rs'
    P.command(folder,['rustc',source,*flags,'--test','-o',folder/'host-tests.exe'],'host-test-build.log')
    P.command(folder,[folder/'host-tests.exe','--test-threads=1','--nocapture'],'host-tests.log')
    P.command(folder,['rustc',source,*flags,'-C','panic=abort','-C','codegen-units=1','-o',folder/'host.exe'],'host-build.log')
    controls=folder/'negative-controls';controls.mkdir();(controls/'wrong-expected.bin').write_bytes(encode(dict(cases()[0],Expected=cases()[0]['Expected']+1)))
    for role in ['sharpest','rust']:
        result=invoke(folder,dict(case=0,index=0,role=role),controls,controls/'wrong-expected.bin')
        require(result['exit_code']!=0 and not (controls/('00-0-'+role+'.json')).exists(),'Actual native wrong-answer rejection '+role)
    require(inventory(native)==read(native/'manifest.json') and before=={n:sha(ROOT/n) for n in SOURCES},'All native and host sources unchanged during preparation')
    save(folder/'plan.json',dict(policy=policy(),source_sha256=before,native_manifest_sha256=sha(native/'manifest.json'),recorded_directory=str(folder)))
    save(folder/'manifest.json',inventory(folder))

def verify_prepared(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact prepared memory inventory')
    plan=read(folder/'plan.json');require(plan['policy']==policy() and read(folder/'cases.json')==cases(),'Fixed task memory protocol')
    require(set(plan['source_sha256'])==set(SOURCES) and all(sha(folder/'source'/n)==d for n,d in plan['source_sha256'].items()),'Every frozen host/verifier source')
    require(sha(folder/'native-source-manifest.json')==plan['native_manifest_sha256'],'Exact native source manifest')
    native=read(folder/'native-source-manifest.json')
    for role in ['sharpest','rust']:require(sha(folder/'release'/(role+'.dll'))==native['release/'+role+'.dll'],'Actually observed normal O2 library '+role)
    for i,c in enumerate(cases()):require((folder/'tasks'/f'{i:02d}.bin').read_bytes()==encode(c),'Exact single task file')
    for name in ['host-test-build.log','host-tests.log','host-build.log']:require(read(folder/(name+'.json'))['exit_code']==0,'Actual successful host preparation '+name)
    require(b'test result: ok. 7 passed' in (folder/'host-tests.log').read_bytes(),'Actual native tests including16MiB calibration')
    controls=folder/'negative-controls';require((controls/'wrong-expected.bin').read_bytes()==encode(dict(cases()[0],Expected=cases()[0]['Expected']+1)),'Exact wrong-answer input')
    original=Path(plan['recorded_directory'])
    for role in ['sharpest','rust']:
        launch=read(controls/('00-0-'+role+'.launch.json'))
        expected=list(map(str,[original/'host.exe',original/'release'/(role+'.dll'),original/'negative-controls/wrong-expected.bin',0,0,role,original/'negative-controls'/('00-0-'+role+'.json')]))
        require(launch['command']==expected and launch['exit_code']!=0 and not (controls/('00-0-'+role+'.json')).exists() and b'panicked' in (controls/('00-0-'+role+'.log')).read_bytes(),'Actual wrong complete return refused '+role)
    images={name:dict(ranges=[list(pair) for pair in r],exports=e) for name,(r,e) in [(s,PE.image(folder/('host.exe' if s=='host' else 'release/'+s+'.dll'))) for s in ['host','sharpest','rust']]}
    require(all(set(images[s]['exports'])==set(P.NAMES) for s in ['sharpest','rust']),'Four normal kernel exports')
    return dict(manifest_sha256=sha(folder/'manifest.json'),images=images)

def environment(folder,name):
    text="$o=Get-CimInstance Win32_OperatingSystem;$c=Get-CimInstance Win32_Processor;@{Computer=$env:COMPUTERNAME;OS=$o.Version;MemoryKB=$o.TotalVisibleMemorySize;FreeKB=$o.FreePhysicalMemory;CPU=@($c|Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);Power=@(powercfg /getactivescheme)}|ConvertTo-Json -Depth 4 -Compress"
    P.command(folder,['pwsh','-NoProfile','-Command',text],name+'.json')
    for suffix in ['a','b']:
        P.command(folder,['pwsh','-NoProfile','-File',ROOT/'eng/benchmark-tool-state.ps1'],name+'-tools-'+suffix+'.json')
        if suffix=='a':time.sleep(.5)
    check_tools(read(folder/(name+'-tools-a.json')),read(folder/(name+'-tools-b.json')))

def check_tools(first,second):
    require(all(p['NodeFlag'] for p in first+second),'No non-node build/test tools during memory observation')
    prior={(p['Id'],p['Created']):p for p in first}
    require(all((p['Id'],p['Created']) in prior and p['CPU100ns']==prior[p['Id'],p['Created']]['CPU100ns'] for p in second),'Build nodes observed idle across two CPU snapshots')

def run(prepared,folder):
    receipt=verify_prepared(prepared);folder.mkdir(parents=True,exist_ok=False);shutil.copytree(prepared,folder/'prepared');(folder/'records').mkdir()
    environment(folder,'environment-before');save(folder/'plan.json',dict(policy=policy(),prepared=receipt,schedule=schedule(),recorded_directory=str(folder),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    for row in schedule():
        result=invoke(folder/'prepared',row,folder/'records');require(result['exit_code']==0,'Memory process failed; retain every record')
        if row['index']==6 and row['role']==ORDERS[(row['case']+6)%6][-1]:print('Completed task',row['case'],flush=True)
    environment(folder,'environment-after');save(folder/'manifest.json',inventory(folder))

def check_record(r,launch,row,c,recorded,images):
    case,index,role=row['case'],row['index'],row['role'];name=f'{case:02d}-{index}-{role}'
    args=[str(recorded/'prepared/host.exe'),'-' if role=='control' else str(recorded/'prepared/release'/(role+'.dll')),
        str(recorded/'prepared/tasks'/f'{case:02d}.bin'),str(case),str(index),role,str(recorded/'records'/(name+'.json'))]
    require(launch['command']==args and launch['exit_code']==0 and launch['elapsed_seconds']>0,'Exact actual memory invocation')
    begin,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']);created=r['ProcessCreationFileTime']/10000000-11644473600
    require(begin<end and begin.timestamp()-.2<=created<=end.timestamp() and launch['pid']==r['PID'] and r['TID']>0,'Actual native creation/PID/TID')
    require((r['Revision'],r['Carrier'],r['Case'],r['ProcessIndex'],r['Role'])==(1,'Native',case,index,role),'Exact native role/task identity')
    require(r['Host']==args[0] and r['InputPath']==args[2] and r['Binary']==args[1] and r['ClrModuleHandles']==[0,0,0],'Actual native paths and no CLR')
    require(r['InputUnchanged'] is True and r['Unloaded'] is True and r['OriginalTimingCalls']==c['Calls'],'Input and unload checks')
    require(r['InputBytes']==len(encode(c)) and r['InputFileCapacityBytes']>=r['InputBytes'] and r['ScalarParameterBytes']==24,'Exact single-task input storage')
    require(r['HostBase']>0 and any(a<=r['LoopEntry']-r['HostBase']<b for a,b in images['host']['ranges']),'Actual native loop PE range')
    if role=='control':require(r['ModuleBase']==r['Export']==0,'Empty control loads no target DLL')
    else:require(r['ModuleBase']>0 and r['Export']-r['ModuleBase']==images[role]['exports'][P.NAMES[c['Export']]],'Actual native task export RVA')
    require(r['Values']==[(~c['Expected']) if role=='control' else c['Expected']]*40,'Every complete native value or untouched sentinel')
    require(r['MemoryApi']=='K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX','Exact memory API')
    snaps=r['Snapshots'];require(len(snaps)==6 and [s['Stage'] for s in snaps]==STAGES,'Complete memory stages')
    previous=r['StartQpc'];peaks=[0,0,0]
    for s in snaps:
        q=s['Qpc'];require(len(q)==2 and all(type(v) is int for v in q) and 0<previous<=q[0]<=q[1]<=r['EndQpc'],'Ordered bracketed snapshot clocks');previous=q[1]
        require(all(type(s[f]) is int and s[f]>=0 for f in FIELDS),'Unsigned memory counters')
        require(0<s['WorkingSet']<=s['PeakWorkingSet'] and 0<s['PrivateUsage']<=s['PeakCommit'],'Current and lifetime memory bounds')
        current=[s['PeakWorkingSet'],s['PeakCommit'],s['PageFaultCount']];require(all(a<=b for a,b in zip(peaks,current)),'Monotonic lifetime peaks/faults');peaks=current

def summarize(records):
    def dist(values):return dict(values=values,min=min(values),median=statistics.median(values),max=max(values))
    result=[]
    for case,c in enumerate(cases()):
        rows={(r['Role'],r['ProcessIndex']):r for r in records if r['Case']==case}
        by_role={role:{stage:{f:dist([rows[role,i]['Snapshots'][si][f] for i in range(7)]) for f in FIELDS} for si,stage in enumerate(STAGES)} for role in ROLES}
        paired={stage:{f:dist([rows['sharpest',i]['Snapshots'][si][f]-rows['rust',i]['Snapshots'][si][f] for i in range(7)]) for f in FIELDS} for si,stage in enumerate(STAGES)}
        result.append(dict(case=case,name=c['Name'],by_role=by_role,sharpest_minus_rust=paired))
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
        identity=(r['PID'],r['ProcessCreationFileTime']);require(identity not in identities and previous<=begin<end,'Distinct sequential process creations')
        identities.add(identity);previous=end;records.append(r)
    a,b=(read(folder/(n+'.json')) for n in ['environment-before','environment-after'])
    require(all(a[k]==b[k] for k in ['Computer','OS','MemoryKB','CPU','Power']),'Stable machine/OS/memory capacity/CPU/power')
    for label in ['environment-before','environment-after']:
        check_tools(read(folder/(label+'-tools-a.json')),read(folder/(label+'-tools-b.json')))
        for name in [label+'.json',label+'-tools-a.json',label+'-tools-b.json']:require(read(folder/(name+'.json'))['exit_code']==0,'Actual successful environment command')
    require(inventory(folder)==read(folder/'manifest.json'),'Read-only verification retained frozen bytes')
    return dict(primary='Rust',policy=policy(),manifest_sha256=sha(folder/'manifest.json'),native_processes=len(records),native_values=32*7*2*40,
        control_processes=32*7,summary=summarize(records),timed=False,adopted=False,fresh_full_compiler_gate=False)

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('mode',choices=['prepare','run','verify']);p.add_argument('paths',nargs='+',type=Path);args=p.parse_args();paths=[n.resolve() for n in args.paths]
    if args.mode=='prepare':require(len(paths)==2,'prepare <native-probe> <new-prepared>');prepare(*paths)
    elif args.mode=='run':require(len(paths)==2,'run <prepared> <new-run>');run(*paths)
    else:require(len(paths)==1,'verify <run>');print(json.dumps(verify(paths[0]),indent=2))
