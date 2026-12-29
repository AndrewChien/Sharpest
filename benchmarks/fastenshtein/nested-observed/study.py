"""Five fixed-base roles with directly observed task-local execution settings."""
from pathlib import Path
import argparse,datetime,gzip,importlib.util,itertools,json,math,shutil,statistics,struct,subprocess,tempfile,time
ROOT=Path(__file__).resolve().parents[3]
def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module
NATIVE=load('observed_native',ROOT/'benchmarks/fastenshtein/nested-observed/native.py')
FIXED=load('fixed_carrier_helpers',ROOT/'benchmarks/fastenshtein/nested-fixed/study.py')
OBSERVE=load('execution_observer',ROOT/'benchmarks/fastenshtein/execution-observer/observe.py')
PE=load('fixed_loading_pe',ROOT/'benchmarks/fastenshtein/nested-fixed/pe.py')
REFERENCE=load('single_column_pe',ROOT/'benchmarks/fastenshtein/initialization/measure.py')
require,sha,read,save=NATIVE.require,NATIVE.sha,NATIVE.read,NATIVE.save
SIDES=['before','duplicate','reference','after','rust'];ORDERS=list(itertools.permutations(range(5)))
PAIRS=[order for order in ORDERS if order<order[::-1]]
GROUP=struct.Struct('<iiqqqqII');CHUNK=struct.Struct('<iiiiqq')
AGGREGATES=[('main17',list(range(15))+[18,19]),('all20',list(range(20))),('single26',list(range(20,46))),('all46',list(range(46)))]
SOURCES=FIXED.SOURCES+['benchmarks/fastenshtein/nested-observed/'+n for n in ['study.py','native.py','host.rs','test_study.py','README.md']]+[
    'benchmarks/fastenshtein/execution-observer/'+n for n in OBSERVE.SOURCES]

def inventory(folder):return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file() and p!=folder/'manifest.json'}
def sources():return {name:sha(ROOT/name) for name in SOURCES}
def policy():
    return dict(revision=248,roles=SIDES,processes=7,epochs=5,samples_per_epoch=5,samples=25,warmups=8,affinity_cpu=2,cases=46,family=50,chunks_per_side=48,
        execution=dict(profile='guarded',process_class=0x8000,relative_thread_priority=2,boost_disabled=1,group=0,mask=4,single_group_only=True,
            observation='Original/applied settings; before-load/after-warmup/after-unload phase snapshots; before/after every complete group outside all timed chunks; actual restoration before successful footer. Bracketed QPC, raw FILETIME and raw cycles. Never infer instantaneous dynamic priority, off-CPU time or elapsed time from cycles; never filter or correct wall timings.',
            known_controls=dict(manifest_sha256='8146ab95d3fa482927433703e2a80bd0860cc54218626bde7592331f9558806b',archive_manifest_sha256='537a8c3685be1ebe9f2891584d0829bba6e7215b4df25f503043f1090aea36f1',processes=42)),
        fixed_bases=PE.BASES,load_orders=[[load_order(p,e) for e in range(5)] for p in range(7)],aggregates=[name for name,_ in AGGREGATES],
        chronology='Protocol committed before new timing and implementation. Untimed fixed mapping and occupied-slot observations may precede commit. One independent qualification with current compiler before any production edit, then one candidate batch only. Preserve round242 protection failures and failed243/244 qualifications.',
        statistic='Within each process, equal mean of five epoch medians of five paired log ratios of48-chunk service sums; equal-case aggregate logs; geometric mean across7 processes; exact1716 compositions/7^7 weights; each tail alpha=.05/50 separately per comparison.',
        qualification='Every duplicate/before case and aggregate interval inside[1/1.03,1.03], every logical role service>=5ms, each of all five roles visits the same five actual module bases exactly once per process, every epoch actually unloaded. Smoke never qualifies; failed independent qualification blocks implementation and candidate sampling.',
        protection='Every candidate after/before and after/reference endpoint upper<=1.03; every after/Rust endpoint upper<=1.10. Additional single26 after/before upper<0.95 required. Preserve all failures; all46 and old20/main17 cannot waive any single-column endpoint.',
        scheduling='Five loading epochs rotate all five roles through the same five fixed bases. Every actual base must equal the predetermined slot; occupied slots cause load failure. Fixed PE variants retain section layouts and differ only by declared DIR64 pointers and fixed-loading headers. Per sample24 canonical permutation/reverse pairs indexed by(sample*24+pair+case+process)%60. Each epoch5 samples covers all120 permutations twice, each role position/directed neighbor48 times. Five buffers rotate by(side+sample+case+process)%5; each role visits every buffer once per epoch. Validate/RLE after240 chunks.',
        scope='All46 original242 tasks and answers, Calls rounded up to48 before observation. Current is exact247 full-gate aa804f, historical reference f21980, duplicate exact current, candidate after, Rust O2. Complete C ABI task including allocation/free/output stores. Loading/unloading/warmup excluded from role service; phase accounting includes these and serialization. No RSS/GC/deployment/build-time/full-language claim.')

