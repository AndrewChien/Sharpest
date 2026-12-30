"""One prospective five-module batch for the actual section/prefix store candidate."""
import argparse,datetime,importlib.util,json,math,os,shutil,statistics,struct,subprocess,sys,time
from pathlib import Path
sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
spec=importlib.util.spec_from_file_location('section_guarded',HERE/'guarded.py');G=importlib.util.module_from_spec(spec);spec.loader.exec_module(G)
T,S,O=G.T,G.S,G.O
require,sha,read,save=G.require,G.sha,G.read,G.save
MODULES=['parent','layout','candidate','rust','internal']
SIDES=[n+'-'+r for n in MODULES for r in ['a','b']]
ROLE_FILES=[n+'.dll' for n in MODULES for _ in range(2)]
LOADS=[[(i+j)%10 for j in range(10)] for i in range(7)]
SEED=T.SEED
ROW=T.ROW
COMPARISONS={path+'-'+name+'-aa':(mode,side+1,mode,side) for mode,path in enumerate(['scalar','batch']) for side,name in zip(range(0,10,2),MODULES)}
COMPARISONS.update({path+'-'+name+'/'+ref:(mode,side,mode,rs) for mode,path in enumerate(['scalar','batch']) for name,side in [('parent',0),('layout',2),('candidate',4)] for ref,rs in [('rust',6),('internal',8)]})
COMPARISONS.update({path+'-'+name:(mode,ns,mode,ds) for mode,path in enumerate(['scalar','batch']) for name,ns,ds in [('candidate/parent',4,0),('candidate/layout',4,2),('layout/parent',2,0),('internal/rust',8,6)]})
COMPARISONS.update({name+'-batch/scalar':(1,side,0,side) for name,side in zip(MODULES,range(0,10,2))})
SOURCES=list(dict.fromkeys(G.source_names('store')+[G.PREFIX+n for n in ['section-timing.py','section-host.rs','test_section_timing.py']]))


def source_names(kind='section'):
    require(kind in ['section','paired','prefix'],'Explicit known section candidate kind')
    return list(dict.fromkeys(SOURCES+G.source_names('guard-store'))) if kind=='prefix' else SOURCES


def verifier_name(kind):
    source_names(kind)
    return {'section':'function-sections.py','paired':'paired-layout.py','prefix':'prefix-padding.py'}[kind]


def candidate_policy(folder,kind):
    return S.load('frozen_section_candidate_policy',folder/verifier_name(kind)).policy()


def policy(kind='section'):
    source_names(kind)
    value=dict(revision=1,format='SCANB279',footer='ENDSB279',primary='Rust internal functions; Rust export reuse retained',
        modules=MODULES,processes=7,samples=20,warmups=2,cases=36,family=37,comparisons=35,profile='guarded',seed=SEED,load_orders=LOADS,
        minimum_window_ms=1,aa_factor=1.03,maximum_result_buffer_bytes=S.LIMIT,calls=T.policy()['calls'],
        schedule='Ten rotations of [0,1,9,2,8,3,7,4,6,5], relabeled/reordered/reversed per case/process, each mirrored. Every role/position and directed adjacency twice; mode order mirrored. Seven load orders do not fully balance ten role positions.',
        aa='Five actual modules, ten roles. Each A/B uses identical absolute DLL path, HMODULE and twelve export addresses; no cross-implementation address control claim.',
        statistic='Median of ten mirrored paired log ratios per process; geometric mean across seven processes; 36 cases equally weighted.',
        uncertainty='1716 multinomial compositions, weights 7^7. Each tail .05/(2*37*35); nominal bootstrap Bonferroni allocation, not exact coverage.',
        qualification='Ten A/A families, each 37 intervals within [1/1.03,1.03]; every timed window >=1ms. One formal batch; no filtering, correction, adaptive budgets or retry.',
        candidate_gate=T.policy()['candidate_gate'],
        layout_protection='Additionally candidate/layout aggregate uppers <=1 and all 72 case-path uppers <=1.05. layout/parent remains a disclosed attribution control, never substitutes for production parent protection.',
        checking='42 unchanged companion controls, fourteen complete normal/guarded scans, two wrong-expected and one invalid-profile controls before freezing timing. Then seven fresh guarded checks and one wrong-expected refusal before the sole seven-process formal batch.',
        execution=G.policy()['execution'],observation=G.policy()['observation'],storage=T.policy()['storage'],scope=T.policy()['scope'],
        acceptance='Runtime gate only. No automatic compiler adoption, whole-language, GC, whole-process memory or build-time acceptance. Old failed batches remain unchanged.')
    if kind=='paired':value.update(candidate_kind='paired',layout_control='layout and candidate are the actual grouped parent/store DLLs. Preparation re-links and verifies every common function RVA, complete linked bytes and relocation targets. Original production parent and both Rust DLLs retained; no cross-DLL absolute-address claim.')
    if kind=='prefix':value.update(candidate_kind='prefix',layout_control='layout is the actual production-parent compiler with the one-byte prefix option; candidate is the actual guard-store-composed compiler with the same option. Preparation rebuilds and verifies all four products, unchanged respective IR and code-section identities. Original production parent and both Rust DLLs retained; no function sections or cross-DLL absolute-address claim.')
    return value


