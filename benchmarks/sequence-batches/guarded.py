"""Freeze and preflight the observed scan carrier; never grants performance acceptance."""
import argparse,datetime,importlib.util,json,os,shutil,struct,subprocess,sys,time
from pathlib import Path
sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
spec=importlib.util.spec_from_file_location('scan_candidate_protocol',HERE/'candidate-timing.py');T=importlib.util.module_from_spec(spec);spec.loader.exec_module(T)
S=T.S
require,sha,read,save=S.require,S.sha,S.read,S.save
OBSERVER=HERE.parent/'fastenshtein/execution-observer'
O=S.load('scan_execution_controls',OBSERVER/'observe.py')
PREFIX='benchmarks/sequence-batches/'
SOURCES=[PREFIX+n for n in ['guarded.py','guarded-host.rs','test_guarded.py','candidate-timing.py','candidate-host.rs','timing.py','study.py']]
SOURCES+=['benchmarks/fastenshtein/execution-observer/'+n for n in O.SOURCES]
HELPER=PREFIX+'image-helper.py'
STORE_SOURCES=[PREFIX+n for n in ['store-paths.py','test_store_paths.py','cleanup.py']]+[
    'eng/ablate-append-passes.py','eng/candidates/NativeLlvm.StorePaths.cs',
    'eng/candidates/StorePathCandidateTests.cs','lib/Sharpest.Text/Utf8.sp']

GUARD_STORE_SOURCES=[PREFIX+n for n in ['guard-store.py','test_guard_store.py']]+['eng/candidates/GuardStoreCandidateTests.cs']
CANDIDATE_VERIFIERS={'store':'store-paths.py','guard-store':'guard-store.py'}


def source_names(kind='thread'):
    require(kind in ['thread',*CANDIDATE_VERIFIERS],'Explicit known compiler candidate kind')
    return SOURCES+[HELPER]+(STORE_SOURCES if kind in CANDIDATE_VERIFIERS else [])+(GUARD_STORE_SOURCES if kind=='guard-store' else [])


def schedule():
    return [(i,p) for i in range(7) for p in (list(O.PROFILES) if i%2==0 else list(reversed(O.PROFILES)))]


def policy(kind='thread'):
    source_names(kind)
    value=dict(format='SCANB273',footer='ENDSB273',revision=1,timed=False,performance_acceptance=False,production_change=False,
        scan_schedule=[list(v) for v in schedule()],check_calls=128,check_samples=2,check_warmups=0,
        controls=O.policy(),future_timing=T.policy(),
        execution='Original byte-for-byte execution.rs. Both normal and guarded profiles, CPU2, boost disabled; owned dedicated process only. Active settings read before/after every call window; exact original settings read back before success footer.',
        observation='Length-prefixed full raw JSON snapshots outside QPC windows. FILETIME CPU deltas cover the wider observation bracket. Retain signed wall-minus-CPU and raw cycles; no cycle/time conversion, sample correction or ExitTime interpretation.',
        scope='Preflight only: fourteen complete scan checks, two actual wrong-expected controls and one invalid profile. Companion busy/sleep/competition controls use unchanged observer.rs and execution.rs, not the scan exe. Passing controls is not A/A qualification. No formal timing in this tool; a separate prospective batch must keep all original cases, budgets, statistics and regression gates.')
    if kind in CANDIDATE_VERIFIERS:value['candidate_kind']=kind
    return value


def host_contract(source):
    old=(source/'candidate-host.rs').read_text(encoding='utf-8');new=(source/'guarded-host.rs').read_text(encoding='utf-8')
    for begin,end in [('fn js(', 'fn main()')]:
        require(old[old.index(begin):old.index(end)]==new[new.index(begin):new.index(end)],
                'Unchanged loader helpers, schedule, input, loops and result checks')


def exact(stream,count):
    value=stream.read(count);require(len(value)==count,'Complete binary record');return value


def object_record(stream):
    count=struct.unpack('<I',exact(stream,4))[0];require(0<count<100000,'Bounded JSON record')
    return json.loads(exact(stream,count))


