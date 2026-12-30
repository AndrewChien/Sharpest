"""Prospective parent/index-candidate/Rust CSV timing; historical replay needs its archive."""
import argparse,datetime,importlib.util,json,math,os,shutil,statistics,struct,subprocess,sys,time
from pathlib import Path
sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
spec=importlib.util.spec_from_file_location('csv_guarded_dependencies',HERE.parent/'sequence-batches/guarded.py')
G=importlib.util.module_from_spec(spec);spec.loader.exec_module(G)
S,O,T=G.S,G.O,G.T.T
require,sha,read,save=S.require,S.sha,S.read,S.save
C=S.load('csv_index_corpus',HERE.parents[1]/'eng/csv-scan-corpus.py')
PE=S.load('csv_index_pe',HERE.parent/'writable-exports/hot_timing.py')
PREFIX='benchmarks/csv-row-scan/'
SOURCES=[PREFIX+n for n in ['index-timing.py','index-host.rs','test_index_timing.py']]
SOURCES+=['benchmarks/sequence-batches/'+n for n in ['guarded.py','candidate-timing.py','timing.py','study.py']]
SOURCES+=['benchmarks/fastenshtein/execution-observer/'+n for n in O.SOURCES]
SOURCES+=['eng/csv-scan-corpus.py','benchmarks/writable-exports/hot_timing.py']
MODULES=['parent','candidate','rust']
SIDES=[n+'-'+role for n in MODULES for role in ['a','b']]
ROLE_FILES=[n+'.dll' for n in MODULES for _ in range(2)]
LOADS=[[(i+j)%6 for j in range(6)] for i in range(6)]+[[5,4,3,2,1,0]]
SEED=0x2900AA10
ROW=struct.Struct('<4i4q2I')
COMPARISONS={'parent-aa':(1,0),'candidate-aa':(3,2),'rust-aa':(5,4),
             'candidate/parent':(2,0),'candidate/rust':(2,4),'parent/rust':(0,4)}


def policy():
    return dict(revision=1,format='CSVID290',footer='ENDID290',primary='Rust',processes=7,cases=32,samples=12,warmups=2,
        endpoints_per_family=33,comparison_families=6,seed=SEED,load_orders=LOADS,minimum_window_ms=1,aa_factor=1.03,
        calls='Empty:1048576; otherwise max(64,min(65536,4194304//UTF16Length)). Fixed before timing; no adaptive budgets or retries.',
        schedule='Six relabeled/reordered/reversed rotations of [0,1,5,2,4,3], each mirrored. Every role/position and directed adjacency twice. Multiply-high LCG permutations. Seventh process loading is reverse, so all seven loads are not fully balanced.',
        roles='Three actual modules, each loaded twice from one identical absolute path; each A/A pair shares HMODULE and csv_scan address. One common indirect call loop, full borrowed/owned tasks selected by input mode.',
        checks='42 unchanged busy/sleep/competition companions,14 full checks across normal/guarded,2 wrong expected,1 invalid profile. Then7 fresh guarded checks and1 wrong expected before one formal7process batch. Checks use128calls,2samples,0warmups.',
        statistic='Per process/case median of six mirrored paired log ratios; geometric mean across seven processes. Aggregate equally weights all32cases. Cases and samples are not independent processes.',
        uncertainty='1716 exact multinomial compositions, total weight7^7. Each tail .05/(2*33*6); nominal bootstrap Bonferroni allocation, not guaranteed exact coverage.',
        qualification='Every timed window>=1ms; every case and aggregate interval of all three A/A families inside[1/1.03,1.03]. Any failure makes all speed comparisons diagnostic only.',
        candidate_gate='Qualified, candidate/Rust aggregate upper<=1.10, candidate/parent aggregate upper<=1 and each candidate/parent case upper<=1.05. Disclose every case upper>1.25 vs Rust. No automatic adoption.',
        storage='One preallocated result buffer<=64MiB with eight guards. Every actual result checked and losslessly RLE serialized outside each QPC window; input reread/compared after work.',
        execution='Unchanged execution.rs,CPU2; own process/thread only. Settings and raw counters observed before/after each window; actual restoration before success footer. Retain signed wall-minus-thread and cycles without correction.',
        scope='Complete csv_scan calls include allocation,parsing,borrowed consumption or owned retention,fold,free,and output writes. Initialization,warmup,validation,snapshots,RLE,I/O excluded. No new GC,process-memory,compile-speed or whole-language acceptance.')