def orders(index,case):
    basis=[tuple((v+r)%10 for v in [0,1,9,2,8,3,7,4,6,5]) for r in range(10)]
    labels,state=T.T.shuffled(10,(SEED+index*36+case)^0x9E3779B9);pairs,state=T.T.shuffled(10,state);rows=[]
    for pair in pairs:
        state=(1664525*state+1013904223)&0xffffffff;v=tuple(labels[r] for r in basis[pair]);rows.append(v[::-1] if state>>31 else v)
    return rows


def sequence(index,checking=False):
    require(0<=index<7,'Seven process indices');state=SEED+index
    for pair in range(1 if checking else 10):
        cases,state=T.T.shuffled(36,state)
        for case in cases:
            roles=orders(index,case)[pair]
            for mirror in range(2):
                modes=[0,1] if (case+pair+index+mirror)%2==0 else [1,0]
                for mode in modes:
                    for side in roles if mirror==0 else roles[::-1]:yield case,pair*2+mirror,mode,side


def schedule_check(rows):
    require(len(rows)==len(set(rows))==14400 and set(rows)=={(c,s,m,r) for c in range(36) for s in range(20) for m in range(2) for r in range(10)},'Complete ten-role schedule')
    groups={}
    for c,s,m,r in rows:groups.setdefault((c,m,s),[]).append(r)
    for case in range(36):
        for mode in range(2):
            sets=[tuple(groups[case,mode,s]) for s in range(20)];positions=[[0]*10 for _ in range(10)];adjacency=[[0]*10 for _ in range(10)]
            for roles in sets:
                for pos,r in enumerate(roles):positions[r][pos]+=1
                for a,b in zip(roles,roles[1:]):adjacency[a][b]+=1
            require(all(sets[s]==sets[s+1][::-1] for s in range(0,20,2)),'Exact mirrors')
            require(all(v==2 for row in positions for v in row) and all(v==(0 if a==b else 2) for a,row in enumerate(adjacency) for b,v in enumerate(row)),'Role positions and adjacency balance')
    for at in range(0,len(rows),40):
        require(rows[at][2]!=rows[at+20][2] and rows[at+10][2]!=rows[at+30][2],'Mode order mirrored')
    return dict(windows=len(rows),role_position_count=2,directed_adjacency_count=2)


def arguments(inputs,index,mode,output,profile,negative=False):
    return list(map(str,[inputs/'host.exe',*[inputs/n for n in ROLE_FILES],inputs/('wrong.bin' if negative else 'inputs.bin'),index,mode,output,profile]))


def completed_suffix(data):
    at=data.rfind(b'ENDSB279')
    if at<0 or len(data)<at+32:return False
    size=struct.unpack_from('<I',data,at+28)[0]
    return 0<size<100000 and at+32+size==len(data)