def timing_cases(prepared):return NATIVE.cases()
def encode(cases):return NATIVE.encode(cases)
def export_summary(data):
    with tempfile.TemporaryDirectory(prefix='sharpest-pe-') as name:
        path=Path(name)/'module.dll';path.write_bytes(data);_,exports=REFERENCE.image(path)
    require(set(exports)=={'distance'},'Actual static distance export set');return dict(RVA=exports['distance'])

def load_order(index,epoch):
    shift=(index+epoch)%5
    return list(range(5))[shift:]+list(range(5))[:shift]

def groups(index,samples=25):
    state=(0x5EED7811+index)&0xffffffff;result=[]
    for sample in range(samples):
        values=list(range(46))
        for i in range(45,0,-1):state=(1664525*state+1013904223)&0xffffffff;j=state%(i+1);values[i],values[j]=values[j],values[i]
        result.extend((case,sample) for case in values)
    return result
def chunks(index,case,sample,calls):
    size=calls//48;rotation=(sample+case+index)%5
    return [(side,(pair*2+turn)*size,size,(side+rotation)%5) for pair in range(24) for turn in range(2)
        for side in (PAIRS[(sample*24+pair+case+index)%60] if turn==0 else PAIRS[(sample*24+pair+case+index)%60][::-1])]

def process_log(times,case,a,b):
    return statistics.mean(statistics.median(math.log(times[case,e*5+s,a]/times[case,e*5+s,b]) for s in range(5)) for e in range(5))

def layout_failures(epochs,index):
    bases=[{e['Modules'][side]['Base'] for e in epochs} for side in range(5)]
    if len(epochs)!=5 or any(len(values)!=5 or values!=bases[0] for values in bases):
        return [dict(case='actual_load_balance',process=index,bases=[sorted(v) for v in bases])]
    return []
def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(x) for x in logs),'Seven finite process statistics')
    values=sorted((math.exp(sum(n*x for n,x in zip(parts,logs))/7),weight) for parts,weight in NATIVE.COST.weights())
    def quantile(rank):
        cumulative=0
        for value,weight in values:
            cumulative+=weight
            if cumulative>rank:return value
        raise ValueError('Invalid weighted rank')
    return dict(Ratio=math.exp(statistics.mean(logs)),Lower=quantile(math.floor(.05/50*7**7)),Upper=quantile(math.ceil((1-.05/50)*7**7)-1),process_logs=logs)
def analyze(times,minimum):
    families={};qualification=[];failures=[]
    for numerator,denominator in [('duplicate','before'),('after','before'),('after','reference'),('after','rust'),('before','rust'),('reference','rust')]:
        a,b=SIDES.index(numerator),SIDES.index(denominator);rows=[]
        for case in range(46):rows.append(dict(case=case,**bounds([process_log(t,case,a,b) for t in times])))
        aggregates={name:bounds([statistics.mean(rows[i]['process_logs'][p] for i in ids) for p in range(7)]) for name,ids in AGGREGATES}
        key=numerator+'/'+denominator;families[key]=dict(cases=rows,aggregates=aggregates)
        for row in rows+[dict(case=name,**value) for name,value in aggregates.items()]:
            if numerator=='duplicate' and (row['Lower']<1/1.03 or row['Upper']>1.03):qualification.append(dict(case=row['case'],lower=row['Lower'],upper=row['Upper']))
            if numerator=='after':
                limit=1.10 if denominator=='rust' else 1.03
                if row['Upper']>limit:failures.append(dict(comparison=key,case=row['case'],upper=row['Upper'],limit=limit))
    if minimum<5:qualification.append(dict(case='minimum_logical_service_ms',actual=minimum,limit=5))
    return dict(families=families,qualification_failures=qualification,protection_failures=failures,qualified=not qualification)