def datasets():
    rows=C.datasets()
    for count in [8,512]:
        lines=[]
        for i in range(count):
            lines+=['# ignored;"unclosed', '\t\u3000# more comments', ' \t ',
                    f'{i};"a""b{i}";"line1\r\nline2";尾部', f'  {i};alpha;{i*17};omega']
        rows.append(dict(Name=f'comment-mixed-{count}',Input=C.units('\r\n'.join(lines)+'\r\n'),
                         Delimiter=59,Quote=34,Escape=34,Skip=False,Comment=35,Capacity=4,Group='comment'))
    return rows


def budget(length):
    require(isinstance(length,int) and length>=0,'Nonnegative UTF16 length')
    return 1048576 if length==0 else max(64,min(65536,4194304//length))


def cases(original):
    source=datasets();require(original[:len(source)] and len(original)==175,'All sixteen datasets and159 upstream cases')
    for expected,actual in zip(source,original):
        require(all(actual[k]==v for k,v in expected.items()),'Oracle inputs match prospective datasets')
    require(len({c['Name'] for c in original})==len(original),'Unique original cases')
    for c in original:
        require(C.expected(c['Rows'])==c['Expected'],'Independent full-task digest from original fields')
        args=C.configured(c,0)
        require(args[-2:]==[c['ScratchCapacity'],c['SavedCapacity']],'Exact output capacity hints')
    return [dict(name=c['Name']+'/'+['borrowed','owned'][mode],units=c['Input'],args=C.configured(c,mode),
                 calls=budget(len(c['Input'])),expected=c['Expected'],group=c['Group']) for c in original[:16] for mode in [0,1]]


def bundle(rows):
    return struct.pack('<i',32)+b''.join(struct.pack('<i',len(c['units']))+struct.pack('<'+'H'*len(c['units']),*c['units'])+
        struct.pack('<11i',*c['args'],c['calls'],c['expected']) for c in rows)


def wrong_bundle(rows):
    data=bytearray(bundle(rows));offset=4+4+2*len(rows[0]['units'])+40
    struct.pack_into('<i',data,offset,rows[0]['expected']^1);return bytes(data)


def orders(index,case):
    basis=[tuple((v+r)%6 for v in [0,1,5,2,4,3]) for r in range(6)]
    labels,state=T.shuffled(6,(SEED+index*32+case)^0x9E3779B9);pairs,state=T.shuffled(6,state);rows=[]
    for pair in pairs:
        state=(1664525*state+1013904223)&0xffffffff;v=tuple(labels[r] for r in basis[pair]);rows.append(v[::-1] if state>>31 else v)
    return rows


def sequence(index,checking=False):
    require(index in range(7),'Seven independent process indices');state=SEED+index
    for pair in range(1 if checking else 6):
        rows,state=T.shuffled(32,state)
        for case in rows:
            sides=orders(index,case)[pair]
            for mirror in range(2):
                for side in sides if mirror==0 else sides[::-1]:yield case,2*pair+mirror,side


def schedule_check(index):
    rows=list(sequence(index));require(len(rows)==len(set(rows))==2304,'Complete32x12x6 inventory')
    for case in range(32):
        positions=[[0]*6 for _ in range(6)];adjacency=[[0]*6 for _ in range(6)]
        sets=[tuple(r for c,s,r in rows if (c,s)==(case,sample)) for sample in range(12)]
        require(len(set(sets))==6 and all(sets.count(v)==2 for v in set(sets)) and
                all(sets[s]==sets[s+1][::-1] for s in range(0,12,2)),'Six orders twice with exact mirrors')
        for roles in sets:
            for pos,r in enumerate(roles):positions[r][pos]+=1
            for a,b in zip(roles,roles[1:]):adjacency[a][b]+=1
        require(all(v==2 for row in positions for v in row) and
                all(v==(0 if a==b else 2) for a,row in enumerate(adjacency) for b,v in enumerate(row)),'Balanced role positions and directed adjacency')
    return dict(windows=len(rows),role_position_count=2,directed_adjacency_count=2)


def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(v) for v in logs),'Seven finite process log ratios')
    values=sorted((math.exp(sum(n*v for n,v in zip(p,logs))/7),w) for p,w in T.weights())
    def quantile(rank):
        total=0
        for value,w in values:
            total+=w
            if total>rank:return value
        raise ValueError('Bootstrap rank')
    tail=.05/(2*33*6)
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(tail*7**7)),
                upper=quantile(math.ceil((1-tail)*7**7)-1),process_logs=logs)