def parse(path,launch,recorded,index,profile,checking=True,pe=None):
    inputs=path.parent/'prepared/inputs';args=arguments(recorded/'prepared/inputs',index,'check' if checking else 'time',recorded/path.name,profile)
    require([launch[k] for k in ['index','profile','command','exit_code']]==[index,profile,args,0],'Actual section invocation')
    begin,end=[datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']]
    require(begin<end and launch['elapsed_seconds']>0 and 0<launch['qpc_before']<launch['qpc_after'] and launch['frequency']>0,'Actual launch clocks')
    pe=pe or S.load('section_observed_pe',path.parent/'prepared/source'/G.HELPER)
    images={name:pe.image(inputs/(name+'.dll')) for name in MODULES};host=pe.image(inputs/'host.exe')[0]
    rows=[];total=0
    with path.open('rb') as f:
        require(G.exact(f,8)==b'SCANB279','Section binary magic');meta=G.object_record(f)
        require([meta[k] for k in ['Carrier','Index','Testing','Warmups','Samples','LoadOrder']]==['Native',index,checking,0 if checking else 2,2 if checking else 20,LOADS[index]],'Native section protocol')
        require(meta['PID']==launch['pid']>0 and meta['TID']>0 and meta['Frequency']==launch['frequency'],'Actual identity/frequency')
        require(meta['Affinity']==4 and meta['Clr']==[0,0,0],'Native carrier and affinity')
        execution=meta['Execution'];require(set(execution)=={'Profile','Original','Applied'} and execution['Profile']==profile,'Exact execution metadata')
        original,applied=execution['Original'],execution['Applied']
        G.snapshot(original,original,None,launch);G.snapshot(applied,original,original,launch,profile,applied)
        require(meta['Creation']==original['process_times'][0] and meta['TID']==original['tid'] and meta['PreviousAffinity']==original['settings']['affinity']['mask'] and applied['qpc'][1]<=meta['Start']<=launch['qpc_after'],'Original identity and applied-before-start')
        require(meta['Host']==args[0] and meta['HostBase']>0 and len(meta['Loops'])==len(set(meta['Loops']))==2 and all(any(a<=p-meta['HostBase']<b for a,b in host) for p in meta['Loops']),'Actual host loop addresses')
        require(len(meta['Modules'])==10 and len({m['Base'] for m in meta['Modules']})==5 and meta['Output']>0 and meta['Output']%4==0,'Ten roles, five modules and aligned output')
        require(all(meta['Modules'][i]==meta['Modules'][i+1] for i in range(0,10,2)),'A/A identical module and export addresses')
        for side,module in enumerate(meta['Modules']):
            image=images[MODULES[side//2]]
            require(module['Base']>0 and module['Path']==str(recorded/'prepared/inputs'/ROLE_FILES[side]),'Actual DLL path/base')
            for key,names in [('Scalars',S.NAMES),('Batches',[n+'_batch' for n in S.NAMES])]:
                require([v-module['Base'] for v in module[key]]==[image[1][n] for n in names] and all(any(a<=v-module['Base']<b for a,b in image[0]) for v in module[key]),'Actual export addresses')
        previous=applied;last=meta['Start']
        for ci,si,mi,ki in sequence(index,checking):
            case,sample,mode,side,calls,start,finish,tc,pc,first,last_cpu=ROW.unpack(G.exact(f,ROW.size));c=S.cases()[ci]
            require((case,sample,mode,side,calls)==(ci,si,mi,ki,128 if checking else c['calls']),'Exact section inventory/order/budget')
            require(last<=start<=finish<=launch['qpc_after'] and (checking or start<finish) and min(tc,pc)>=0 and first==last_cpu==2,'Pinned monotonic window clocks')
            require(struct.unpack('<I',G.exact(f,4))[0]==1 and struct.unpack('<iI',G.exact(f,8))==(c['expected'],calls),'Every actual result in canonical RLE')
            require(struct.unpack('<8i',G.exact(f,32))==(0x5A5A5A5A,)*8,'Both complete guards')
            before,after=G.object_record(f),G.object_record(f)
            G.snapshot(before,original,previous,launch,profile,applied);G.snapshot(after,original,before,launch,profile,applied)
            require(last<=before['qpc'][0]<=before['qpc'][1]<=start<=finish<=after['qpc'][0],'Observations outside complete call window')
            row=G.accounting(start,finish,before,after,meta['Frequency'])
            if not checking:row['seconds']=(finish-start)/meta['Frequency']
            require((tc,pc)==(row['thread_ticks'],row['process_ticks']),'CPU fields match wider raw snapshots')
            rows.append(dict(case=case,sample=sample,mode=mode,side=side,calls=calls,**row));total+=calls;previous=after;last=finish
        require(G.exact(f,8)==b'ENDSB279','Completed section footer');count,finish,mask=struct.unpack('<IqQ',G.exact(f,20));restored=G.object_record(f)
        G.snapshot(restored,original,previous,launch)
        require(count==len(rows) and restored['qpc'][1]<=finish<=launch['qpc_after'] and mask==meta['PreviousAffinity'] and restored['settings']==original['settings'] and not f.read(1),'Complete inventory, restoration and EOF')
    return dict(index=index,profile=profile,identity=[meta['PID'],meta['Creation']],windows=len(rows),results=total,snapshots=2*len(rows)+3,settings_restored=True,rows=rows)


def libraries(parent,candidate):
    return [parent/'sharpest-o2.dll',candidate/'parent/sharpest-o2.dll',candidate/'store/sharpest-store-o2.dll',parent/'rust_o2.dll',parent/'rust_internal_o2.dll']


def build_args(compiler,folder):
    args=G.build_args(compiler,folder);args[1]=folder/'source'/G.PREFIX/'section-host.rs';args[-3]='scan_section_host';return args


def parent_contract(parent,candidate,parent_digest,kind='section'):
    source_names(kind);origin=read(candidate/'origin.json')
    if kind=='paired':
        require({'archive','archive_sha256'}<=origin.keys(),'Explicit paired-link input required')
        archive=Path(origin['archive']);O.pinned(archive,origin['archive_sha256']);origin=read(archive/'origin.json')
    require({'prepared','prepared_sha256'}<=origin.keys(),'Explicit section input required')
    require(Path(origin['prepared'])==parent and origin['prepared_sha256']==parent_digest,'Same actual production parent')


def prepare(parent,candidate,folder,parent_digest,candidate_digest,kind='section'):
    names=source_names(kind)
    require(os.name=='nt','Native Windows batch');O.pinned(parent,parent_digest);O.pinned(candidate,candidate_digest)
    parent_contract(parent,candidate,parent_digest,kind)
    verifier=S.load('section_candidate_check',HERE/verifier_name(kind))
    validation=verifier.verify(candidate,candidate_digest) if kind=='paired' else verifier.verify(candidate)
    folder.mkdir(parents=True,exist_ok=False);(folder/'inputs').mkdir()
    for name in names:
        dest=folder/'source'/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(parent/'source/image-helper.py' if name==G.HELPER else S.ROOT/name,dest)
    shutil.copytree(candidate/'source',folder/'candidate-verifier');save(folder/'candidate-validation.json',validation)
    for name,src in zip(MODULES,libraries(parent,candidate)):shutil.copy2(src,folder/'inputs'/(name+'.dll'))
    (folder/'inputs/inputs.bin').write_bytes(S.bundle());wrong=bytearray(S.bundle());struct.pack_into('<i',wrong,24,S.cases()[0]['expected']^1);(folder/'inputs/wrong.bin').write_bytes(wrong)
    compiler=Path(subprocess.check_output(['rustup','which','rustc'],text=True).strip());version=subprocess.check_output([compiler,'-vV'],text=True)
    require('host: x86_64-pc-windows-msvc' in version,'Explicit Win64 Rust compiler');O.prepare(folder/'controls-prepared')
    plan=dict(policy=policy(kind),cases=S.cases(),recorded_directory=str(folder),sources=G.source_map(folder/'source'),
        origins=dict(parent=str(parent),candidate=str(candidate),parent_sha256=parent_digest,candidate_sha256=candidate_digest),
        candidate_verifier=G.source_map(folder/'candidate-verifier'),compiler=str(compiler),compiler_sha256=sha(compiler),rustc_version=version,
        controls_sha256=sha(folder/'controls-prepared/manifest.json'),schedules=[schedule_check(list(sequence(i))) for i in range(7)])
    if kind!='section':plan['candidate_kind']=kind
    save(folder/'plan.json',plan)
    S.command(folder,build_args(compiler,folder),'host-build.log');require(sha(compiler)==read(folder/'plan.json')['compiler_sha256'],'Stable actual compiler')
    save(folder/'manifest.json',S.inventory(folder));prepared(folder,sha(folder/'manifest.json'));print('prepared_manifest_sha256',sha(folder/'manifest.json'),flush=True)


def prepared(folder,digest,match_current=True):
    O.pinned(folder,digest);plan=read(folder/'plan.json');source=folder/'source'
    kind=plan.get('candidate_kind','section');names=source_names(kind)
    require(plan['policy']==policy(kind) and plan['cases']==S.cases() and set(plan['sources'])==set(names) and G.source_map(source)==plan['sources'],'Complete frozen protocol')
    if match_current:require(all(sha(S.ROOT/n)==plan['sources'][n] for n in names if n!=G.HELPER),'Exact current prospective sources')
    require(plan['schedules']==[schedule_check(list(sequence(i))) for i in range(7)],'Balanced complete schedules')
    O.prepared(folder/'controls-prepared',plan['controls_sha256'],match_current)
    require(all(sha(source/'benchmarks/fastenshtein/execution-observer'/n)==sha(folder/'controls-prepared/source'/n) for n in O.SOURCES),'Unchanged execution guard and companion controls')
    origin=plan['origins'];parent,candidate=Path(origin['parent']),Path(origin['candidate'])
    O.pinned(parent,origin['parent_sha256']);O.pinned(candidate,origin['candidate_sha256'])
    parent_contract(parent,candidate,origin['parent_sha256'],kind)
    validation=read(folder/'candidate-validation.json')
    require(validation['manifest_sha256']==origin['candidate_sha256'] and validation['policy']==read(candidate/'origin.json')['policy'] and G.source_map(folder/'candidate-verifier')==plan['candidate_verifier']==G.source_map(candidate/'source'),'Actual compiler validation and all frozen verifier dependencies')
    require(validation['policy']==candidate_policy(folder/'candidate-verifier',kind),'Declared candidate kind matches frozen compiler policy')
    require(all(sha(folder/'inputs'/(n+'.dll'))==sha(p) for n,p in zip(MODULES,libraries(parent,candidate))),'Exact actual five DLLs')
    wrong=bytearray(S.bundle());struct.pack_into('<i',wrong,24,S.cases()[0]['expected']^1)
    require((folder/'inputs/inputs.bin').read_bytes()==S.bundle() and (folder/'inputs/wrong.bin').read_bytes()==wrong and set(T.T.input_inventory(folder/'inputs'))=={n+'.dll' for n in MODULES}|{'host.exe','host.s','host.pdb','inputs.bin','wrong.bin'},'Exact full input and build products')
    build=read(folder/'host-build.log.command.json');require(build['command']==list(map(str,build_args(plan['compiler'],Path(plan['recorded_directory'])))) and build['exit_code']==0 and build['pid']>0,'Actual new host build')
    return plan


def invoke(inputs,index,profile,path,negative=False,mode='check'):
    args=arguments(inputs,index,mode,path,profile,negative);before=T.T.input_inventory(inputs)
    start=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter();qpc=T.T.qpc()
    with path.with_suffix('.log').open('xb') as log:process=subprocess.Popen(args,stdout=log,stderr=subprocess.STDOUT,cwd=S.ROOT);code=process.wait()
    record=dict(index=index,profile=profile,command=args,pid=process.pid,exit_code=code,started_utc=start,completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick,
        qpc_before=qpc,qpc_after=T.T.qpc(),frequency=T.T.frequency(),inputs_before=before,inputs_after=T.T.input_inventory(inputs))
    save(path.with_suffix('.launch.json'),record);require(before==record['inputs_after'],'Stable actual inputs')
    require(code!=0 if negative or profile not in O.PROFILES else code==0,'Native batch failed; preserve without retry');return record


def negatives(folder,recorded,inventory,formal=False):
    names=[('wrong.bin','guarded',True)] if formal else [('wrong-'+p+'.bin',p,True) for p in O.PROFILES]+[('invalid.bin','realtime',False)]
    for name,profile,wrong in names:
        path=folder/name;launch=read(path.with_suffix('.launch.json'))
        require(launch['command']==arguments(recorded/'prepared/inputs',0,'check',recorded/name,profile,wrong) and launch['index']==0 and launch['profile']==profile and launch['pid']>0 and launch['exit_code']!=0 and launch['inputs_before']==launch['inputs_after']==inventory,'Actual negative invocation')
        message='Every logical result must match' if wrong else 'Expected normal or guarded profile'
        require(message in path.with_suffix('.log').read_text(encoding='utf-8',errors='replace'),'Actual native refusal reason')
        require(path.exists() and not completed_suffix(path.read_bytes()) if wrong else not path.exists(),'Native refusal without successful stream')


def preflight(preparation,folder,digest):
    plan=prepared(preparation,digest);folder.mkdir(parents=True,exist_ok=False);shutil.copytree(preparation,folder/'prepared')
    save(folder/'plan.json',dict(policy=plan['policy'],prepared_sha256=digest,recorded_directory=str(folder)));T.T.snapshot(folder,'before.json')
    O.run(folder/'prepared/controls-prepared',folder/'controls',plan['controls_sha256']);control_digest=sha(folder/'controls/manifest.json')
    save(folder/'controls-link.json',dict(manifest_sha256=control_digest));controls=O.verify(folder/'controls',control_digest);require(controls['controls_passed'],'Companion controls failed; preserve batch')
    inputs=folder/'prepared/inputs'
    for index,profile in G.schedule():
        path=folder/G.filename(index,profile);launch=invoke(inputs,index,profile,path);parse(path,launch,folder,index,profile);print('Completed section preflight',index,profile,flush=True)
    for profile in O.PROFILES:invoke(inputs,0,profile,folder/('wrong-'+profile+'.bin'),True)
    invoke(inputs,0,'realtime',folder/'invalid.bin');T.T.snapshot(folder,'after.json');prepared(preparation,digest)
    save(folder/'report.json',analyze_preflight(folder));save(folder/'manifest.json',S.inventory(folder));print('preflight_manifest_sha256',sha(folder/'manifest.json'),flush=True)


def scans(folder,recorded,formal=False):
    inventory=T.T.input_inventory(folder/'prepared/inputs');checks=[];processes=[];identities=set();last=None
    schedules=[(i,p,True) for i,p in G.schedule()] if not formal else [(i,'guarded',checking) for checking in [True,False] for i in range(7)]
    if formal:
        refused=read(folder/'wrong.launch.json');refused_begin,refused_end=[datetime.datetime.fromisoformat(refused[k]) for k in ['started_utc','completed_utc']]
    for index,profile,checking in schedules:
        name=G.filename(index,profile) if checking else f'{index}.bin';path=folder/name;launch=read(path.with_suffix('.launch.json'))
        require(launch['inputs_before']==launch['inputs_after']==inventory,'Immutable actual scan input identity')
        begin,end=[datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']]
        require(last is None or last<=begin,'Sequential actual scan processes')
        if formal and not checking and index==0:require(last<=refused_begin<refused_end<=begin,'Actual wrong-expected refusal before formal timing')
        last=end;row=parse(path,launch,recorded,index,profile,checking);identity=tuple(row['identity'])
        require(identity not in identities,'Independent actual native processes');identities.add(identity);(checks if checking else processes).append(row)
    negatives(folder,recorded,inventory,formal);return checks,processes


def analyze_preflight(folder):
    plan=read(folder/'plan.json');origin=prepared(folder/'prepared',plan['prepared_sha256'],False);require(plan['policy']==origin['policy'],'Frozen preflight policy')
    require(read(folder/'controls/plan.json')['prepared_sha256']==origin['controls_sha256'],'Same companion guard build')
    controls=O.verify(folder/'controls',read(folder/'controls-link.json')['manifest_sha256']);require(controls['controls_passed'],'All 42 companion controls passed')
    checks,_=scans(folder,Path(plan['recorded_directory']))
    return dict(timed=False,performance_acceptance=False,adopted=False,production_change=False,controls_passed=True,companion_processes=42,scan_processes=14,negative_processes=3,
        windows=sum(c['windows'] for c in checks),results=sum(c['results'] for c in checks),snapshots=sum(c['snapshots'] for c in checks),all_settings_restored=all(c['settings_restored'] for c in checks),checks=checks)


def verify_preflight(folder,digest):
    O.pinned(folder,digest);report=analyze_preflight(folder);require(report==read(folder/'report.json'),'Complete read-only preflight replay');O.pinned(folder,digest);return report


def freeze(preflight,folder,digest):
    verify_preflight(preflight,digest);old=preflight/'prepared';plan=prepared(old,read(preflight/'plan.json')['prepared_sha256'])
    folder.mkdir(parents=True,exist_ok=False);shutil.copytree(old,folder/'carrier')
    save(folder/'plan.json',dict(policy=plan['policy'],preflight=str(preflight),preflight_sha256=digest,carrier_sha256=sha(old/'manifest.json'),input_sha256=T.T.input_inventory(old/'inputs'),sources=plan['sources']))
    save(folder/'manifest.json',S.inventory(folder));print('protocol_manifest_sha256',sha(folder/'manifest.json'),flush=True)


def protocol(folder,digest,match_current=False):
    O.pinned(folder,digest);plan=read(folder/'plan.json');require(plan['policy']==policy(plan['policy'].get('candidate_kind','section')),'Premeasurement formal policy')
    origin=prepared(folder/'carrier',plan['carrier_sha256'],match_current)
    require(plan['policy']==origin['policy'] and plan['sources']==origin['sources'] and plan['input_sha256']==T.T.input_inventory(folder/'carrier/inputs'),'Exact preflighted native inputs and sources')
    preflight=Path(plan['preflight']);verify_preflight(preflight,plan['preflight_sha256'])
    require(read(preflight/'plan.json')['prepared_sha256']==plan['carrier_sha256'],'Same passing preflight carrier');return plan


def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(v) for v in logs),'Seven finite process log ratios')
    values=sorted((math.exp(sum(n*v for n,v in zip(p,logs))/7),w) for p,w in T.T.weights())
    def quantile(rank):
        count=0
        for value,w in values:
            count+=w
            if count>rank:return value
        raise ValueError('Bootstrap rank')
    tail=.05/(2*37*len(COMPARISONS))
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(tail*7**7)),upper=quantile(math.ceil((1-tail)*7**7)-1),process_logs=logs)


