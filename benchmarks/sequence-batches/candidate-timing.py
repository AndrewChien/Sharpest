"""One frozen parent/candidate/two-Rust batch; each A/A pair shares a loaded module."""
import argparse,datetime,importlib.util,json,math,os,shutil,statistics,struct,subprocess,sys,time
from pathlib import Path
sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
spec=importlib.util.spec_from_file_location('scan_base_timing',HERE/'timing.py');T=importlib.util.module_from_spec(spec);spec.loader.exec_module(T)
S=T.S
require,sha,read,save=S.require,S.sha,S.read,S.save
SIDES=['parent-a','parent-b','candidate-a','candidate-b','rust-a','rust-b','internal-a','internal-b']
MODULES=['parent','candidate','rust','internal']
ROLE_FILES=[name+'.dll' for name in MODULES for _ in range(2)]
LOADS=[[(i+j)%8 for j in range(8)] for i in range(7)]
SEED=0x2710AA10
ROW=T.ROW
COMPARISONS={path+'-'+name+'-aa':(mode,side+1,mode,side) for mode,path in enumerate(['scalar','batch']) for side,name in zip(range(0,8,2),MODULES)}
COMPARISONS.update({path+'-'+name+'/'+ref:(mode,side,mode,rs) for mode,path in enumerate(['scalar','batch']) for name,side in [('parent',0),('candidate',2)] for ref,rs in [('rust',4),('internal',6)]})
COMPARISONS.update({path+'-candidate/parent':(mode,2,mode,0) for mode,path in enumerate(['scalar','batch'])})
COMPARISONS.update({path+'-internal/rust':(mode,6,mode,4) for mode,path in enumerate(['scalar','batch'])})
COMPARISONS.update({name+'-batch/scalar':(1,side,0,side) for name,side in zip(MODULES,range(0,8,2))})
SOURCES=['candidate-timing.py','candidate-host.rs','test_candidate_timing.py','timing.py','study.py','cleanup.py','llvm-helper.py','image-helper.py','README.md']


def policy():
    return dict(revision=1,primary='Rust internal functions; Rust export reuse retained',processes=7,samples=16,warmups=2,cases=36,family=37,comparisons=24,
        seed=SEED,load_orders=LOADS,affinity=4,minimum_window_ms=1,aa_factor=1.03,maximum_result_buffer_bytes=S.LIMIT,
        calls='length=0:16777208; otherwise min(262144,max(256,8388608//length)). Fixed; no adaptive budgets.',
        schedule='Eight rotations of [0,1,7,2,6,3,5,4], relabeled/reordered/reversed per case/process, each mirrored. Every role/position and directed adjacency twice; mode order mirrored. Seven load orders do not fully balance eight role positions.',
        checking='All seven indices:128 calls, two mirrored samples, zero warmups. Real wrong-expected negative control before timing.',
        aa='Four modules, eight roles. Each A/B uses the same absolute DLL path, HMODULE and twelve export addresses. This controls scheduling/timing noise at identical callees, not cross-implementation layout/address differences. Unlike revision2 six-role timing.py, no second renamed module per A/A pair. Old failures remain valid for their protocol; their cause is not established.',
        statistic='Median of eight mirrored paired log ratios per process; geometric mean across seven processes;36cases equally weighted.',
        uncertainty='1716multinomial compositions, weights7^7. Each tail .05/(2*37*24); nominal bootstrap Bonferroni allocation, not exact coverage.',
        qualification='Eight A/A families, each37intervals within [1/1.03,1.03]; every timed window>=1ms. One formal batch; never resample to pass.',
        candidate_gate='Qualification required. Both candidate/parent path aggregate uppers<=1; all72case-path uppers<=1.05. Batch reverse-0,span_reverse-0,control-0 each upper<1. Both candidate/Rust references on both paths aggregate uppers<=1.10. Disclose every case upper>1.25. Correctness/resources and full compiler gate remain separate prerequisites.',
        storage='One preallocated output buffer<=64MiB including eight guards. Every actual result checked and losslessly RLE serialized after each window.',
        scope='Native Rust carrier; indirect scalar loop or single batch call. Calls, allocation, initialization, folding, freeing and output writes inside windows. Reset, checks, RLE,I/O outside. Normal callee optimizations allowed; scalar/batch difference is not pure ABI cost. No new GC, whole-process memory, build-time or whole-language acceptance.')