def freeze(folder):
    folder.mkdir(parents=True,exist_ok=False)
    for name in SOURCES:
        path=folder/'source'/name;path.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(ROOT/name,path)

def snapshot(value,meta,previous=None,restored=False,original=False):
    require(set(value)=={'qpc','pid','tid','processor','settings','thread_times','process_times','cycles'},'Complete execution snapshot')
    require(value['pid']==meta['PID'] and value['tid']==meta['TID'] and value['tid']>0,'Snapshot actual process/thread')
    require(len(value['qpc'])==2 and 0<value['qpc'][0]<=value['qpc'][1] and (previous is None or previous['qpc'][1]<=value['qpc'][0]),'Ordered snapshot QPC bracket')
    OBSERVE.settings(value['settings']);s=value['settings'];base=meta['Original']
    require(len(value['processor'])==2 and value['processor'][0]==0 and 0<=value['processor'][1]<64 and s['affinity']['mask']&(1<<value['processor'][1]),'Snapshot CPU belongs to actual affinity')
    require(all(s[k]==base['settings'][k] for k in ['process_mask','system_mask','groups']),'No process affinity change')
    if restored:require(s==base['settings'],'Actual complete execution settings restored')
    elif not original:
        require((s['class'],s['relative_priority'],s['boost_disabled'],s['affinity']['group'],s['affinity']['mask'])==(0x8000,2,1,0,4) and value['processor']==[0,2],'Actual guarded execution settings and CPU2')
    require(isinstance(value['cycles'],int) and 0<=value['cycles']<2**64,'Raw snapshot thread cycles')
    for field in ['thread_times','process_times']:
        values=value[field];initial=base[field]
        require(len(values)==4 and all(isinstance(n,int) and 0<=n<2**64 for n in values),'Raw FILETIME fields; live exit time uninterpreted')
        require(values[0]==initial[0] and (field!='process_times' or values[0]==meta['ProcessCreationFileTime']),'Stable actual creation times')
        if previous:require(all(values[k]>=previous[field][k] for k in [2,3]),'Monotone raw CPU counters')
    if previous:require(value['cycles']>=previous['cycles'],'Monotone raw cycle counter')
    return value

def accounting(start,end,frequency):
    wall=(end['qpc'][0]-start['qpc'][1])/frequency*1000
    cpu=lambda field:sum(end[field][k]-start[field][k] for k in [2,3])/10000
    return dict(wall_ms=wall,thread_ms=cpu('thread_times'),process_ms=cpu('process_times'),
        signed_wall_minus_thread_ms=wall-cpu('thread_times'),raw_cycle_delta=end['cycles']-start['cycles'])

def fixed_path(folder,slot,side):return folder/'fixed'/str(slot)/(side+'.dll')

# Immutable full-task fixed-image checks are shared; current CLI pinning is
# independently enforced by this version's NATIVE.prepare/verify.
prepare_fixed=FIXED.prepare_fixed
verify_fixed=FIXED.verify_fixed

def control_receipt(folder):
    result=OBSERVE.verify(folder,policy()['execution']['known_controls']['manifest_sha256'])
    require(result['controls_passed'] and result['valid_records']==42 and not result['eligible'] and not result['adopted'],'Exact passing known execution controls; never compiler qualification')
    return result