def snapshot(value,original,previous,launch,profile=None,applied=None):
    require(set(value)=={'qpc','pid','tid','processor','settings','thread_times','process_times','cycles'},'Complete raw snapshot fields')
    require(value['pid']==original['pid']==launch['pid']>0 and value['tid']==original['tid']>0,'Actual stable process/thread identity')
    require(len(value['qpc'])==2 and launch['qpc_before']<=value['qpc'][0]<=value['qpc'][1]<=launch['qpc_after'] and
            (previous is None or previous['qpc'][1]<=value['qpc'][0]),'Ordered external snapshot brackets')
    O.settings(value['settings'])
    require(all(value['settings'][k]==original['settings'][k] for k in ['process_mask','system_mask','groups']),'Unchanged process affinity')
    require(len(value['processor'])==2 and value['processor'][0]==0 and 0<=value['processor'][1]<64 and
            value['settings']['affinity']['mask']&(1<<value['processor'][1]),'Observed allowed processor')
    begin,end=[datetime.datetime.fromisoformat(launch[k]).timestamp() for k in ['started_utc','completed_utc']]
    for field in ['thread_times','process_times']:
        times=value[field]
        require(len(times)==4 and all(isinstance(t,int) and 0<=t<2**64 for t in times),'Raw live FILETIME counters')
        require(times[0]==original[field][0] and begin-.2<=times[0]/1e7-11644473600<=end,'Actual stable creation')
        if previous:require(all(times[k]>=previous[field][k] for k in [2,3]),'Monotone CPU counters')
    # ExitTime is undefined for live threads/processes. Preserve it without testing for zero.
    require(isinstance(value['cycles'],int) and 0<=value['cycles']<2**64 and
            (previous is None or value['cycles']>=previous['cycles']),'Monotone raw cycles')
    if profile is not None:
        require((value['settings']['class'],value['settings']['relative_priority'],value['settings']['boost_disabled'])==(*O.PROFILES[profile],1) and
                value['settings']['affinity']==dict(mask=4,group=0,reserved=[0,0,0]) and value['processor']==[0,2],
                'Actual requested settings and CPU2')
        require(value['settings']==applied['settings'],'Retained applied settings')


def accounting(start,end,before,after,frequency):
    thread=sum(after['thread_times'][k]-before['thread_times'][k] for k in [2,3])
    process=sum(after['process_times'][k]-before['process_times'][k] for k in [2,3])
    wall=(end-start)*1000/frequency
    return dict(wall_ms=wall,observation_ms=(after['qpc'][1]-before['qpc'][0])*1000/frequency,
        thread_ticks=thread,process_ticks=process,signed_wall_minus_thread_ms=wall-thread/10000,
        raw_cycle_delta=after['cycles']-before['cycles'])


def arguments(inputs,index,mode,output,profile,negative=False):
    return T.arguments(inputs,index,mode,output,negative)+[profile]


def filename(index,profile):return f'check-{index}-{profile}.bin'


def completed_suffix(data):
    at=data.rfind(b'ENDSB273')
    if at<0 or len(data)<at+32:return False
    size=struct.unpack_from('<I',data,at+28)[0]
    return 0<size<100000 and at+32+size==len(data)