def orders(index,case):
    basis=[tuple((v+r)%8 for v in [0,1,7,2,6,3,5,4]) for r in range(8)]
    labels,state=T.shuffled(8,(SEED+index*36+case)^0x9E3779B9);pairs,state=T.shuffled(8,state);rows=[]
    for pair in pairs:
        state=(1664525*state+1013904223)&0xffffffff;v=tuple(labels[r] for r in basis[pair]);rows.append(v[::-1] if state>>31 else v)
    return rows


def sequence(index,checking=False):
    require(0<=index<7,'Seven process indices');state=SEED+index
    for pair in range(1 if checking else 8):
        cases,state=T.shuffled(36,state)
        for case in cases:
            roles=orders(index,case)[pair]
            for mirror in range(2):
                modes=[0,1] if (case+pair+index+mirror)%2==0 else [1,0]
                for mode in modes:
                    for side in roles if mirror==0 else roles[::-1]:yield case,pair*2+mirror,mode,side


def schedule_check(rows):
    require(len(rows)==9216 and len(set(rows))==9216 and set(rows)=={(c,s,m,r) for c in range(36) for s in range(16) for m in range(2) for r in range(8)},'Complete schedule')
    groups={}
    for c,s,m,r in rows:groups.setdefault((c,m,s),[]).append(r)
    for case in range(36):
        for mode in range(2):
            sets=[tuple(groups[case,mode,s]) for s in range(16)];positions=[[0]*8 for _ in range(8)];adjacency=[[0]*8 for _ in range(8)]
            for roles in sets:
                for pos,r in enumerate(roles):positions[r][pos]+=1
                for a,b in zip(roles,roles[1:]):adjacency[a][b]+=1
            require(len(set(sets))==8 and all(sets.count(v)==2 for v in set(sets)) and all(sets[s]==sets[s+1][::-1] for s in range(0,16,2)),'Eight role orders repeated twice with exact mirrors')
            require(all(v==2 for row in positions for v in row) and all(v==(0 if a==b else 2) for a,row in enumerate(adjacency) for b,v in enumerate(row)),'Role positions and adjacency balance')
    for at in range(0,len(rows),32):
        first,second=rows[at:at+16],rows[at+16:at+32]
        require(first[0][2]!=second[0][2] and first[8][2]!=second[8][2],'Mode order mirrored')
    return dict(windows=len(rows),distinct_per_case_mode=8,role_position_count=2,directed_adjacency_count=2)


def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(v) for v in logs),'Seven finite process log ratios')
    values=sorted((math.exp(sum(n*v for n,v in zip(p,logs))/7),w) for p,w in T.weights())
    def quantile(rank):
        count=0
        for value,w in values:
            count+=w
            if count>rank:return value
        raise ValueError('Bootstrap rank')
    tail=.05/(2*37*len(COMPARISONS))
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(tail*7**7)),upper=quantile(math.ceil((1-tail)*7**7)-1),process_logs=logs)


def summarize(processes):
    families={}
    for name,(nm,ns,dm,ds) in COMPARISONS.items():
        logs=[[statistics.median([(math.log(p[c,2*j,nm,ns])-math.log(p[c,2*j,dm,ds])+math.log(p[c,2*j+1,nm,ns])-math.log(p[c,2*j+1,dm,ds]))/2 for j in range(8)]) for c in range(36)] for p in processes]
        families[name]=dict(cases=[dict(name=c['name'],**bounds([p[i] for p in logs])) for i,c in enumerate(S.cases())],all=bounds([statistics.mean(p) for p in logs]))
    return families


def gates(families,short):
    qualification=T.qualify(families,short)
    regression=[dict(comparison=path+'-candidate/parent',**row) for path in ['scalar','batch'] for row in families[path+'-candidate/parent']['cases'] if row['upper']>1.05]
    aggregate={path:families[path+'-candidate/parent']['all']['upper']<=1 for path in ['scalar','batch']}
    targets={r['name']:r['upper']<1 for r in families['batch-candidate/parent']['cases'] if r['name'] in ['reverse-0','span_reverse-0','control-0']}
    require(len(targets)==3,'All three predeclared candidate targets')
    rust={path:all(families[path+'-candidate/'+ref]['all']['upper']<=1.10 for ref in ['rust','internal']) for path in ['scalar','batch']}
    return dict(qualification=qualification,parent_aggregate_gate=aggregate,parent_case_regressions=regression,target_gates=targets,rust_aggregate_gate=rust,
        candidate_runtime_gate=qualification['qualified'] and all(aggregate.values()) and not regression and all(targets.values()) and all(rust.values()))