def families(processes):
    out={}
    for name,(nm,ns,dm,ds) in COMPARISONS.items():
        logs=[[statistics.median([(math.log(p[c,2*j,nm,ns])-math.log(p[c,2*j,dm,ds])+math.log(p[c,2*j+1,nm,ns])-math.log(p[c,2*j+1,dm,ds]))/2 for j in range(10)]) for c in range(36)] for p in processes]
        out[name]=dict(cases=[dict(name=c['name'],**bounds([p[i] for p in logs])) for i,c in enumerate(S.cases())],all=bounds([statistics.mean(p) for p in logs]))
    return out


def gates(f,short):
    old=T.gates(f,short)
    regressions=[dict(comparison=path+'-candidate/layout',**row) for path in ['scalar','batch'] for row in f[path+'-candidate/layout']['cases'] if row['upper']>1.05]
    aggregate={path:f[path+'-candidate/layout']['all']['upper']<=1 for path in ['scalar','batch']}
    old['candidate_runtime_gate']=old['candidate_runtime_gate'] and not regressions and all(aggregate.values())
    return dict(**old,layout_aggregate_gate=aggregate,layout_case_regressions=regressions)


def summarize(processes,checks,kind='section'):
    values=[{tuple(r[k] for k in ['case','sample','mode','side']):r['seconds'] for r in p['rows']} for p in processes]
    require(len(values)==7 and all(len(v)==len(processes[i]['rows'])==14400 and set(v)==set(sequence(i)) for i,v in enumerate(values)),'All complete formal windows enter statistics')
    require(all(math.isfinite(t) and t>0 for p in values for t in p.values()),'All finite positive formal seconds')
    rows=[r for p in processes for r in p['rows']]
    short=[dict(process=i,case=S.cases()[r['case']]['name'],sample=r['sample'],mode=r['mode'],side=SIDES[r['side']],ms=r['seconds']*1000) for i,p in enumerate(processes) for r in p['rows'] if r['seconds']*1000<1]
    f=families(values)
    def distribution(v):
        v=sorted(v);return dict(minimum=v[0],median=statistics.median(v),p95=v[math.ceil(.95*len(v))-1],maximum=v[-1])
    return dict(policy=policy(kind),performance_acceptance=False,production_change=False,adopted=False,**gates(f,short),families=f,
        rust_over_1_25={path+'-'+n+'/'+ref:[r for r in f[path+'-'+n+'/'+ref]['cases'] if r['upper']>1.25] for path in ['scalar','batch'] for n in MODULES[:3] for ref in ['rust','internal']},
        timed_windows=len(rows),check_windows=sum(p['windows'] for p in checks),logical_results=sum(p['results'] for p in processes),check_results=sum(p['results'] for p in checks),timed_snapshots=sum(p['snapshots'] for p in processes),check_snapshots=sum(p['snapshots'] for p in checks),all_settings_restored=all(p['settings_restored'] for p in processes+checks),
        observed=dict(wall_ms=distribution([r['wall_ms'] for r in rows]),observation_ms=distribution([r['observation_ms'] for r in rows]),signed_wall_minus_thread_ms=distribution([r['signed_wall_minus_thread_ms'] for r in rows]),negative_wall_minus_thread=sum(r['signed_wall_minus_thread_ms']<0 for r in rows),thread_ticks_gcd=math.gcd(*(r['thread_ticks'] for r in rows)),process_ticks_gcd=math.gcd(*(r['process_ticks'] for r in rows)),raw_cycles=distribution([r['raw_cycle_delta'] for r in rows])),
        note='All 1295 endpoints and actual windows retained. Any qualification failure makes every runtime ratio diagnostic. No automatic adoption or whole-language/resource acceptance.')