def parse(path,launch,recorded,index,profile,checking=True,pe=None,output_name=None):
    inputs=path.parent/'prepared/inputs';mode='check' if checking else 'time'
    args=arguments(recorded/'prepared/inputs',index,mode,recorded/(output_name or filename(index,profile)),profile)
    require([launch[k] for k in ['index','profile','command','exit_code']]==[index,profile,args,0],'Actual observed invocation')
    begin,end=[datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']]
    require(begin<end and launch['elapsed_seconds']>0 and 0<launch['qpc_before']<launch['qpc_after'] and launch['frequency']>0,'Actual launch clocks')
    pe=pe or S.load('scan_observed_pe',path.parent/'prepared/source'/HELPER)
    images={name:pe.image(inputs/(name+'.dll')) for name in T.MODULES};host=pe.image(inputs/'host.exe')[0]
    rows=[];total=0
    with path.open('rb') as f:
        require(exact(f,8)==b'SCANB273','Observed binary magic');meta=object_record(f)
        require([meta[k] for k in ['Carrier','Index','Testing','Warmups','Samples','LoadOrder']]==
                ['Native',index,checking,0 if checking else 2,2 if checking else 16,T.LOADS[index]],'Native scan protocol')
        require(meta['PID']==launch['pid']>0 and meta['TID']>0 and meta['Frequency']==launch['frequency'],'Actual identity/frequency')
        require(meta['Affinity']==4 and meta['Clr']==[0,0,0],'Native carrier and affinity')
        execution=meta['Execution'];require(set(execution)=={'Profile','Original','Applied'} and execution['Profile']==profile,'Exact execution metadata')
        original,applied=execution['Original'],execution['Applied']
        snapshot(original,original,None,launch);snapshot(applied,original,original,launch,profile,applied)
        require(meta['Creation']==original['process_times'][0] and meta['TID']==original['tid'] and
                meta['PreviousAffinity']==original['settings']['affinity']['mask'] and applied['qpc'][1]<=meta['Start']<=launch['qpc_after'],'Original identity and applied-before-start')
        require(meta['Host']==args[0] and meta['HostBase']>0 and len(meta['Loops'])==len(set(meta['Loops']))==2 and
                all(any(a<=p-meta['HostBase']<b for a,b in host) for p in meta['Loops']),'Actual host loop addresses')
        require(len(meta['Modules'])==8 and len({m['Base'] for m in meta['Modules']})==4 and meta['Output']>0 and meta['Output']%4==0,'Eight roles, four modules and aligned output')
        require(all(meta['Modules'][i]==meta['Modules'][i+1] for i in [0,2,4,6]),'A/A identical loaded module and export addresses')
        for side,module in enumerate(meta['Modules']):
            image=images[T.MODULES[side//2]]
            require(module['Base']>0 and module['Path']==str(recorded/'prepared/inputs'/T.ROLE_FILES[side]),'Actual DLL path/base')
            for key,names in [('Scalars',S.NAMES),('Batches',[n+'_batch' for n in S.NAMES])]:
                require([v-module['Base'] for v in module[key]]==[image[1][n] for n in names] and
                        all(any(a<=v-module['Base']<b for a,b in image[0]) for v in module[key]),'Actual export addresses')
        previous=applied;last=meta['Start']
        for ci,si,mi,ki in T.sequence(index,checking):
            case,sample,mode,side,calls,start,finish,tc,pc,first,last_cpu=T.ROW.unpack(exact(f,T.ROW.size));c=S.cases()[ci]
            require((case,sample,mode,side,calls)==(ci,si,mi,ki,128 if checking else c['calls']),'Exact scan inventory/order/budget')
            require(last<=start<=finish<=launch['qpc_after'] and (checking or start<finish) and min(tc,pc)>=0 and first==last_cpu==2,'Pinned monotonic window clocks')
            require(struct.unpack('<I',exact(f,4))[0]==1 and struct.unpack('<iI',exact(f,8))==(c['expected'],calls),'Every actual result in canonical RLE')
            require(struct.unpack('<8i',exact(f,32))==(0x5A5A5A5A,)*8,'Both complete guards')
            before,after=object_record(f),object_record(f)
            snapshot(before,original,previous,launch,profile,applied);snapshot(after,original,before,launch,profile,applied)
            require(last<=before['qpc'][0]<=before['qpc'][1]<=start<=finish<=after['qpc'][0],'Observations outside complete call window')
            row=accounting(start,finish,before,after,meta['Frequency'])
            if not checking:row['seconds']=(finish-start)/meta['Frequency']
            require((tc,pc)==(row['thread_ticks'],row['process_ticks']),'CPU fields match wider raw snapshots')
            rows.append(dict(case=case,sample=sample,mode=mode,side=side,calls=calls,**row));total+=calls
            previous=after;last=finish
        require(exact(f,8)==b'ENDSB273','Completed observed footer');count,finish,mask=struct.unpack('<IqQ',exact(f,20));restored=object_record(f)
        snapshot(restored,original,previous,launch)
        require(count==len(rows) and restored['qpc'][1]<=finish<=launch['qpc_after'] and mask==meta['PreviousAffinity'] and
                restored['settings']==original['settings'] and not f.read(1),'Complete inventory, actual restoration and EOF')
    return dict(index=index,profile=profile,identity=[meta['PID'],meta['Creation']],windows=len(rows),results=total,
        snapshots=2*len(rows)+3,settings_restored=True,rows=rows)


def source_map(folder):return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file()}


def build_args(compiler,folder):
    return [compiler,folder/'source'/PREFIX/'guarded-host.rs','--edition=2024','--target','x86_64-pc-windows-msvc','-D','warnings',
        '-C','opt-level=2','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','--emit=link,asm','--crate-name','scan_guarded_host','-o',folder/'inputs/host.exe']


def prepare(parent,candidate,folder,parent_digest,candidate_digest,kind='thread'):
    names=source_names(kind)
    require(os.name=='nt','Windows native preflight');O.pinned(parent,parent_digest);O.pinned(candidate,candidate_digest)
    origin=read(candidate/'origin.json')
    require(Path(origin['prepared'])==parent and origin['prepared_manifest_sha256']==parent_digest,'Same frozen parent and candidate origin')
    candidate_validation=None
    if kind in CANDIDATE_VERIFIERS:
        verifier=S.load('guarded_compiler_candidate',HERE/CANDIDATE_VERIFIERS[kind])
        candidate_validation=verifier.verify(candidate)
    folder.mkdir(parents=True,exist_ok=False);(folder/'inputs').mkdir();source=folder/'source'
    for name in names:
        target=source/name;target.parent.mkdir(parents=True,exist_ok=True)
        shutil.copy2(parent/'source/image-helper.py' if name==HELPER else S.ROOT/name,target)
    host_contract(source/PREFIX)
    for name,path in zip(T.MODULES,T.libraries(parent,candidate,kind)):shutil.copy2(path,folder/'inputs'/(name+'.dll'))
    (folder/'inputs/inputs.bin').write_bytes(S.bundle());wrong=bytearray(S.bundle());struct.pack_into('<i',wrong,24,S.cases()[0]['expected']^1);(folder/'inputs/wrong.bin').write_bytes(wrong)
    compiler=Path(subprocess.check_output(['rustup','which','rustc'],text=True).strip());version=subprocess.check_output([compiler,'-vV'],text=True)
    require('host: x86_64-pc-windows-msvc' in version,'Explicit Win64 Rust toolchain')
    O.prepare(folder/'controls-prepared')
    plan=dict(policy=policy(kind),cases=S.cases(),recorded_directory=str(folder),
        origins=dict(parent=str(parent),candidate=str(candidate),parent_sha256=parent_digest,candidate_sha256=candidate_digest),
        sources=source_map(source),compiler=str(compiler),compiler_sha256=sha(compiler),rustc_version=version,
        controls_sha256=sha(folder/'controls-prepared/manifest.json'))
    if kind in CANDIDATE_VERIFIERS:plan.update(candidate_kind=kind,candidate_validation=candidate_validation)
    save(folder/'plan.json',plan)
    S.command(folder,build_args(compiler,folder),'host-build.log')
    require(sha(compiler)==read(folder/'plan.json')['compiler_sha256'],'Unchanged actual compiler')
    save(folder/'manifest.json',S.inventory(folder));prepared(folder,sha(folder/'manifest.json'))
    print('prepared_manifest_sha256',sha(folder/'manifest.json'),flush=True)


def prepared(folder,digest,match_current=True):
    O.pinned(folder,digest);plan=read(folder/'plan.json');source=folder/'source'
    kind=plan.get('candidate_kind','thread');names=source_names(kind)
    require(plan['policy']==policy(kind) and plan['cases']==S.cases() and set(plan['sources'])==set(names) and
            source_map(source)==plan['sources'],'Frozen full protocol and dependencies')
    host_contract(source/PREFIX)
    if match_current:require(all(sha(S.ROOT/n)==plan['sources'][n] for n in names if n!=HELPER),'Exact current prospective sources')
    O.prepared(folder/'controls-prepared',plan['controls_sha256'],match_current)
    require(all(sha(source/'benchmarks/fastenshtein/execution-observer'/n)==sha(folder/'controls-prepared/source'/n) for n in O.SOURCES),'Byte-identical guard and companion control dependencies')
    build=read(folder/'host-build.log.command.json');recorded=Path(plan['recorded_directory'])
    require(build['command']==list(map(str,build_args(plan['compiler'],recorded))) and build['exit_code']==0 and build['pid']>0,'Actual guarded host build')
    origin=plan['origins'];parent,candidate=Path(origin['parent']),Path(origin['candidate'])
    for path,key in [(parent,'parent_sha256'),(candidate,'candidate_sha256')]:O.pinned(path,origin[key])
    candidate_origin=read(candidate/'origin.json')
    require(Path(candidate_origin['prepared'])==parent and candidate_origin['prepared_manifest_sha256']==origin['parent_sha256'],'Same original parent/candidate preparation')
    if kind in CANDIDATE_VERIFIERS:
        verifier=S.load('guarded_candidate_policy',source/PREFIX/CANDIDATE_VERIFIERS[kind])
        require(plan['candidate_validation']['policy']==verifier.policy()==candidate_origin['policy'],'Declared candidate kind matches frozen compiler policy')
        require(plan['candidate_validation']['manifest_sha256']==origin['candidate_sha256'] and
                plan['candidate_validation']['policy']==candidate_origin['policy'] and
                candidate_origin['compiler_source_after'].keys()-candidate_origin['compiler_source_before'].keys()=={'src/Sharpest.Compiler/NativeLlvm.StorePaths.cs'},'Actual store compiler verification and added source')
    require(all(sha(folder/'inputs'/(n+'.dll'))==sha(p) for n,p in zip(T.MODULES,T.libraries(parent,candidate,kind))),'Exact original parent/candidate/two Rust DLLs')
    require((folder/'inputs/inputs.bin').read_bytes()==S.bundle(),'Exact full input')
    wrong=bytearray(S.bundle());struct.pack_into('<i',wrong,24,S.cases()[0]['expected']^1)
    require((folder/'inputs/wrong.bin').read_bytes()==wrong and set(T.T.input_inventory(folder/'inputs'))==
            {n+'.dll' for n in T.MODULES}|{'host.exe','host.s','host.pdb','inputs.bin','wrong.bin'},'Exact negative input and native products')
    return plan


def invoke(inputs,index,profile,path,negative=False,mode='check'):
    args=arguments(inputs,index,mode,path,profile,negative);before=T.T.input_inventory(inputs)
    start=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter();qpc=T.T.qpc()
    with path.with_suffix('.log').open('xb') as log:
        process=subprocess.Popen(args,stdout=log,stderr=subprocess.STDOUT,cwd=S.ROOT);code=process.wait()
    record=dict(index=index,profile=profile,command=args,pid=process.pid,exit_code=code,started_utc=start,
        completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick,
        qpc_before=qpc,qpc_after=T.T.qpc(),frequency=T.T.frequency(),inputs_before=before,inputs_after=T.T.input_inventory(inputs))
    save(path.with_suffix('.launch.json'),record);require(before==record['inputs_after'],'Stable actual input inventory')
    require(code!=0 if negative or profile not in O.PROFILES else code==0,'Native preflight failed; preserve batch')
    return record


def run(preparation,folder,digest):
    plan=prepared(preparation,digest);folder.mkdir(parents=True,exist_ok=False);shutil.copytree(preparation,folder/'prepared')
    save(folder/'plan.json',dict(policy=plan['policy'],prepared_sha256=digest,recorded_directory=str(folder)))
    T.T.snapshot(folder,'before.json')
    O.run(folder/'prepared/controls-prepared',folder/'controls',plan['controls_sha256'])
    control_digest=sha(folder/'controls/manifest.json');save(folder/'controls-link.json',dict(manifest_sha256=control_digest))
    controls=O.verify(folder/'controls',control_digest);save(folder/'controls-report.json',controls)
    require(controls['controls_passed'],'Companion controls failed; preserve batch, no retry')
    inputs=folder/'prepared/inputs'
    for index,profile in schedule():
        path=folder/filename(index,profile);launch=invoke(inputs,index,profile,path);parsed=parse(path,launch,folder,index,profile)
        print('Completed observed check',index,profile,parsed['windows'],flush=True)
    for profile in O.PROFILES:invoke(inputs,0,profile,folder/('wrong-'+profile+'.bin'),True)
    invoke(inputs,0,'realtime',folder/'invalid.bin')
    T.T.snapshot(folder,'after.json');prepared(preparation,digest)
    save(folder/'report.json',analyze(folder));save(folder/'manifest.json',S.inventory(folder))
    print('batch_manifest_sha256',sha(folder/'manifest.json'),flush=True)


def analyze(folder):
    plan=read(folder/'plan.json')
    preparation=prepared(folder/'prepared',plan['prepared_sha256'],False);recorded=Path(plan['recorded_directory']);inputs=folder/'prepared/inputs'
    require(plan['policy']==preparation['policy'],'Predeclared preflight scope and candidate kind')
    require(read(folder/'controls/plan.json')['prepared_sha256']==preparation['controls_sha256'],'Companion controls from the same frozen guard build')
    controls=O.verify(folder/'controls',read(folder/'controls-link.json')['manifest_sha256'])
    require(controls==read(folder/'controls-report.json') and controls['controls_passed'],'Complete known controls')
    checks=[];identities=set();last=None;inventory=T.T.input_inventory(inputs)
    for index,profile in schedule():
        path=folder/filename(index,profile);launch=read(path.with_suffix('.launch.json'))
        require(launch['inputs_before']==launch['inputs_after']==inventory,'Actual immutable scan inputs')
        begin,end=[datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']]
        require(last is None or last<=begin,'Sequential actual scan processes');last=end
        row=parse(path,launch,recorded,index,profile);identity=tuple(row['identity']);require(identity not in identities,'Independent actual scan processes');identities.add(identity);checks.append(row)
    for profile in list(O.PROFILES)+['realtime']:
        wrong=profile!='realtime';path=folder/('wrong-'+profile+'.bin' if wrong else 'invalid.bin');launch=read(path.with_suffix('.launch.json'))
        require(launch['command']==arguments(recorded/'prepared/inputs',0,'check',recorded/path.name,profile,wrong) and
                launch['index']==0 and launch['profile']==profile and launch['pid']>0 and launch['exit_code']!=0 and
                launch['inputs_before']==launch['inputs_after']==inventory,'Actual negative invocation')
        message='Every logical result must match' if wrong else 'Expected normal or guarded profile'
        require(message in path.with_suffix('.log').read_text(encoding='utf-8',errors='replace'),'Actual native refusal reason')
        if wrong:
            require(path.exists() and not completed_suffix(path.read_bytes()),'Wrong result refused without completion suffix')
        else:require(not path.exists(),'Invalid profile refused before output creation')
    return dict(kind='observed-scan-preflight-only',timed=False,performance_acceptance=False,adopted=False,production_change=False,
        controls_passed=True,companion_processes=42,scan_processes=14,negative_processes=3,
        windows=sum(c['windows'] for c in checks),results=sum(c['results'] for c in checks),snapshots=sum(c['snapshots'] for c in checks),
        all_settings_restored=all(c['settings_restored'] for c in checks),checks=checks)


def verify(folder,digest):
    O.pinned(folder,digest);report=analyze(folder);require(report==read(folder/'report.json'),'Exact read-only replay report');O.pinned(folder,digest);return report


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('action',choices=['prepare','run','verify']);p.add_argument('paths',type=Path,nargs='+')
    p.add_argument('--parent-sha256');p.add_argument('--candidate-sha256');p.add_argument('--manifest-sha256');p.add_argument('--candidate-kind',choices=['thread','store','guard-store']);a=p.parse_args();paths=[v.resolve() for v in a.paths]
    require(a.action=='prepare' or a.candidate_kind is None,'Candidate kind is declared only when preparing')
    if a.action=='prepare':
        require(len(paths)==3 and a.parent_sha256 and a.candidate_sha256 and not a.manifest_sha256,'prepare <parent> <candidate> <new> --parent-sha256 ... --candidate-sha256 ...')
        prepare(*paths,a.parent_sha256,a.candidate_sha256,a.candidate_kind or 'thread')
    elif a.action=='run':
        require(len(paths)==2 and a.manifest_sha256,'run <prepared> <new> --manifest-sha256 ...');run(*paths,a.manifest_sha256)
    else:
        require(len(paths)==1 and a.manifest_sha256,'verify <batch> --manifest-sha256 ...');print(json.dumps(verify(paths[0],a.manifest_sha256),ensure_ascii=False,indent=2))