def arguments(inputs,index,mode,output,negative=False):
    return list(map(str,[inputs/'host.exe',*[inputs/name for name in ROLE_FILES],inputs/('wrong.bin' if negative else 'inputs.bin'),index,mode,output]))


def parse(path,launch,recorded,index,checking=False,pe=None):
    mode='check' if checking else 'time';output=recorded.parent/(f'check-{index}.bin' if checking else f'{index}.bin')
    args=arguments(recorded,index,mode,output)
    require([launch[k] for k in ['index','command','exit_code']]==[index,args,0],'Actual native invocation')
    begin,end=[datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']]
    require(begin<end and launch['elapsed_seconds']>0 and 0<launch['qpc_before']<launch['qpc_after'] and launch['frequency']>0,'Actual launch clocks')
    pe=pe or T.image_helper(path.parent);actual=path.parent/'inputs';images={name:pe.image(actual/(name+'.dll')) for name in MODULES};host=pe.image(actual/'host.exe')[0]
    def exact(f,n):
        value=f.read(n);require(len(value)==n,'Complete binary record');return value
    times={};durations=[];short=[];total=0
    with path.open('rb') as f:
        require(exact(f,8)==b'SCANB271','Binary magic');size=struct.unpack('<I',exact(f,4))[0];require(0<size<100000,'Bounded metadata');meta=json.loads(exact(f,size))
        require([meta[k] for k in ['Carrier','Index','Testing','Warmups','Samples','LoadOrder']]==['Native',index,checking,0 if checking else 2,2 if checking else 16,LOADS[index]],'Native protocol')
        require(meta['PID']==launch['pid'] and meta['PID']>0 and meta['TID']>0,'Actual process identity')
        created=meta['Creation']/1e7-11644473600
        require(begin.timestamp()-.01<=created<=end.timestamp(),'Actual process creation time')
        require(meta['Frequency']==launch['frequency'] and launch['qpc_before']<=meta['Start']<launch['qpc_after'],'Actual QPC span/frequency')
        require(meta['Affinity']==4 and meta['PreviousAffinity']&4==4 and meta['Clr']==[0,0,0],'Native carrier and affinity')
        require(meta['Host']==args[0] and meta['HostBase']>0 and len(meta['Loops'])==len(set(meta['Loops']))==2 and all(any(a<=p-meta['HostBase']<b for a,b in host) for p in meta['Loops']),'Actual host loop addresses')
        require(len(meta['Modules'])==8 and len({m['Base'] for m in meta['Modules']})==4 and meta['Output']>0 and meta['Output']%4==0,'Eight roles and four modules; aligned output')
        require(all(meta['Modules'][i]==meta['Modules'][i+1] for i in [0,2,4,6]),'A/A identical loaded module and export addresses')
        for side,m in enumerate(meta['Modules']):
            image=images[MODULES[side//2]]
            require(m['Base']>0 and m['Path']==str(recorded/ROLE_FILES[side]),'Actual loaded module path/base')
            for key,names in [('Scalars',S.NAMES),('Batches',[n+'_batch' for n in S.NAMES])]:
                require([v-m['Base'] for v in m[key]]==[image[1][n] for n in names] and all(any(a<=v-m['Base']<b for a,b in image[0]) for v in m[key]),'Actual native export addresses')
        last=meta['Start']
        for ci,si,mi,ki in sequence(index,checking):
            case,sample,mode,side,calls,start,finish,tc,pc,first,last_cpu=ROW.unpack(exact(f,ROW.size));c=S.cases()[ci];expected_calls=128 if checking else c['calls']
            require((case,sample,mode,side,calls)==(ci,si,mi,ki,expected_calls),'Exact sample inventory/order/budget')
            require(last<=start<=finish<=launch['qpc_after'] and (checking or start<finish) and tc>=0 and pc>=0 and first==last_cpu==2,'Pinned monotonic sample clocks');last=finish
            require(max(tc,pc)/1e7<=launch['elapsed_seconds']+.1,'CPU time bounded by external process interval')
            n=struct.unpack('<I',exact(f,4))[0];require(n==1,'Canonical full actual RLE stream')
            value,count=struct.unpack('<iI',exact(f,8));require(value==c['expected'] and count==calls,'Every actual logical result')
            require(struct.unpack('<8i',exact(f,32))==(0x5A5A5A5A,)*8,'Both complete guards')
            seconds=(finish-start)/meta['Frequency'];times[case,sample,mode,side]=seconds;durations.append(seconds*1000);total+=calls
            if not checking and seconds*1000<1:short.append(dict(process=index,case=c['name'],sample=sample,mode=mode,side=SIDES[side],ms=seconds*1000))
        require(exact(f,8)==b'ENDSB271','Completed native footer');rows,finish,restored=struct.unpack('<IqQ',exact(f,20))
        require(rows==len(times) and last<=finish<=launch['qpc_after'] and restored==meta['PreviousAffinity'] and not f.read(1),'Complete inventory, affinity restoration and EOF')
    return dict(meta=meta,times=times,durations=durations,short=short,total=total)


def invoke(inputs,index,mode,path,negative=False):
    args=arguments(inputs,index,mode,path,negative);before=T.input_inventory(inputs);start=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter();start_qpc=T.qpc()
    with path.with_suffix('.log').open('xb') as log:
        process=subprocess.Popen(args,stdout=log,stderr=subprocess.STDOUT,cwd=S.ROOT);code=process.wait()
    record=dict(index=index,command=args,pid=process.pid,exit_code=code,started_utc=start,completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
        elapsed_seconds=time.perf_counter()-tick,qpc_before=start_qpc,qpc_after=T.qpc(),frequency=T.frequency(),inputs_before=before,inputs_after=T.input_inventory(inputs))
    save(path.with_suffix('.launch.json'),record);require(record['inputs_before']==record['inputs_after'],'Stable actual launch inputs')
    require(code!=0 if negative else code==0,'Native control/run failed; preserve batch')
    return record


def origins(prepared,candidate):
    S.verify(prepared);C=S.load('scan_cleanup_candidate',HERE/'cleanup.py');C.verify(candidate);origin=read(candidate/'origin.json')
    require(Path(origin['prepared'])==prepared and origin['prepared_manifest_sha256']==sha(prepared/'manifest.json'),'Candidate and parent from same prepared study')
    return dict(prepared=str(prepared),candidate=str(candidate),prepared_manifest_sha256=sha(prepared/'manifest.json'),candidate_manifest_sha256=sha(candidate/'manifest.json'))


def host_args(source,output):
    return ['rustc',source/'candidate-host.rs','--edition=2024','-C','opt-level=2','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','--emit=link,asm','--crate-name','scan_candidate_host','-o',output/'inputs/host.exe']


def libraries(prepared,candidate,kind='thread'):
    require(kind in ['thread','store','guard-store'],'Explicit known compiler candidate kind')
    stem='thread' if kind=='thread' else 'store'
    return [candidate/'sharpest-parent-o2.dll',candidate/f'sharpest-{stem}-o2.dll',prepared/'rust_o2.dll',prepared/'rust_internal_o2.dll']


def run(prepared,candidate,output):
    require(os.name=='nt','Windows native candidate study');origin=origins(prepared,candidate)
    output.mkdir(parents=True,exist_ok=False);inputs=output/'inputs';inputs.mkdir();source=output/'source';source.mkdir()
    for name in SOURCES:
        original=HERE/name
        if name=='llvm-helper.py':original=S.ROOT/'eng/ablate-append-passes.py'
        if name=='image-helper.py':original=prepared/'source'/name
        shutil.copy2(original,source/name)
    for name,path in zip(MODULES,libraries(prepared,candidate)):shutil.copy2(path,inputs/(name+'.dll'))
    (inputs/'inputs.bin').write_bytes(S.bundle());wrong=bytearray(S.bundle());struct.pack_into('<i',wrong,24,S.cases()[0]['expected']^1);(inputs/'wrong.bin').write_bytes(wrong)
    S.command(output,host_args(source,output),'host-build.log')
    save(output/'plan.json',dict(policy=policy(),cases=S.cases(),recorded_directory=str(output),origin=origin,input_sha256=T.input_inventory(inputs),
        source_sha256={p.name:sha(p) for p in source.iterdir()},schedules=[schedule_check(list(sequence(i))) for i in range(7)],
        rust_version=subprocess.check_output(['rustc','-vV'],encoding='utf-8',errors='replace')))
    T.snapshot(output,'before.json')
    for index in range(7):
        path=output/f'check-{index}.bin';launch=invoke(inputs,index,'check',path);parse(path,launch,inputs,index,True)
    path=output/'wrong.bin';invoke(inputs,0,'check',path,negative=True)
    require('Every logical result must match' in path.with_suffix('.log').read_text(encoding='utf-8',errors='replace'),'Actual wrong-expected negative control')
    for index in range(7):
        path=output/f'{index}.bin';launch=invoke(inputs,index,'time',path);parse(path,launch,inputs,index)
    T.snapshot(output,'after.json');save(output/'report.json',analyze(output));save(output/'manifest.json',S.inventory(output))


def analyze(output):
    plan=read(output/'plan.json');inputs=output/'inputs';recorded=Path(plan['recorded_directory'])
    require(plan['policy']==policy() and plan['cases']==S.cases(),'Frozen premeasurement policy and inputs')
    require(plan['input_sha256']==T.input_inventory(inputs) and (inputs/'inputs.bin').read_bytes()==S.bundle(),'Full input identity')
    require(set(plan['input_sha256'])=={n+'.dll' for n in MODULES}|{'host.exe','host.s','host.pdb','inputs.bin','wrong.bin'},'Exact measurement input names, including actual host build products')
    require(set(plan['source_sha256'])==set(SOURCES) and plan['source_sha256']=={p.name:sha(p) for p in (output/'source').iterdir()},'Full frozen source identity')
    origin=plan['origin'];prepared,candidate=Path(origin['prepared']),Path(origin['candidate'])
    require(sha(prepared/'manifest.json')==origin['prepared_manifest_sha256'] and sha(candidate/'manifest.json')==origin['candidate_manifest_sha256'],'Frozen origin manifests')
    require(all(sha(inputs/(name+'.dll'))==sha(path) for name,path in zip(MODULES,libraries(prepared,candidate))),'Exact actual parent/candidate/Rust DLLs')
    require(plan['schedules']==[schedule_check(list(sequence(i))) for i in range(7)],'Independent balanced schedules')
    build=read(output/'host-build.log.command.json')
    require(build['command']==list(map(str,host_args(recorded/'source',recorded))) and build['exit_code']==0 and build['pid']>0,'Actual native host build')
    wrong=bytearray(S.bundle());struct.pack_into('<i',wrong,24,S.cases()[0]['expected']^1);require((inputs/'wrong.bin').read_bytes()==wrong,'Exact negative input')
    negative=read(output/'wrong.launch.json')
    require(negative['command']==arguments(recorded/'inputs',0,'check',recorded/'wrong.bin',True) and negative['pid']>0 and negative['exit_code']!=0 and negative['inputs_before']==negative['inputs_after']==plan['input_sha256'],'Actual negative invocation')
    require('Every logical result must match' in (output/'wrong.log').read_text(encoding='utf-8',errors='replace') and (output/'wrong.bin').read_bytes()[-28:-20]!=b'ENDSB271','Actual native refusal of wrong expected')
    processes=[];checks=[]
    for checking,collection in [(True,checks),(False,processes)]:
        for index in range(7):
            path=output/(f'check-{index}.bin' if checking else f'{index}.bin');launch=read(path.with_suffix('.launch.json'))
            require(launch['inputs_before']==launch['inputs_after']==plan['input_sha256'],'Actual pre/post launch hashes')
            collection.append(parse(path,launch,recorded/'inputs',index,checking))
    require(len({(p['meta']['PID'],p['meta']['Creation']) for p in checks+processes})==14,'Fourteen independent successful native processes')
    families=summarize([p['times'] for p in processes]);short=[v for p in processes for v in p['short']]
    return dict(policy=policy(),performance_acceptance=False,production_change=False,**gates(families,short),families=families,
        rust_over_1_25={path+'-'+name+'/'+ref:[r for r in families[path+'-'+name+'/'+ref]['cases'] if r['upper']>1.25] for path in ['scalar','batch'] for name in ['parent','candidate'] for ref in ['rust','internal']},
        timed_windows=sum(len(p['times']) for p in processes),check_windows=sum(len(p['times']) for p in checks),
        logical_results=sum(p['total'] for p in processes),check_results=sum(p['total'] for p in checks),
        duration_ms=dict(minimum=min(v for p in processes for v in p['durations']),maximum=max(v for p in processes for v in p['durations'])),
        note='Runtime gate only; qualification failure makes all runtime ratios diagnostic. Cross-implementation module layout is not controlled by same-module A/A. Full compiler/resources gate is separate. No whole-language/GC/memory acceptance.')


def verify(output):
    S.check_inventory(output)
    for name in ['candidate-timing.py','timing.py','study.py','cleanup.py']:
        require(sha(HERE/name)==sha(output/'source'/name),'Exact replay verifiers')
    plan=read(output/'plan.json');require(plan['origin']==origins(Path(plan['origin']['prepared']),Path(plan['origin']['candidate'])),'Reverified compiler/resource origins')
    report=analyze(output);require(read(output/'report.json')==report,'Complete recomputation of all samples and statistics');return report


def replay(recorded,output):
    """Correct analysis in a new archive; never change or rerun recorded samples."""
    S.check_inventory(recorded);replay_contract(recorded);output.mkdir(parents=True,exist_ok=False);source=output/'source';source.mkdir()
    for name in SOURCES:
        original=HERE/name
        if name in ['llvm-helper.py','image-helper.py']:original=recorded/'source'/name
        shutil.copy2(original,source/name)
    save(output/'replay.json',dict(recorded_directory=str(recorded),recorded_manifest_sha256=sha(recorded/'manifest.json'),
        correction='Accept the actual rustc --emit=link,asm host.s and MSVC host.pdb already frozen in every pre/post input inventory. No sample, schedule, policy, budget, statistic or gate changed.',
        source_sha256={p.name:sha(p) for p in source.iterdir()}))
    plan=read(recorded/'plan.json');origins(Path(plan['origin']['prepared']),Path(plan['origin']['candidate']))
    save(output/'report.json',analyze(recorded));save(output/'manifest.json',S.inventory(output))


def verify_replay(output):
    S.check_inventory(output);replay=read(output/'replay.json');recorded=Path(replay['recorded_directory']);S.check_inventory(recorded)
    replay_contract(recorded)
    require(sha(recorded/'manifest.json')==replay['recorded_manifest_sha256'],'Unchanged original batch archive')
    require(set(replay['source_sha256'])==set(SOURCES) and replay['source_sha256']=={p.name:sha(p) for p in (output/'source').iterdir()},'Exact revised replay source set')
    for name in ['candidate-timing.py','timing.py','study.py','cleanup.py']:
        require(sha(HERE/name)==sha(output/'source'/name),'Exact revised replay verifiers')
    plan=read(recorded/'plan.json');require(plan['origin']==origins(Path(plan['origin']['prepared']),Path(plan['origin']['candidate'])),'Reverified original compiler/resource origins')
    report=analyze(recorded);require(read(output/'report.json')==report,'Recomputed unchanged samples with corrected artifact inventory');return report


def replay_contract(recorded):
    before="    require(set(plan['input_sha256'])=={n+'.dll' for n in MODULES}|{'host.exe','inputs.bin','wrong.bin'},'Exact measurement input names')"
    after="    require(set(plan['input_sha256'])=={n+'.dll' for n in MODULES}|{'host.exe','host.s','host.pdb','inputs.bin','wrong.bin'},'Exact measurement input names, including actual host build products')"
    original=(recorded/'source/candidate-timing.py').read_text(encoding='utf-8').split("if __name__=='__main__':",1)[0]
    revised=Path(__file__).read_text(encoding='utf-8').split('def replay(',1)[0]
    require(original.count(before)==1 and original.replace(before,after).rstrip()==revised.rstrip(),'Only the declared input-name check differs in original analysis, policy and statistics')
    for name in ['timing.py','study.py','cleanup.py']:
        require(sha(HERE/name)==sha(recorded/'source'/name),'Original analysis dependencies unchanged')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify','replay','verify-replay']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='run':require(len(paths)==3,'run <prepared-study> <candidate> <new-output>');run(*paths)
    elif args.action=='replay':require(len(paths)==2,'replay <frozen-batch> <new-output>');replay(*paths)
    else:require(len(paths)==1,'verify[-replay] <output>');print(json.dumps((verify_replay if args.action=='verify-replay' else verify)(paths[0]),ensure_ascii=False,indent=2))