def summarize(processes,rows):
    families={}
    for name,(n,d) in COMPARISONS.items():
        logs=[[statistics.median([(math.log(p[c,2*j,n])-math.log(p[c,2*j,d])+
                 math.log(p[c,2*j+1,n])-math.log(p[c,2*j+1,d]))/2 for j in range(6)]) for c in range(32)] for p in processes]
        families[name]=dict(cases=[dict(name=c['name'],**bounds([p[i] for p in logs])) for i,c in enumerate(rows)],
                            all=bounds([statistics.mean(p) for p in logs]))
    return families


def verdict(families,short):
    aa=[dict(comparison=k,**row) for k,f in families.items() if k.endswith('-aa')
        for row in f['cases']+[dict(name='all',**f['all'])] if row['lower']<1/1.03 or row['upper']>1.03]
    regression=[row for row in families['candidate/parent']['cases'] if row['upper']>1.05]
    qualified=not aa and not short
    runtime=families['candidate/rust']['all']['upper']<=1.10
    parent=families['candidate/parent']['all']['upper']<=1 and not regression
    return dict(qualified=qualified,aa_failed=aa,short_windows=short,parent_regressions=regression,
                rust_case_exceedances={k:[r for r in families[k]['cases'] if r['upper']>1.25] for k in ['candidate/rust','parent/rust']},
                diagnostic_rust_gate=runtime,diagnostic_parent_gate=parent,candidate_gate=qualified and runtime and parent,
                adopted=False,production_change=False,whole_language_acceptance=False)


def arguments(inputs,index,mode,output,profile,negative=False):
    return list(map(str,[inputs/'host.exe',*[inputs/n for n in ROLE_FILES],inputs/('wrong.bin' if negative else 'inputs.bin'),index,mode,output,profile]))


def results(stream,c,calls):
    require(struct.unpack('<I',G.exact(stream,4))[0]==1 and struct.unpack('<iI',G.exact(stream,8))==(c['expected'],calls),
            'Every actual result in canonical lossless RLE')
    require(struct.unpack('<8i',G.exact(stream,32))==(0x5A5A5A5A,)*8,'All eight guards')


