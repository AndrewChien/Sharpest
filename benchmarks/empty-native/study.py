"""Empty native executables: deployment bytes, observed dependencies and process lifetime baseline."""
import argparse
import datetime
import hashlib
import itertools
import json
import os
from pathlib import Path, PureWindowsPath
import shutil
import statistics
import subprocess
import time

import pe

ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
ROLES=['sharpest','rust','aot']
WINDOWS_MODULES={'ntdll.dll','kernel32.dll','kernelbase.dll','apphelp.dll','ucrtbase.dll','kernel.appcore.dll','msvcrt.dll',
    'advapi32.dll','sechost.dll','rpcrt4.dll','ole32.dll','msvcp_win.dll','gdi32.dll','bcrypt.dll','win32u.dll','gdi32full.dll',
    'user32.dll','combase.dll','imm32.dll','bcryptprimitives.dll'}
FEATURES='-sse3,-ssse3,-sse4.1,-sse4.2,-avx,-avx2,-bmi,-bmi2'
SOURCES=['Directory.Build.props','global.json','eng/benchmark-tool-state.ps1']+[
    'benchmarks/empty-native/'+n for n in ['Empty.sp','empty.rs','exit-control.rs','host.rs','pe.py','study.py','test_study.py','README.md','aot/Empty.csproj','aot/Program.cs','aot/packages.lock.json']]


def require(ok,message):
    if not ok:raise ValueError(message)


def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()


def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))


def save(p,value):
    with p.open('x',encoding='utf-8') as stream:json.dump(value,stream,ensure_ascii=False,indent=2)


def inventory(folder):
    return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file() and p!=folder/'manifest.json'}


def source_hashes():return {n:sha(ROOT/n) for n in SOURCES}


def policy():
    return dict(revision=1,roles=ROLES,processes_per_role=7,schedule=schedule(),
        workload='Unmodified normal empty console executable, Main returns zero; no user allocation or IO.',
        configuration='Windows x64, optimized speed, baseline x86-64, ordinary Rust std runtime, Sharpest native, .NET NativeAOT10.0.10 workstation GC. Debug information separate.',
        launch='CreateProcessW CREATE_NO_WINDOW, inherited environment, no profiler/debugger/injected probe; QPC before creation / after creation / after wait. Whole process launch-to-wait wall time, not Main execution or first instruction latency.',
        memory='GetProcessMemoryInfo after process exit, lifecycle PeakWorkingSet/PeakPagefileUsage and page faults. Current post-exit counters retained but never reported as steady state. No host or control subtraction; excludes allocator live heap.',
        dependencies='Separate DEBUG_ONLY_THIS_PROCESS launch: all actual CREATE_PROCESS/LOAD_DLL file paths with exact hashes and bytes. Debug launch excluded from time/memory. Normal image root PE imports/delay imports and all deploy files retained. Only the fixed known Windows module allowlist within SystemDirectory/WinSxS is an OS prerequisite, explicitly itemized. MSVC redistributable modules are app-local deployment files even if first discovered in System32. Unknown non-deployment modules reject completeness.',
        windows_module_allowlist=sorted(WINDOWS_MODULES),
        statistics='One batch, all seven raw values and min/median/max, paired signed Sharpest-Rust and Sharpest-AOT differences. No confidence interval, speed or acceptance threshold, warm-cache/cold-cache or causality claim. No retry/resampling based on results.',
        limits='Descriptive minimal-program deployment/startup/lifetime footprint only. No allocated workload, GC speed claim, steady RSS, arbitrary programs, cold boot, loader-independent algorithm cost or overall language acceptance.')


def schedule():
    orders=list(itertools.permutations(ROLES))
    return [dict(index=i,role=role) for i in range(7) for role in orders[i%6]]