def run(preparation,folder,digest):
    origin=protocol(preparation,digest,True);folder.mkdir(parents=True,exist_ok=False);shutil.copytree(preparation/'carrier',folder/'prepared')
    save(folder/'plan.json',dict(policy=origin['policy'],protocol_directory=str(preparation),protocol_sha256=digest,recorded_directory=str(folder)));T.T.snapshot(folder,'before.json')
    inputs=folder/'prepared/inputs'
    for index in range(7):
        path=folder/G.filename(index,'guarded');launch=invoke(inputs,index,'guarded',path);parse(path,launch,folder,index,'guarded');print('Completed fresh section check',index,flush=True)
    invoke(inputs,0,'guarded',folder/'wrong.bin',True);negatives(folder,folder,origin['input_sha256'],True)
    for index in range(7):
        path=folder/f'{index}.bin';launch=invoke(inputs,index,'guarded',path,mode='time');parse(path,launch,folder,index,'guarded',False);print('Completed section formal process',index,flush=True)
    T.T.snapshot(folder,'after.json');protocol(preparation,digest,True)
    save(folder/'report.json',analyze(folder));save(folder/'manifest.json',S.inventory(folder));print('batch_manifest_sha256',sha(folder/'manifest.json'),flush=True)


def analyze(folder):
    plan=read(folder/'plan.json');origin=protocol(Path(plan['protocol_directory']),plan['protocol_sha256'])
    require(plan['policy']==origin['policy'],'Same frozen formal policy');O.pinned(folder/'prepared',origin['carrier_sha256'])
    checks,processes=scans(folder,Path(plan['recorded_directory']),True);return summarize(processes,checks,origin['policy'].get('candidate_kind','section'))