def prepare(before,reference,after,controls,folder):
    receipt=control_receipt(controls)
    freeze(folder);shutil.copytree(controls,folder/'execution-controls');start=sources();save(folder/'plan.json',dict(policy=policy(),sources=start,execution_controls=receipt))
    NATIVE.prepare(before,reference,after,folder/'probe')
    NATIVE.command(folder,['rustc',folder/'source/benchmarks/fastenshtein/nested-observed/host.rs','--edition=2024','--target','x86_64-pc-windows-msvc','-D','warnings','-C','opt-level=3','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-o',folder/'host.exe'],'host.log')
    NATIVE.command(folder,['rustc',ROOT/'benchmarks/fastenshtein/nested-fixed/layout.rs','--edition=2024','-C','opt-level=3','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-o',folder/'layout.exe'],'layout-host.log')
    prepare_fixed(folder)
    require(sources()==start,'Unchanged preparation sources');save(folder/'manifest.json',inventory(folder))

def verify_prepared(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact prepared inventory');plan=read(folder/'plan.json')
    require(plan==dict(policy=policy(),sources=sources(),execution_controls=control_receipt(folder/'execution-controls')) and all(sha(folder/'source'/n)==v for n,v in plan['sources'].items()),'Observed prepared policy, sources and original known controls')
    result=NATIVE.verify(folder/'probe');return dict(result,**verify_fixed(folder),prepared_manifest_sha256=sha(folder/'manifest.json'))

def measure(prepared,folder,smoke=False):
    receipt=verify_prepared(prepared);freeze(folder);shutil.copytree(prepared,folder/'prepared');inputs=folder/'inputs';inputs.mkdir()
    for side in SIDES:shutil.copy2(prepared/'probe/release'/('before.dll' if side=='duplicate' else side+'.dll'),inputs/(side+'.dll'))
    shutil.copytree(prepared/'fixed',inputs/'fixed')
    shutil.copy2(prepared/'host.exe',inputs/'host.exe');cases=timing_cases(prepared);(inputs/'inputs.bin').write_bytes(encode(cases))
    plan=dict(kind='smoke' if smoke else 'formal',policy=policy(),sources=sources(),cases=cases,prepared_receipt=receipt,recorded_directory=str(folder),input_sha256={p.relative_to(inputs).as_posix():sha(p) for p in inputs.rglob('*') if p.is_file()})
    require(plan['input_sha256']['before.dll']==plan['input_sha256']['duplicate.dll'],'Exact identical control');save(folder/'plan.json',plan);launches=[]
    for index in range(1 if smoke else 7):
        raw=folder/f'{index}.bin';args=[inputs/'host.exe',*[inputs/(s+'.dll') for s in SIDES],inputs/'inputs.bin',index,raw,'smoke' if smoke else 'formal'];started=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
        with (folder/f'{index}.log').open('xb') as log:process=subprocess.Popen(list(map(str,args)),cwd=ROOT,stdout=log,stderr=subprocess.STDOUT);code=process.wait()
        launches.append(dict(index=index,pid=process.pid,command=list(map(str,args)),exit_code=code,started_utc=started,completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick));save(folder/f'{index}.launch.json',launches[-1]);require(code==0,'Native process failed; preserve batch')
        with raw.open('rb') as source,gzip.open(raw.with_suffix('.bin.gz'),'wb') as target:shutil.copyfileobj(source,target)
        raw.unlink();print('Completed Fastenshtein impact process',index,process.pid,flush=True)
    require(sources()==plan['sources'] and all(sha(inputs/n)==v for n,v in plan['input_sha256'].items()),'Unchanged formal source and inputs');save(folder/'launches.json',dict(plan_sha256=sha(folder/'plan.json'),launches=launches));save(folder/'manifest.json',inventory(folder))
def exact(stream,count):
    raw=stream.read(count);require(len(raw)==count,'Complete binary field');return raw

def json_record(stream):
    size=struct.unpack('<I',exact(stream,4))[0];require(0<size<100000,'Bounded metadata');return json.loads(exact(stream,size))

def parse_process(stream,index,launch,cases,recorded,images,ranges,smoke=False):
    epoch_count,samples_per_epoch,warmups=(1,1,1) if smoke else (5,5,8);samples=epoch_count*samples_per_epoch
    start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
    command=[str(recorded/'inputs/host.exe')]
    timed=chunk_count=0;logical=[];chunk_ms=[];gap_ms=[];spans=[];group_accounts=[];phase_accounts=[]
    require(exact(stream,8)==b'FSCH248A','Observed native format');meta=json_record(stream)
    require((meta['Carrier'],meta['Mode'],meta['ProcessIndex'],meta['Warmups'],meta['Samples'],meta['Epochs'],meta['SamplesPerEpoch'],meta['ChunksPerSide'])==('Native','smoke' if smoke else 'formal',index,warmups,samples,epoch_count,samples_per_epoch,48),'Native process policy')
    created=meta['ProcessCreationFileTime']/10000000-11644473600;require(start.timestamp()-.2<=created<=end.timestamp() and meta['PID']==launch['pid'] and meta['TID']>0,'Actual independent process')
    require(meta['AffinityMask']==4 and meta['PreviousAffinityMask']&4==4 and meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'Native affinity and clocks')
    require(meta['Profile']=='guarded' and meta['PreviousAffinityMask']==meta['Original']['settings']['affinity']['mask'],'Original affinity captured before changes')
    previous=snapshot(meta['Original'],meta,original=True)
    for field in ['thread_times','process_times']:
        created=previous[field][0]/10000000-11644473600
        require(start.timestamp()-.2<=created<=end.timestamp(),'Snapshot creation belongs to launch')
    previous=snapshot(meta['Applied'],meta,previous)
    require(previous['qpc'][1]<=meta['StartQpc'],'Applied settings precede process marker')
    capacity=max(c['Calls'] for c in cases);buffers=meta['OutputBuffers'];require(meta['OutputCapacity']==capacity and len(buffers)==5 and all(0<a<a+capacity*4<2**64 and a%4==0 for a in buffers) and all(a+capacity*4<=b for a,b in zip(sorted(buffers),sorted(buffers)[1:])),'Five actual disjoint complete buffers')
    require(meta['Host']==command[0] and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in ranges),'Actual native loop address')
    last=meta['StartQpc'];t={};epochs=[];schedule=groups(index,samples)
    for epoch in range(epoch_count):
        em=json_record(stream);epochs.append(em)
        require(em['Epoch']==epoch and em['LoadOrder']==load_order(index,epoch) and em['StartQpc']>=last,'Actual loading epoch/order/clocks')
        require(em['BeforeLoad']['qpc'][0]>=last,'Load snapshot after preceding phase')
        previous=snapshot(em['BeforeLoad'],meta,previous)
        previous=snapshot(em['AfterWarmup'],meta,previous)
        require(previous['qpc'][1]<=em['StartQpc'],'Warmup snapshot precedes task marker')
        require(len(em['Modules'])==5 and len({m['Base'] for m in em['Modules']})==5,'Five actual loaded modules')
        for side,module in zip(SIDES,em['Modules']):
            slot=load_order(index,epoch).index(SIDES.index(side))
            require(module['Name']==side and module['Path']==str(fixed_path(recorded/'inputs',slot,side)) and module['Base']==PE.BASES[slot] and module['Export']-module['Base']==images[side]['RVA'],'Actual fixed timed export binding')
        last=em['StartQpc']
        for case,sample in schedule[epoch*samples_per_epoch*46:(epoch+1)*samples_per_epoch*46]:
            ci,si,begin,finish,tc,pc,first_cpu,last_cpu=GROUP.unpack(exact(stream,GROUP.size));require((ci,si)==(case,sample),'Exact case/sample sequence');require(last<=begin<finish and tc>=0 and pc>=0 and first_cpu==last_cpu==2,'Logical clocks and CPU');cursor=begin;totals=[0]*5;gaps=0
            for expected in chunks(index,case,sample,cases[case]['Calls']):
                side,offset,count,slot,gap,duration=CHUNK.unpack(exact(stream,CHUNK.size));require((side,offset,count,slot)==expected,'Exact mirrored chunk order/count/buffer');require(gap>=0 and duration>0,'Positive chunk and gap');cursor+=gap+duration;gaps+=gap;totals[side]+=duration;chunk_count+=1;chunk_ms.append(duration/meta['Frequency']*1000)
            require(cursor==finish,'Exact group span and gaps');spans.append((finish-begin)/meta['Frequency']*1000);gap_ms.append(gaps/meta['Frequency']*1000)
            for side in range(5):
                count=cases[case]['Calls'];runs=struct.unpack('<I',exact(stream,4))[0];require(0<runs<=count,'RLE run count');values=[struct.unpack('<iI',exact(stream,8)) for _ in range(runs)]
                require(sum(n for _,n in values)==count and all(n>0 and value==cases[case]['Expected'] for value,n in values) and all(a[0]!=b[0] for a,b in zip(values,values[1:])),'Every complete timed output');timed+=count;t[case,sample,side]=totals[side];logical.append(totals[side]/meta['Frequency']*1000)
            observed=json_record(stream)
            require(set(observed)=={'Case','Sample','Start','End'} and (observed['Case'],observed['Sample'])==(case,sample),'Actual group observation binding')
            before=snapshot(observed['Start'],meta,previous)
            after=snapshot(observed['End'],meta,before)
            require(last<=before['qpc'][0] and before['qpc'][1]<=begin<finish<=after['qpc'][0],'Snapshots outside complete timed window')
            require(tc<=sum(after['thread_times'][k]-before['thread_times'][k] for k in [2,3]) and pc<=sum(after['process_times'][k]-before['process_times'][k] for k in [2,3]),'Inner CPU counters fit outer snapshot interval')
            wall=(finish-begin)/meta['Frequency']*1000
            group_accounts.append(dict(process=index,epoch=epoch,case=case,sample=sample,wall_ms=wall,thread_ms=tc/10000,process_ms=pc/10000,signed_wall_minus_thread_ms=wall-tc/10000,observation=accounting(before,after,meta['Frequency'])))
            previous=after;last=after['qpc'][1]
        closed=json_record(stream);require(closed['Epoch']==epoch and closed['CompletedQpc']>=last and closed['UnloadedHandles']==[0]*5 and closed['ClrModuleHandles']==[0]*3,'Actual epoch unload and native-only state')
        require(last<=closed['AfterUnload']['qpc'][0],'Unload follows all group observations')
        previous=snapshot(closed['AfterUnload'],meta,previous)
        require(previous['qpc'][1]<=closed['CompletedQpc'],'Unload snapshot precedes closure marker')
        phase_accounts.append(dict(process=index,epoch=epoch,**accounting(em['BeforeLoad'],previous,meta['Frequency'])))
        last=closed['CompletedQpc'];em['closure']=closed
    restored=json_record(stream);require(set(restored)=={'Restored'},'Complete restoration record')
    previous=snapshot(restored['Restored'],meta,previous,restored=True)
    require(previous['qpc'][0]>=last,'Restoration follows final unload')
    require(exact(stream,8)==b'FSCHEND!','Native footer after actual restoration');n,c,finish=struct.unpack('<IIq',exact(stream,16));require((n,c)==(46*samples,46*samples*240) and finish>=previous['qpc'][1] and not stream.read(1),'Complete logical/chunk records and restored footer')
    return dict(metadata=meta,epochs=epochs,restored=restored['Restored'],times=t,outputs=timed,chunks=chunk_count,logical=logical,chunk_ms=chunk_ms,gap_ms=gap_ms,spans=spans,group_accounting=group_accounts,phase_accounting=phase_accounts)