def command(folder,args,name,env=None,expected=0):
    args=list(map(str,args));start=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
    with (folder/name).open('xb') as log:
        p=subprocess.Popen(args,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,env=env);code=p.wait()
    receipt=dict(command=args,pid=p.pid,exit_code=code,started_utc=start,
        completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick)
    save(folder/(name+'.receipt.json'),receipt)
    require(code==expected if expected is not None else code!=0,'Actual command status; retain '+str(folder/name))
    return receipt


def snapshot(folder,name):
    command(folder,['pwsh','-NoProfile','-File',ROOT/'eng/benchmark-tool-state.ps1'],name+'-tools.json')
    require(not any(not p['NodeFlag'] for p in read(folder/(name+'-tools.json'))),'No active build/test tools in observation')
    script="$o=Get-CimInstance Win32_OperatingSystem;$c=Get-CimInstance Win32_Processor;@{Computer=$env:COMPUTERNAME;OS=$o.Version;MemoryKB=$o.TotalVisibleMemorySize;FreeKB=$o.FreePhysicalMemory;CPU=@($c|Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);Power=@(powercfg /getactivescheme)}|ConvertTo-Json -Depth 4 -Compress"
    command(folder,['pwsh','-NoProfile','-Command',script],name+'.json')


def clean_environment():
    # Keep the recorded parent environment. Measurement targets do not use CLR JIT;
    # reject explicit startup injection instead of silently changing its contract.
    env=os.environ.copy()
    for name in ['COR_ENABLE_PROFILING','CORECLR_ENABLE_PROFILING','DOTNET_STARTUP_HOOKS','DOTNET_DiagnosticPorts']:
        require(env.get(name,'') in ['', '0'],'Unsupported observation injection '+name)
    env.update(SHARPEST_TARGET_CPU='x86-64',SHARPEST_TARGET_FEATURES=FEATURES)
    env.pop('SHARPEST_LLVM_PASSES',None)
    return env