def verify(folder,digest):
    O.pinned(folder,digest);report=analyze(folder);require(report==read(folder/'report.json'),'Complete frozen sample/statistic/gate replay');O.pinned(folder,digest);return report


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('action',choices=['prepare','preflight','verify-preflight','freeze','run','verify']);p.add_argument('paths',nargs='+',type=Path)
    p.add_argument('--parent-sha256');p.add_argument('--candidate-sha256');p.add_argument('--manifest-sha256');p.add_argument('--candidate-kind',choices=['section','paired','prefix']);a=p.parse_args();paths=[v.resolve() for v in a.paths]
    require(a.action=='prepare' or a.candidate_kind is None,'Candidate kind is declared only when preparing')
    if a.action=='prepare':
        require(len(paths)==3 and a.parent_sha256 and a.candidate_sha256 and not a.manifest_sha256,'prepare <parent> <section-candidate> <new> --parent-sha256 ... --candidate-sha256 ...');prepare(*paths,a.parent_sha256,a.candidate_sha256,a.candidate_kind or 'section')
    else:
        require(a.manifest_sha256 and not a.parent_sha256 and not a.candidate_sha256,'Explicit manifest digest only')
        action={'preflight':preflight,'verify-preflight':verify_preflight,'freeze':freeze,'run':run,'verify':verify}[a.action]
        require(len(paths)==(1 if a.action.startswith('verify') else 2),'Exact action path count');result=action(*paths,a.manifest_sha256)
        if result is not None:print(json.dumps(result,ensure_ascii=False,indent=2))