def parse(path,launch,recorded,rows,index,profile,checking):
    inputs=path.parent/'prepared/inputs';args=arguments(recorded/'prepared/inputs',index,'check' if checking else 'time',recorded/path.name,profile)
    require([launch[k] for k in ['index','profile','command','exit_code']]==[index,profile,args,0],'Actual native invocation')
    begin,end=[datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']]
    require(begin<end and launch['elapsed_seconds']>0 and 0<launch['qpc_before']<launch['qpc_after'] and launch['frequency']>0,'Actual launch clocks')
    images={n:PE.image(inputs/(n+'.dll')) for n in MODULES};host=PE.image(inputs/'host.exe')[0]
    records=[];times={};short=[];total=0
    with path.open('rb') as f:
        require(G.exact(f,8)==b'CSVID290','CSV index binary magic');meta=G.object_record(f)
        require([meta[k] for k in ['Carrier','Index','Testing','Warmups','Samples','LoadOrder']]==
                ['Native',index,checking,0 if checking else 2,2 if checking else 12,LOADS[index]],'Exact native CSV protocol')
        require(meta['PID']==launch['pid']>0 and meta['TID']>0 and meta['Frequency']==launch['frequency'] and meta['Affinity']==4 and meta['Clr']==[0,0,0],'Actual native identity/frequency/affinity')
        e=meta['Execution'];require(set(e)=={'Profile','Original','Applied'} and e['Profile']==profile,'Exact execution metadata')
        original,applied=e['Original'],e['Applied'];G.snapshot(original,original,None,launch);G.snapshot(applied,original,original,launch,profile,applied)
        require(meta['Creation']==original['process_times'][0] and meta['TID']==original['tid'] and
                meta['PreviousAffinity']==original['settings']['affinity']['mask'] and applied['qpc'][1]<=meta['Start']<=launch['qpc_after'],'Original identity and applied-before-start')
        require(meta['Host']==args[0] and meta['HostBase']>0 and any(a<=meta['Loop']-meta['HostBase']<b for a,b in host),'Actual common host loop')
        require(len(meta['Modules'])==6 and len({m['Base'] for m in meta['Modules']})==3 and meta['Output']>0 and meta['Output']%4==0,'Six roles,three modules,aligned output')
        require(all(meta['Modules'][i]==meta['Modules'][i+1] for i in [0,2,4]),'Each A/A shares actual path,HMODULE,export')
        for side,m in enumerate(meta['Modules']):
            image=images[MODULES[side//2]];rva=m['Export']-m['Base']
            require(m['Base']>0 and m['Path']==str(recorded/'prepared/inputs'/ROLE_FILES[side]) and rva==image[1]['csv_scan'] and
                    any(a<=rva<b for a,b in image[0]),'Actual exported address and DLL path')
        previous=applied;last=meta['Start']
        for ci,si,ki in sequence(index,checking):
            case,sample,side,calls,start,finish,tc,pc,first,last_cpu=ROW.unpack(G.exact(f,ROW.size));c=rows[ci]
            require((case,sample,side,calls)==(ci,si,ki,128 if checking else c['calls']),'Exact inventory/order/budget')
            require(last<=start<=finish<=launch['qpc_after'] and (checking or start<finish) and min(tc,pc)>=0 and first==last_cpu==2,'Pinned monotonic complete window')
            results(f,c,calls);before,after=G.object_record(f),G.object_record(f)
            G.snapshot(before,original,previous,launch,profile,applied);G.snapshot(after,original,before,launch,profile,applied)
            require(last<=before['qpc'][0]<=before['qpc'][1]<=start<=finish<=after['qpc'][0],'Observations outside window')
            row=G.accounting(start,finish,before,after,meta['Frequency'])
            require((tc,pc)==(row['thread_ticks'],row['process_ticks']) and max(tc,pc)/1e7<=launch['elapsed_seconds']+.1,'Raw CPU counters match wider snapshot bracket')
            records.append(dict(case=case,sample=sample,side=side,calls=calls,**row));times[case,sample,side]=(finish-start)/meta['Frequency'];total+=calls
            if not checking and row['wall_ms']<1:short.append(dict(process=index,name=c['name'],sample=sample,side=SIDES[side],ms=row['wall_ms']))
            previous=after;last=finish
        require(G.exact(f,8)==b'ENDID290','Completed footer');count,finish,mask=struct.unpack('<IqQ',G.exact(f,20));restored=G.object_record(f)
        G.snapshot(restored,original,previous,launch)
        require(count==len(records) and last<=restored['qpc'][0]<=restored['qpc'][1]<=finish<=launch['qpc_after'] and
                mask==meta['PreviousAffinity'] and restored['settings']==original['settings'] and not f.read(1),'Complete inventory,actual restoration,EOF')
    return dict(index=index,profile=profile,identity=[meta['PID'],meta['Creation']],windows=len(records),results=total,
                snapshots=2*len(records)+3,rows=records,times=times,short=short)


def build_args(compiler,folder):
    return list(map(str,[compiler,folder/'source'/PREFIX/'index-host.rs','--edition=2024','--target','x86_64-pc-windows-msvc','-D','warnings',
        '-C','opt-level=2','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','--emit=link,asm','--crate-name','csv_index_host','-o',folder/'inputs/host.exe']))


def source_map(folder):return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file()}


def prepare(origin,folder,digest):
    require(os.name=='nt','Windows native protocol');O.pinned(origin,digest)
    scope=read(origin/'scope.json')
    require(scope['runtime']=='10.0.10' and all(sha(S.ROOT/n)==h for n,h in scope['snapshots'].items()),'Current source matches validated candidate workload')
    folder.mkdir(parents=True,exist_ok=False);(folder/'inputs').mkdir();source=folder/'source'
    for name in SOURCES:
        target=source/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(S.ROOT/name,target)
    evidence=folder/'origin';evidence.mkdir();manifest=read(origin/'manifest.json')
    names=['scope.json','manifest.json','report.json','rust-version.log']
    names+=['source/'+p.relative_to(origin/'source').as_posix() for p in sorted((origin/'source').rglob('*')) if p.is_file()]
    names+=[n+ext for n in ['parent-o2','index-o2','rust-o2'] for ext in ['-build.log.command.json','.ll']]
    for name in names:
        target=evidence/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(origin/name,target)
    for name,old in zip(MODULES,['parent-o2','index-o2','rust-o2']):shutil.copy2(origin/(old+'.dll'),folder/'inputs'/(name+'.dll'))
    shutil.copytree(origin/'oracle-host',folder/'oracle-host');save(folder/'datasets.json',datasets())
    S.command(folder,['dotnet',folder/'oracle-host/OracleHost.dll',folder/'datasets.json',folder/'original.json'],'oracle.log')
    rows=cases(read(folder/'original.json'));save(folder/'cases.json',rows)
    (folder/'inputs/inputs.bin').write_bytes(bundle(rows));(folder/'inputs/wrong.bin').write_bytes(wrong_bundle(rows))
    compiler=Path(subprocess.check_output(['rustup','which','rustc'],text=True).strip());version=subprocess.check_output([compiler,'-vV'],text=True)
    require('host: x86_64-pc-windows-msvc' in version,'Explicit Win64 Rust compiler')
    O.prepare(folder/'controls-prepared')
    save(folder/'plan.json',dict(policy=policy(),recorded_directory=str(folder),sources=source_map(source),origin=str(origin),origin_sha256=digest,
        origin_selection=names,compiler=str(compiler),compiler_sha256=sha(compiler),rustc_version=version,
        controls_sha256=sha(folder/'controls-prepared/manifest.json'),schedules=[schedule_check(i) for i in range(7)]))
    S.command(folder,build_args(compiler,folder),'host-build.log');require(sha(compiler)==read(folder/'plan.json')['compiler_sha256'],'Stable host compiler')
    O.pinned(origin,digest);save(folder/'manifest.json',S.inventory(folder));prepared(folder,sha(folder/'manifest.json'))
    print('prepared_manifest_sha256',sha(folder/'manifest.json'),flush=True)


def prepared(folder,digest,current=True):
    O.pinned(folder,digest);plan=read(folder/'plan.json');rows=cases(read(folder/'original.json'));recorded=Path(plan['recorded_directory'])
    require(plan['policy']==policy() and plan['sources']==source_map(folder/'source') and set(plan['sources'])==set(SOURCES),'Full frozen prospective protocol and dependencies')
    if current:require(all(sha(S.ROOT/n)==h for n,h in plan['sources'].items()),'Current sources match frozen protocol')
    require(plan['schedules']==[schedule_check(i) for i in range(7)] and read(folder/'datasets.json')==datasets() and rows==read(folder/'cases.json'),'Frozen schedules,corpus,oracle-derived cases')
    require((folder/'inputs/inputs.bin').read_bytes()==bundle(rows) and (folder/'inputs/wrong.bin').read_bytes()==wrong_bundle(rows),'Exact valid and negative binary inputs')
    require(sha(folder/'origin/manifest.json')==plan['origin_sha256'],'Pinned original evidence manifest')
    manifest=read(folder/'origin/manifest.json');selected=plan['origin_selection']
    require(set(source_map(folder/'origin'))==set(selected) and all(sha(folder/'origin'/n)==manifest[n] for n in selected if n!='manifest.json'),'Exact selected original source and build evidence')
    require(all(sha(folder/'inputs'/(n+'.dll'))==manifest[old+'.dll'] for n,old in zip(MODULES,['parent-o2','index-o2','rust-o2'])),'Actual validated parent,candidate,Rust binary identities')
    scope=read(folder/'origin/scope.json');require(scope['runtime']=='10.0.10','Pinned managed oracle version')
    runtime=read(folder/'oracle-host/OracleHost.runtimeconfig.json')['runtimeOptions']
    require(runtime['framework']['version']=='10.0.10' and runtime['rollForward']=='Disable','Exact oracle host runtime')
    require(all(sha(p)==manifest['oracle-host/'+p.relative_to(folder/'oracle-host').as_posix()] for p in (folder/'oracle-host').rglob('*') if p.is_file()),'Original oracle products')
    build=read(folder/'host-build.log.command.json');require(build['command']==build_args(plan['compiler'],recorded) and build['exit_code']==0 and build['pid']>0,'Actual native host build')
    oracle=read(folder/'oracle.log.command.json');require(oracle['command']==list(map(str,['dotnet',recorded/'oracle-host/OracleHost.dll',recorded/'datasets.json',recorded/'original.json'])) and oracle['exit_code']==0,'Actual full upstream/C# oracle invocation')
    O.prepared(folder/'controls-prepared',plan['controls_sha256'],current)
    require(all(sha(folder/'source/benchmarks/fastenshtein/execution-observer'/n)==sha(folder/'controls-prepared/source'/n) for n in O.SOURCES),'Byte-identical observer and guard dependencies')
    return plan,rows


def invoke(inputs,index,profile,path,negative=False,mode='check'):
    args=arguments(inputs,index,mode,path,profile,negative);before=T.input_inventory(inputs)
    started=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter();qpc=T.qpc()
    with path.with_suffix('.log').open('xb') as log:
        process=subprocess.Popen(args,stdout=log,stderr=subprocess.STDOUT,cwd=S.ROOT);code=process.wait()
    record=dict(index=index,profile=profile,command=args,pid=process.pid,exit_code=code,started_utc=started,
        completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick,
        qpc_before=qpc,qpc_after=T.qpc(),frequency=T.frequency(),inputs_before=before,inputs_after=T.input_inventory(inputs))
    save(path.with_suffix('.launch.json'),record);require(before==record['inputs_after'],'Stable actual input inventory')
    require(code!=0 if negative or profile not in O.PROFILES else code==0,'Native failure; preserve batch without retry');return record


def negative_check(folder,recorded,index,profile,name,wrong=True):
    path=folder/name;launch=read(path.with_suffix('.launch.json'));inputs=folder/'prepared/inputs';inventory=T.input_inventory(inputs)
    require(launch['command']==arguments(recorded/'prepared/inputs',index,'check',recorded/name,profile,wrong) and launch['index']==index and
            launch['profile']==profile and launch['pid']>0 and launch['exit_code']!=0 and launch['inputs_before']==launch['inputs_after']==inventory,'Actual negative invocation')
    message='Every logical result must match' if wrong else 'Expected normal or guarded profile'
    require(message in path.with_suffix('.log').read_text(encoding='utf-8',errors='replace'),'Actual refusal reason')
    if wrong:require(path.exists() and b'ENDID290' not in path.read_bytes(),'Wrong result refused before success footer')
    else:require(not path.exists(),'Invalid profile refused before output creation')


def analyze(folder):
    plan=read(folder/'plan.json');recorded=Path(plan['recorded_directory']);phase=plan['phase']
    prep,rows=prepared(folder/'prepared',plan['prepared_sha256'],False)
    require(plan['policy']==policy() and phase in ['preflight','time'],'Exact prospective run policy')
    if phase=='preflight':
        control_digest=read(folder/'controls-link.json')['manifest_sha256'];controls=O.verify(folder/'controls',control_digest)
        require(read(folder/'controls/plan.json')['prepared_sha256']==prep['controls_sha256'] and controls['controls_passed'],'Complete unchanged companion controls')
        schedule=[(i,p) for i in range(7) for p in (list(O.PROFILES) if i%2==0 else list(reversed(O.PROFILES)))]
    else:
        preflight=verify(folder/'preflight',plan['preflight_sha256'])
        require(preflight['controls_passed'] and read(folder/'preflight/plan.json')['prepared_sha256']==plan['prepared_sha256'],'Same complete preflight prerequisite')
        schedule=[(i,'guarded') for i in range(7)]
    checks=[];timed=[];identities=set();last=None;inventory=T.input_inventory(folder/'prepared/inputs')
    def collect(index,profile,checking):
        nonlocal last
        path=folder/(f'check-{index}-{profile}.bin' if checking else f'time-{index}.bin');launch=read(path.with_suffix('.launch.json'))
        begin,end=[datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']]
        require((last is None or last<=begin) and launch['inputs_before']==launch['inputs_after']==inventory,'Sequential actual processes and immutable inputs');last=end
        parsed=parse(path,launch,recorded,rows,index,profile,checking);identity=tuple(parsed['identity'])
        require(identity not in identities,'Independent native process identity');identities.add(identity);return parsed
    for i,p in schedule:checks.append(collect(i,p,True))
    for p in (list(O.PROFILES) if phase=='preflight' else ['guarded']):negative_check(folder,recorded,0,p,'wrong-'+p+'.bin')
    if phase=='preflight':negative_check(folder,recorded,0,'realtime','invalid.bin',False)
    else:
        for i in range(7):timed.append(collect(i,'guarded',False))
    report=dict(phase=phase,controls_passed=True,companion_processes=42,check_processes=len(checks),negative_processes=3 if phase=='preflight' else 1,
                check_windows=sum(p['windows'] for p in checks),check_results=sum(p['results'] for p in checks),all_settings_restored=True,
                oracle_original_cases=175,oracle_managed_cases=350,adopted=False,production_change=False)
    report['checks']=[{k:v for k,v in p.items() if k not in ['times','short']} for p in checks]
    if timed:
        families=summarize([p['times'] for p in timed],rows);short=[r for p in timed for r in p['short']]
        report.update(timed_processes=7,windows=sum(p['windows'] for p in timed),results=sum(p['results'] for p in timed),
                      snapshots=sum(p['snapshots'] for p in timed),families=families,verdict=verdict(families,short),
                      processes=[{k:v for k,v in p.items() if k not in ['times','short']} for p in timed])
    return report


def verify(folder,digest):
    O.pinned(folder,digest);report=analyze(folder);require(report==read(folder/'report.json'),'Exact read-only replay report');O.pinned(folder,digest);return report


def run(preparation,folder,digest,timing=False):
    if timing:
        prior=verify(preparation,digest);require(prior['phase']=='preflight' and prior['controls_passed'],'Complete successful preflight before one formal batch')
        prepared_path=preparation/'prepared';prepared_digest=read(preparation/'plan.json')['prepared_sha256']
    else:prepared_path=preparation;prepared_digest=digest
    prep,rows=prepared(prepared_path,prepared_digest);folder.mkdir(parents=True,exist_ok=False)
    shutil.copytree(prepared_path,folder/'prepared')
    plan=dict(phase='time' if timing else 'preflight',policy=policy(),prepared_sha256=prepared_digest,recorded_directory=str(folder))
    if timing:shutil.copytree(preparation,folder/'preflight');plan['preflight_sha256']=digest
    save(folder/'plan.json',plan);T.snapshot(folder,'before.json')
    if not timing:
        O.run(folder/'prepared/controls-prepared',folder/'controls',prep['controls_sha256'])
        controls_digest=sha(folder/'controls/manifest.json');save(folder/'controls-link.json',dict(manifest_sha256=controls_digest))
        require(O.verify(folder/'controls',controls_digest)['controls_passed'],'Companion controls failed; preserve batch,no retry')
    schedule=[(i,'guarded') for i in range(7)] if timing else [(i,p) for i in range(7) for p in (list(O.PROFILES) if i%2==0 else list(reversed(O.PROFILES)))]
    inputs=folder/'prepared/inputs'
    for i,p in schedule:
        path=folder/f'check-{i}-{p}.bin';launch=invoke(inputs,i,p,path);parsed=parse(path,launch,folder,rows,i,p,True)
        print('Completed CSV check',i,p,parsed['windows'],flush=True)
    for p in (['guarded'] if timing else list(O.PROFILES)):invoke(inputs,0,p,folder/('wrong-'+p+'.bin'),True)
    if not timing:invoke(inputs,0,'realtime',folder/'invalid.bin')
    else:
        for i in range(7):
            path=folder/f'time-{i}.bin';launch=invoke(inputs,i,'guarded',path,mode='time');parsed=parse(path,launch,folder,rows,i,'guarded',False)
            print('Completed formal CSV process',i,parsed['windows'],'windows',flush=True)
    T.snapshot(folder,'after.json');prepared(prepared_path,prepared_digest)
    save(folder/'report.json',analyze(folder));save(folder/'manifest.json',S.inventory(folder));print('batch_manifest_sha256',sha(folder/'manifest.json'),flush=True)


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('action',choices=['prepare','preflight','time','verify']);p.add_argument('paths',nargs='+',type=Path)
    p.add_argument('--manifest-sha256',required=True);a=p.parse_args();paths=[v.resolve() for v in a.paths]
    require(len(paths)==(1 if a.action=='verify' else 2),'Expected source/new directory or one verify directory')
    if a.action=='prepare':prepare(*paths,a.manifest_sha256)
    elif a.action in ['preflight','time']:run(*paths,a.manifest_sha256,timing=a.action=='time')
    else:
        value=verify(paths[0],a.manifest_sha256);print(json.dumps({k:v for k,v in value.items() if k not in ['processes','checks','families']},ensure_ascii=False,indent=2))