def prepare(cli,folder):
    folder.mkdir(parents=True,exist_ok=False);before=source_hashes()
    for n in SOURCES:
        target=folder/'source'/n;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(ROOT/n,target)
    env=clean_environment();compiler={p.relative_to(cli.parent).as_posix():sha(p) for p in cli.parent.rglob('*') if p.is_file() and p.suffix in ['.dll','.json']}
    save(folder/'compiler.json',dict(cli=str(cli),files=compiler))
    command(folder,['dotnet','--info'],'dotnet-info.txt')
    command(folder,['rustc','-vV'],'rustc-info.txt')
    rustc=Path(subprocess.check_output(['rustup','which','rustc'],text=True).strip())
    save(folder/'tools.json',dict(rustc=str(rustc),rustc_sha256=sha(rustc),target='x86_64-pc-windows-msvc',cpu='x86-64',features=FEATURES,
        environment={k:v for k,v in sorted(env.items()) if k.startswith(('DOTNET_','COMPlus_','COR_','CORECLR_','SHARPEST_'))}))
    for name in ['sharpest','rust','aot']:(folder/'build'/name).mkdir(parents=True)
    command(folder,['dotnet',cli,'build',folder/'source/benchmarks/empty-native/Empty.sp','--profile','release','-o',folder/'build/sharpest/empty.exe'],'build-sharpest.log',env)
    command(folder,[rustc,folder/'source/benchmarks/empty-native/empty.rs','--edition=2024','--target=x86_64-pc-windows-msvc','--crate-name=empty_native',
        '-C','opt-level=2','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+FEATURES,
        '--emit=link='+str(folder/'build/rust/empty.exe')+',obj='+str(folder/'build/rust/empty.obj')+',llvm-ir='+str(folder/'build/rust/empty.ll')+',asm='+str(folder/'build/rust/empty.s')],
        'build-rust.log',env)
    project=folder/'source/benchmarks/empty-native/aot/Empty.csproj'
    command(folder,['dotnet','restore',project,'--locked-mode'],'restore-aot.log',env)
    command(folder,['dotnet','publish',project,'-c','Release','--no-restore','-o',folder/'build/aot'],'build-aot.log',env)
    for role in ROLES:
        deploy=folder/'deploy'/role;deploy.mkdir(parents=True)
        if role=='aot':
            for p in (folder/'build/aot').rglob('*'):
                if p.is_file() and p.suffix.lower() not in ['.pdb','.dbg']:
                    target=deploy/p.relative_to(folder/'build/aot');target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(p,target)
            require((deploy/'Empty.exe').is_file(),'NativeAOT normal published executable')
        else:shutil.copy2(folder/'build'/role/'empty.exe',deploy/'empty.exe')
    command(folder,[rustc,folder/'source/benchmarks/empty-native/host.rs','--edition=2024','-C','opt-level=2','-C','panic=abort','-C','target-cpu=x86-64','-o',folder/'host.exe'],'build-host.log',env)
    command(folder,[rustc,folder/'source/benchmarks/empty-native/exit-control.rs','--edition=2024','-C','opt-level=2','-C','panic=abort','-o',folder/'exit-control.exe'],'build-exit-control.log',env)
    command(folder,[folder/'host.exe','metadata'],'system.json')
    command(folder,[folder/'host.exe','calibrate'],'calibration.json')
    packaged=[];metadata=read(folder/'system.json')
    for role in ROLES:
        executable=folder/'deploy'/role/('Empty.exe' if role=='aot' else 'empty.exe')
        for stage in ['initial','packaged']:
            output=folder/f'prepare-dependencies-{role}-{stage}.json'
            command(folder,[folder/'host.exe','dependencies',executable,output],f'prepare-dependencies-{role}-{stage}.log')
            for event in read(output)['DebugEvents']:
                if event['Kind'] not in [3,6]:continue
                path=Path(event['Path'].removeprefix('\\\\?\\'));category=classify(str(path),metadata,executable.parent)
                if stage=='initial' and category=='runtime_prerequisite':
                    destination=executable.parent/path.name
                    require(not destination.exists(),'One redistributable source per filename')
                    shutil.copy2(path,destination);packaged.append(dict(role=role,source=str(path),destination=destination.name,bytes=path.stat().st_size,sha256=sha(path)))
                else:require(category in ['system','deployment'],'No unknown or unpackaged target dependency '+str(path))
    save(folder/'packaged-runtime.json',packaged)
    control=folder/'exit-control.json'
    command(folder,[folder/'host.exe','launch',folder/'exit-control.exe',control],'exit-control.log',expected=None)
    require(read(control)['ExitCode']==7,'Actual nonzero-exit control is retained')
    require(before==source_hashes(),'Preparation source bytes stable')
    require(compiler=={n:sha(cli.parent/n) for n in compiler},'Compiler inputs stable')
    # Published source projects can create ignored bin/obj; retain the original
    # frozen inputs only in source inventory, with build products under build.
    save(folder/'plan.json',dict(policy=policy(),sources=before,recorded_directory=str(folder),executables={r:'deploy/'+r+('/Empty.exe' if r=='aot' else '/empty.exe') for r in ROLES}))
    save(folder/'deployment.json',deployment(folder))
    save(folder/'manifest.json',inventory(folder))
    return verify_prepared(folder)


def deployment(folder):
    result={}
    for role in ROLES:
        base=folder/'deploy'/role;files=[]
        for p in sorted(base.rglob('*')):
            if p.is_file():
                row=dict(path=p.relative_to(base).as_posix(),bytes=p.stat().st_size,sha256=sha(p))
                if p.suffix.lower() in ['.exe','.dll']:row['pe']=pe.image(p.read_bytes())
                files.append(row)
        symbols=[dict(path=p.relative_to(folder/'build'/role).as_posix(),bytes=p.stat().st_size,sha256=sha(p))
            for p in sorted((folder/'build'/role).rglob('*')) if p.is_file() and p.suffix.lower() in ['.pdb','.dbg']]
        result[role]=dict(total_deployment_bytes=sum(f['bytes'] for f in files),files=files,separate_debug_symbols=symbols)
    return result