def verify(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact timing inventory');plan=read(folder/'plan.json');launches=read(folder/'launches.json');recorded=Path(plan['recorded_directory']);smoke=plan['kind']=='smoke'
    require(plan['kind'] in ['smoke','formal'] and plan['policy']==policy() and plan['sources']==sources(),'Fixed timing policy and sources')
    require(all(sha(folder/'source'/n)==v for n,v in plan['sources'].items()),'Exact frozen timing sources')
    require(verify_prepared(folder/'prepared')==plan['prepared_receipt'],'Exact prepared native/resource evidence');cases=timing_cases(folder/'prepared');require(plan['cases']==cases,'All46 exact tasks and fixed calls')
    inputs=folder/'inputs';require(set(plan['input_sha256'])=={s+'.dll' for s in SIDES}|{'host.exe','inputs.bin'}|{f'fixed/{slot}/{s}.dll' for slot in range(5) for s in SIDES},'Exact timing input set')
    for name,digest in plan['input_sha256'].items():require(sha(inputs/name)==digest,'Actual timing input '+name)
    require((inputs/'inputs.bin').read_bytes()==encode(cases),'Exact independent input encoding')
    require(sha(inputs/'before.dll')==sha(inputs/'duplicate.dll'),'Exact embedded identical control')
    for side in SIDES:require(sha(inputs/(side+'.dll'))==sha(folder/'prepared/probe/release'/('before.dll' if side=='duplicate' else side+'.dll')),'Exact prepared timed library '+side)
    for slot in range(5):
        for side in SIDES:require(sha(fixed_path(inputs,slot,side))==sha(fixed_path(folder/'prepared',slot,side)),'Exact prepared fixed timed library')
    require(sha(inputs/'host.exe')==sha(folder/'prepared/host.exe'),'Exact prepared native host')
    processes=1 if smoke else 7
    require(launches['plan_sha256']==sha(folder/'plan.json') and len(launches['launches'])==processes,'Complete actual launches')
    images={s:export_summary((inputs/(s+'.dll')).read_bytes()) for s in SIDES};ranges=NATIVE.COST.executable_ranges((inputs/'host.exe').read_bytes());records=[];pids=set();prior=None;layouts=[]
    for index,launch in enumerate(launches['launches']):
        require(read(folder/f'{index}.launch.json')==launch,'Exact per-process launch preserved before exit check')
        command=[str(recorded/'inputs/host.exe'),*[str(recorded/'inputs'/(s+'.dll')) for s in SIDES],str(recorded/'inputs/inputs.bin'),str(index),str(recorded/f'{index}.bin'),'smoke' if smoke else 'formal']
        require((launch['index'],launch['command'],launch['exit_code'])==(index,command,0),'Actual native invocation')
        start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
        require(start<end and launch['elapsed_seconds']>0 and (prior is None or prior<=start) and launch['pid'] not in pids,'Sequential independent processes')
        prior=end;pids.add(launch['pid'])
        with gzip.open(folder/f'{index}.bin.gz','rb') as stream:record=parse_process(stream,index,launch,cases,recorded,images,ranges,smoke)
        records.append(record)
        if not smoke:layouts.extend(layout_failures(record['epochs'],index))
    timed=sum(r['outputs'] for r in records);chunk_count=sum(r['chunks'] for r in records)
    times=[r['times'] for r in records];metadata=[r['metadata'] for r in records];epoch_metadata=[r['epochs'] for r in records]
    def flatten(key):return [v for r in records for v in r[key]]
    logical=flatten('logical');chunk_ms=flatten('chunk_ms');gap_ms=flatten('gap_ms');spans=flatten('spans')
    def summary(v):return dict(min=min(v),median=statistics.median(v),max=max(v))
    stats=dict(families={},qualification_failures=[dict(case='smoke',reason='Never eligible')],protection_failures=[],qualified=False) if smoke else analyze(times,min(logical))
    stats['qualification_failures'].extend(layouts);stats['qualified']=stats['qualified'] and not layouts
    for family in stats['families'].values():
        for row,c in zip(family['cases'],cases):row['name']=c['Name']
    return dict(kind=plan['kind'],policy=policy(),native=plan['prepared_receipt'],timed_outputs=timed,chunks=chunk_count,process_ids=sorted(pids),logical_service_ms=summary(logical),chunk_ms=summary(chunk_ms),gap_ms=summary(gap_ms),span_ms=summary(spans),process_metadata=metadata,epoch_metadata=epoch_metadata,restoration=[r['restored'] for r in records],group_accounting=flatten('group_accounting'),phase_accounting=flatten('phase_accounting'),load_balance_failures=layouts,**stats)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','verify-prepared','smoke','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==5,'prepare <before-cli> <reference-cli> <after-cli> <known-controls> <new-directory>');prepare(*paths)
    elif args.action in ['smoke','run']:require(len(paths)==2,'smoke/run <prepared-directory> <new-directory>');measure(*paths,smoke=args.action=='smoke')
    else:require(len(paths)==1,'verify/verify-prepared <directory>');print(json.dumps((verify if args.action=='verify' else verify_prepared)(paths[0]),ensure_ascii=False,indent=2))