def verify_prepared(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact prepared bytes')
    plan=read(folder/'plan.json');require(plan['policy']==policy() and plan['sources']==source_hashes(),'Exact preparation policy and active sources')
    require(all(sha(folder/'source'/n)==h for n,h in plan['sources'].items()),'Exact frozen preparation sources')
    require(read(folder/'deployment.json')==deployment(folder),'Actual PE and full deployment inventory')
    calibration=read(folder/'calibration.json');require(calibration['Passed'] is True and calibration['Bytes']==16777216 and
        calibration['DuringPrivate']>=calibration['BeforePrivate']+16777216 and calibration['AfterPrivate']+16777216<=calibration['DuringPrivate'],'Actual memory positive calibration')
    control=read(folder/'exit-control.json');require(control['Mode']=='launch' and control['ExitCode']==7,'Actual nonzero exit control')
    receipt_names={n+'.receipt.json' for n in ['dotnet-info.txt','rustc-info.txt','build-sharpest.log','build-rust.log','restore-aot.log','build-aot.log',
        'build-host.log','build-exit-control.log','system.json','calibration.json','exit-control.log']}|{
            f'prepare-dependencies-{r}-{s}.log.receipt.json' for r in ROLES for s in ['initial','packaged']}
    require({p.name for p in folder.glob('*.receipt.json')}==receipt_names,'All seventeen preparation commands retained')
    for row in read(folder/'packaged-runtime.json'):
        path=folder/'deploy'/row['role']/row['destination']
        require(sha(path)==row['sha256'] and path.stat().st_size==row['bytes'],'App-local redistributable bytes retained')
    for p in folder.glob('*.receipt.json'):
        row=read(p);expected=p.name=='exit-control.log.receipt.json'
        require(row['exit_code']!=0 if expected else row['exit_code']==0,'Actual preparation receipt '+p.name)
        require(datetime.datetime.fromisoformat(row['started_utc'])<=datetime.datetime.fromisoformat(row['completed_utc']),'Preparation chronology')
    return dict(manifest_sha256=sha(folder/'manifest.json'),host_sha256=sha(folder/'host.exe'),deployment=read(folder/'deployment.json'))


def classify(path,metadata,deploy):
    value=str(PureWindowsPath(path.removeprefix('\\\\?\\'))).casefold()
    def within(root):
        root=str(PureWindowsPath(root)).rstrip('\\').casefold();return value==root or value.startswith(root+'\\')
    if within(str(deploy)):return 'deployment'
    name=PureWindowsPath(value).name
    if name.startswith(('vcruntime','msvcp140','concrt140')) and name.endswith('.dll'):return 'runtime_prerequisite'
    if name in WINDOWS_MODULES and (within(metadata['SystemDirectory']) or within(str(PureWindowsPath(metadata['WindowsDirectory'])/'WinSxS'))):return 'system'
    return 'external'


def module_inventory(record,metadata,deploy):
    rows=[]
    for event in record['DebugEvents']:
        if event['Kind'] not in [3,6]:continue
        path=Path(event['Path'].removeprefix('\\\\?\\'))
        rows.append(dict(kind=event['Kind'],path=event['Path'],base=event['Base'],classification=classify(str(path),metadata,deploy),
            bytes=path.stat().st_size,sha256=sha(path)))
    require(sum(r['kind']==3 for r in rows)==1,'Exactly one debug process image')
    require(all(r['classification'] in ['system','deployment'] for r in rows),'External non-system dependency must be packaged before completeness')
    return rows


def run(prepared,folder):
    receipt=verify_prepared(prepared);folder.mkdir(parents=True,exist_ok=False);shutil.copytree(prepared,folder/'prepared')
    save(folder/'plan.json',dict(policy=policy(),prepared=receipt,recorded_directory=str(folder),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    records=folder/'records';records.mkdir();snapshot(folder,'environment-before')
    host=folder/'prepared/host.exe';plan=read(folder/'prepared/plan.json')
    for row in schedule():
        name=f"{row['index']}-{row['role']}";executable=folder/'prepared'/plan['executables'][row['role']]
        command(records,[host,'launch',executable,records/(name+'.json')],name+'.log')
    snapshot(folder,'environment-after')
    # Debugger observations are intentionally performed after all normal launches.
    modules={};metadata=read(prepared/'system.json')
    for role in ROLES:
        executable=folder/'prepared'/plan['executables'][role];name='dependencies-'+role
        command(records,[host,'dependencies',executable,records/(name+'.json')],name+'.log')
        modules[role]=module_inventory(read(records/(name+'.json')),metadata,executable.parent)
    save(folder/'modules.json',modules);save(folder/'manifest.json',inventory(folder))
    return verify(folder)


def dist(values):return dict(values=values,min=min(values),median=statistics.median(values),max=max(values))


def summarize(records):
    def values(role,field):
        if field=='LaunchToWaitMs':return [1000*(records[i,role]['Qpc'][2]-records[i,role]['Qpc'][0])/records[i,role]['QpcFrequency'] for i in range(7)]
        return [records[i,role]['Memory'][field] for i in range(7)]
    fields=['LaunchToWaitMs','PeakWorkingSet','PeakCommit','PageFaultCount']
    result=dict(roles={r:{f:dist(values(r,f)) for f in fields} for r in ROLES})
    for other in ['rust','aot']:
        result['sharpest_minus_'+other]={f:dist([a-b for a,b in zip(values('sharpest',f),values(other,f))]) for f in fields}
    return result


def check_record(record,receipt,mode,host,exe,output):
    require(record['Revision']==1 and record['Mode']==mode and record['Host']==str(host) and record['Executable']==str(exe),'Exact actual executable observation')
    require(receipt['command']==list(map(str,[host,mode,exe,output])) and receipt['exit_code']==0 and receipt['pid']==record['HostPID'],'Actual parent launch receipt')
    begin,end=(datetime.datetime.fromisoformat(receipt[k]) for k in ['started_utc','completed_utc'])
    created=record['CreationFileTime']/1e7-11644473600;exited=record['ExitFileTime']/1e7-11644473600
    require(begin<end and begin.timestamp()-.2<=created<=exited<=end.timestamp()+.2 and record['PID']>0 and record['TID']>0,'Child process creation identity and lifetime')
    q=record['Qpc'];require(record['ExitCode']==0 and record['QpcFrequency']>0 and len(q)==3 and 0<q[0]<=q[1]<=q[2],'Complete normal exit and clock bracket')
    require((q[2]-q[0])/record['QpcFrequency']<=receipt['elapsed_seconds']+.2,'Child launch interval fits actual parent invocation')
    if mode=='launch':
        require(record['DebugEvents']==[] and record['Memory'] is not None,'Uninstrumented launch memory')
        m=record['Memory'];require(all(type(v) is int and v>=0 for v in m.values()) and m['PeakWorkingSet']>0 and m['PeakCommit']>0,'Real nonzero lifetime counters')
        require(m['PostExitWorkingSet']<=m['PeakWorkingSet'] and m['PostExitPrivate']<=m['PeakCommit'],'Retained post-exit counters are not steady state')
    else:
        require(record['Memory'] is None,'Debugger run excluded from normal memory/timing')
        exceptions=[e for e in record['DebugEvents'] if e['Kind']==1]
        require(exceptions==[dict(Kind=1,Exception=0x80000003,FirstChance=1)],'Only initial debugger breakpoint, no target exception')
        require(all(e['Base']>0 and e['Path'] for e in record['DebugEvents'] if e['Kind'] in [3,6]),'Actual complete image identities')


def verify(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact complete observation inventory')
    plan=read(folder/'plan.json');require(plan['policy']==policy(),'Fixed observation policy')
    require(verify_prepared(folder/'prepared')==plan['prepared'],'Frozen preparation receipt')
    require({p.name for p in (folder/'records').glob('*.log.receipt.json')}==
        {f"{r['index']}-{r['role']}.log.receipt.json" for r in schedule()}|{'dependencies-'+r+'.log.receipt.json' for r in ROLES},'All twenty-four actual launches retained')
    recorded=Path(plan['recorded_directory']);host=recorded/'prepared/host.exe';executables=read(folder/'prepared/plan.json')['executables'];records={};ids=set();previous=None
    for row in schedule():
        name=f"{row['index']}-{row['role']}";r=read(folder/'records'/(name+'.json'));launch=read(folder/'records'/(name+'.log.receipt.json'))
        exe=recorded/'prepared'/executables[row['role']];check_record(r,launch,'launch',host,exe,recorded/'records'/(name+'.json'))
        identity=(r['PID'],r['CreationFileTime']);require(identity not in ids,'Independent child process identity');ids.add(identity)
        begin,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
        require(previous is None or previous<=begin,'Sequential actual launches');previous=end;records[row['index'],row['role']]=r
    modules=read(folder/'modules.json');require(set(modules)==set(ROLES),'All dependency roles')
    for role in ROLES:
        name='dependencies-'+role;r=read(folder/'records'/(name+'.json'));launch=read(folder/'records'/(name+'.log.receipt.json'))
        exe=recorded/'prepared'/executables[role];check_record(r,launch,'dependencies',host,exe,recorded/'records'/(name+'.json'))
        expected=[e for e in r['DebugEvents'] if e['Kind'] in [3,6]];actual=modules[role]
        require(len(actual)==len(expected),'Every actual lifetime image included')
        for a,e in zip(actual,expected):
            require((a['kind'],a['base'],a['path'])==(e['Kind'],e['Base'],e['Path']) and a['bytes']>0 and len(a['sha256'])==64,'Complete dependency file identity')
            require(a['classification']==classify(a['path'],read(folder/'prepared/system.json'),exe.parent) and a['classification'] in ['system','deployment'],'Declared dependency boundary')
            if a['classification']=='deployment':
                local=folder/'prepared/deploy'/role/PureWindowsPath(a['path']).name
                require(local.is_file() and sha(local)==a['sha256'] and local.stat().st_size==a['bytes'],'Packaged observed dependency byte identity')
    for name in ['environment-before','environment-after']:
        require(not any(not r['NodeFlag'] for r in read(folder/(name+'-tools.json'))),'Recorded absence of build/test tools')
        for suffix in ['.json','-tools.json']:
            require(read(folder/(name+suffix+'.receipt.json'))['exit_code']==0,'Successful environment observation command')
    before=read(folder/'environment-before.json');after=read(folder/'environment-after.json')
    require(all(before[k]==after[k] for k in ['Computer','OS','MemoryKB','CPU','Power']),'Stable recorded machine, OS, CPU and power configuration')
    return dict(passed=True,policy=policy(),processes=21,dependency_processes=3,
        deployment=read(folder/'prepared/deployment.json'),measurements=summarize(records),modules=modules,
        manifest_sha256=sha(folder/'manifest.json'),resampled=False,performance_accepted=False,overall_language_accepted=False)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','run','verify-prepared','verify']);parser.add_argument('paths',nargs='+',type=Path)
    args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    require(len(paths)==(2 if args.mode in ['prepare','run'] else 1),'Exact command arguments')
    result={'prepare':prepare,'run':run,'verify-prepared':verify_prepared,'verify':verify}[args.mode](*paths)
    print(json.dumps(result,ensure_ascii=False,indent=2))
