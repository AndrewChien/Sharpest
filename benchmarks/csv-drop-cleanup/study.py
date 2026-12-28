"""Four-role retrospective CSV impact check; original full-call oracle and heap model retained."""
from pathlib import Path
import argparse,ctypes,datetime,gzip,hashlib,importlib.util,itertools,json,math,os,shutil,statistics,struct,subprocess,time
ROOT=Path(__file__).resolve().parents[2]
def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module
CSV=load('csv_drop_original_study',ROOT/'benchmarks/index-of-any/csv-study.py');BASE=CSV.BASE
require,sha,read,save=BASE.require,BASE.sha,BASE.read,BASE.save
SIDES=['before','duplicate','after','rust'];ORDERS=list(itertools.permutations(range(4)))
LOADS=[[0,1,2,3],[1,2,3,0],[2,3,0,1],[3,0,1,2],[3,2,1,0],[0,3,2,1],[1,0,3,2]]
GROUP=struct.Struct('<iiqqqqII');CHUNK=struct.Struct('<iiiiqq')
SOURCES=['benchmarks/csv-drop-cleanup/'+n for n in ['study.py','test_study.py','host.rs','README.md']]+[
    'benchmarks/index-of-any/csv-study.py','benchmarks/csv-row-scan/recheck.py','eng/analyze-csv-scan.py',
    'eng/csv-scan-corpus.py','benchmarks/csv-entity-mapping/native-timing/measure.py','eng/analyze-fastenshtein-costs.py']
def inventory(folder):return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file() and p!=folder/'manifest.json'}
def sources():return {name:sha(ROOT/name) for name in SOURCES}
def policy():
    return dict(revision=239,roles=SIDES,processes=7,samples=12,warmups=8,affinity_cpu=2,cases=28,family=31,chunks_per_side=32,
        unit_budget=8388608,empty_calls=4194304,load_orders=LOADS,aggregates=['main24','borrow12','owned12'],
        chronology='Retrospective impact check of already-implemented round238 cleanup, not pre-implementation qualification. Freeze before any new sampling. One formal four-role batch; embedded byte-identical before/duplicate checks measurement error in the same processes.',
        statistic='Within-process median of12 paired log ratios of32-chunk service sums; equal-case aggregate logs; geometric mean across7 processes; exact1716 compositions/7^7 weights; each tail alpha=.05/31 separately per comparison, no joint coverage claim.',
        qualification='Every duplicate/before case and aggregate interval inside[1/1.03,1.03], every logical role service>=5ms. Smoke never qualifies. Failed qualification makes other timing diagnostic only; retain all values, no resampling/filtering.',
        protection='Preserve original CSV bounds: every after/before case/aggregate upper<=1.03; every after/Rust case/aggregate upper<=1.10. Report all failures separately. Claim improvement only with upper<1 and embedded qualification passing. No new production optimization in this protocol.',
        scheduling='Sixteen permutation/reverse pairs per logical sample, permutation=(sample*16+pair+case+process)%24. All24 permutations equally occur across12 samples; four disjoint complete buffers rotate by(side+sample+case+process)%4. Validate/RLE only after128 chunks.',
        scope='Original28 complete CsvRowScan tasks including24 main,2 empty,2 error, exact scalar return and read-only input. Hash consumes all fields/code units but is not collision-free. Timed input copy, parsing, retention/consumption,Reset,drop and output store. Service sums exclude gaps and are not whole-triplet throughput. No RSS,GC,build-speed or full-language claim.')
def timing_cases(prepared):
    rows=[]
    for row in read(prepared/'probe/cases.json'):
        n=len(row['Input']);calls=4194304 if not n else min(4194304,max(32,((8388608+n-1)//n+31)//32*32))
        rows.append(dict(row,Calls=calls))
    require(len(rows)==28,'All28 original cases');return rows
def groups(index,samples=12):
    state=(0x5EED7811+index)&0xffffffff;result=[]
    for sample in range(samples):
        values=list(range(28))
        for i in range(27,0,-1):state=(1664525*state+1013904223)&0xffffffff;j=state%(i+1);values[i],values[j]=values[j],values[i]
        result.extend((case,sample) for case in values)
    return result
def chunks(index,case,sample,calls):
    size=calls//32;rotation=(sample+case+index)%4
    return [(side,(pair*2+turn)*size,size,(side+rotation)%4) for pair in range(16) for turn in range(2)
        for side in (ORDERS[(sample*16+pair+case+index)%24] if turn==0 else ORDERS[(sample*16+pair+case+index)%24][::-1])]
def bounds(logs):return dict(BASE.API.bounds(logs),process_logs=logs)
def analyze(times,minimum):
    families={};qualification=[];failures=[]
    for numerator,denominator in [('duplicate','before'),('after','before'),('after','rust'),('before','rust')]:
        a,b=SIDES.index(numerator),SIDES.index(denominator);rows=[]
        for case in range(28):rows.append(dict(case=case,**bounds([statistics.median(math.log(t[case,s,a]/t[case,s,b]) for s in range(12)) for t in times])))
        aggregates={name:bounds([statistics.mean(rows[i]['process_logs'][p] for i in ids) for p in range(7)]) for name,ids in [('main24',range(24)),('borrow12',range(0,24,2)),('owned12',range(1,24,2))]}
        key=numerator+'/'+denominator;families[key]=dict(cases=rows,aggregates=aggregates)
        for row in rows+[dict(case=name,**value) for name,value in aggregates.items()]:
            if numerator=='duplicate' and (row['Lower']<1/1.03 or row['Upper']>1.03):qualification.append(dict(case=row['case'],lower=row['Lower'],upper=row['Upper']))
            if numerator=='after':
                limit=1.03 if denominator=='before' else 1.10
                if row['Upper']>limit:failures.append(dict(comparison=key,case=row['case'],upper=row['Upper'],limit=limit))
    if minimum<5:qualification.append(dict(case='minimum_logical_service_ms',actual=minimum,limit=5))
    return dict(families=families,qualification_failures=qualification,protection_failures=failures,qualified=not qualification)
def freeze(folder):
    folder.mkdir(parents=True,exist_ok=False)
    for name in SOURCES:
        path=folder/'source'/name;path.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(ROOT/name,path)
def prepare(before,after,folder):
    freeze(folder);start=sources();save(folder/'plan.json',dict(policy=policy(),sources=start))
    env=os.environ.copy();os.environ.update(SHARPEST_TARGET_CPU='x86-64',SHARPEST_TARGET_FEATURES='-sse3,-ssse3,-sse4.1,-sse4.2,-avx,-avx2,-bmi,-bmi2');os.environ.pop('SHARPEST_LLVM_PASSES',None)
    try:CSV.prepare(before,after,folder/'probe','HEAD',same_reader=True)
    finally:os.environ.clear();os.environ.update(env)
    identity=read(folder/'probe/source-identity.json')
    require(identity['cli']['before']['compiler']!=identity['cli']['after']['compiler'],'Distinct actual before/after compilers')
    for name in identity['sources']:
        if name.startswith('source/before/'):
            other=name.replace('source/before/','source/after/');data=(folder/'probe'/name).read_bytes()
            require(data==(folder/'probe'/other).read_bytes()==(ROOT/name.removeprefix('source/before/')).read_bytes(),'Same committed CSV module and oracle worktree source')
    BASE.command(folder,['rustc',ROOT/'benchmarks/csv-drop-cleanup/host.rs','--edition=2024','-C','opt-level=3','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-o',folder/'host.exe'],'host.log')
    require(sources()==start,'Unchanged preparation sources');save(folder/'manifest.json',inventory(folder))
def verify_prepared(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact prepared inventory');plan=read(folder/'plan.json')
    require(plan==dict(policy=policy(),sources=sources()) and all(sha(folder/'source'/n)==v for n,v in plan['sources'].items()),'Fixed prepared policy/sources')
    outputs,heap,cases=BASE.verify_prepared(folder/'probe');count=CSV.fresh_results(folder/'probe')
    for profile in ['dev','release']:
        for side in ['before','after','rust']:
            fresh=json.loads(subprocess.check_output(['dotnet',str(folder/'probe/heap-host/Host.dll'),str(folder/'probe'/profile/(side+'.dll')),str(folder/'probe/inputs.bin')]))
            saved=read(folder/f'probe/heap/{profile}-{side}.json')
            require(fresh['SHA256'].lower()==sha(folder/'probe'/profile/(side+'.dll')) and fresh['Runtime']=='10.0.10' and Path(fresh['Library']).resolve()==(folder/'probe'/profile/(side+'.dll')).resolve(),'Actual fresh heap library/runtime')
            require(fresh['Rows']==saved['Rows'],'Fresh complete actual heap observations')
    return dict(native_results=count,heap_records=len(heap),cases=len(cases),manifest_sha256=sha(folder/'manifest.json'))
def measure(prepared,folder,smoke=False):
    receipt=verify_prepared(prepared);freeze(folder);shutil.copytree(prepared,folder/'prepared');inputs=folder/'inputs';inputs.mkdir()
    for side in SIDES:shutil.copy2(prepared/'probe/release'/('before.dll' if side=='duplicate' else side+'.dll'),inputs/(side+'.dll'))
    shutil.copy2(prepared/'host.exe',inputs/'host.exe');cases=timing_cases(prepared);(inputs/'inputs.bin').write_bytes(BASE.API.encode(cases))
    plan=dict(kind='smoke' if smoke else 'formal',policy=policy(),sources=sources(),cases=cases,prepared_receipt=receipt,recorded_directory=str(folder),input_sha256={p.name:sha(p) for p in inputs.iterdir()})
    require(plan['input_sha256']['before.dll']==plan['input_sha256']['duplicate.dll']!=plan['input_sha256']['after.dll'],'Exact identical control and changed candidate');save(folder/'plan.json',plan);launches=[]
    for index in range(1 if smoke else 7):
        raw=folder/f'{index}.bin';args=[inputs/'host.exe',*[inputs/(s+'.dll') for s in SIDES],inputs/'inputs.bin',index,raw,'smoke' if smoke else 'formal'];started=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
        with (folder/f'{index}.log').open('xb') as log:process=subprocess.Popen(list(map(str,args)),cwd=ROOT,stdout=log,stderr=subprocess.STDOUT);code=process.wait()
        launches.append(dict(index=index,pid=process.pid,command=list(map(str,args)),exit_code=code,started_utc=started,completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick));require(code==0,'Native process failed; preserve batch')
        with raw.open('rb') as source,gzip.open(raw.with_suffix('.bin.gz'),'wb') as target:shutil.copyfileobj(source,target)
        raw.unlink();print('Completed CSV impact process',index,process.pid,flush=True)
    require(sources()==plan['sources'] and all(sha(inputs/n)==v for n,v in plan['input_sha256'].items()),'Unchanged formal source and inputs');save(folder/'launches.json',dict(plan_sha256=sha(folder/'plan.json'),launches=launches));save(folder/'manifest.json',inventory(folder))
def verify(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact timing inventory');plan=read(folder/'plan.json');launches=read(folder/'launches.json');recorded=Path(plan['recorded_directory']);smoke=plan['kind']=='smoke'
    require(plan['kind'] in ['smoke','formal'] and plan['policy']==policy() and plan['sources']==sources(),'Fixed timing policy and sources')
    require(all(sha(folder/'source'/n)==v for n,v in plan['sources'].items()),'Exact frozen timing sources')
    require(verify_prepared(folder/'prepared')==plan['prepared_receipt'],'Exact prepared native/resource evidence');cases=timing_cases(folder/'prepared');require(plan['cases']==cases,'All28 exact tasks and fixed calls')
    inputs=folder/'inputs';require(set(plan['input_sha256'])=={s+'.dll' for s in SIDES}|{'host.exe','inputs.bin'},'Exact timing input set')
    for name,digest in plan['input_sha256'].items():require(sha(inputs/name)==digest,'Actual timing input '+name)
    require((inputs/'inputs.bin').read_bytes()==BASE.API.encode(cases),'Exact independent input encoding')
    require(sha(inputs/'before.dll')==sha(inputs/'duplicate.dll')!=sha(inputs/'after.dll'),'Exact embedded identical control')
    for side in SIDES:require(sha(inputs/(side+'.dll'))==sha(folder/'prepared/probe/release'/('before.dll' if side=='duplicate' else side+'.dll')),'Exact prepared timed library '+side)
    require(sha(inputs/'host.exe')==sha(folder/'prepared/host.exe'),'Exact prepared native host')
    processes,samples,warmups=(1,1,1) if smoke else (7,12,8);require(launches['plan_sha256']==sha(folder/'plan.json') and len(launches['launches'])==processes,'Complete actual launches')
    images={s:BASE.API.export_summary((inputs/(s+'.dll')).read_bytes()) for s in SIDES};ranges=BASE.API.ranges((inputs/'host.exe').read_bytes());times=[];pids=set();prior=None;timed=0;chunk_count=0;logical=[];chunk_ms=[];gap_ms=[];spans=[];metadata=[]
    for index,launch in enumerate(launches['launches']):
        command=[str(recorded/'inputs/host.exe'),*[str(recorded/'inputs'/(s+'.dll')) for s in SIDES],str(recorded/'inputs/inputs.bin'),str(index),str(recorded/f'{index}.bin'),'smoke' if smoke else 'formal']
        require((launch['index'],launch['command'],launch['exit_code'])==(index,command,0),'Actual native invocation');start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']);require(start<end and launch['elapsed_seconds']>0 and (prior is None or prior<=start),'Sequential independent processes');prior=end
        with gzip.open(folder/f'{index}.bin.gz','rb') as stream:
            require(stream.read(8)==b'CSCH239A','Native format');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata length');meta=json.loads(stream.read(size));metadata.append(meta)
            require((meta['Carrier'],meta['Mode'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'],meta['ChunksPerSide'])==('Native','smoke' if smoke else 'formal',index,LOADS[index],warmups,samples,32),'Native process policy')
            created=meta['ProcessCreationFileTime']/10000000-11644473600;require(start.timestamp()-.2<=created<=end.timestamp() and meta['PID']==launch['pid'] and meta['PID'] not in pids and meta['TID']>0,'Actual independent process');pids.add(meta['PID'])
            require(meta['AffinityMask']==4 and meta['PreviousAffinityMask']&4==4 and meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'Native affinity and clocks')
            capacity=max(c['Calls'] for c in cases);buffers=meta['OutputBuffers'];require(meta['OutputCapacity']==capacity and len(buffers)==4 and all(0<a<a+capacity*4<2**64 and a%4==0 for a in buffers) and all(a+capacity*4<=b for a,b in zip(sorted(buffers),sorted(buffers)[1:])),'Four actual disjoint complete buffers')
            require(meta['Host']==command[0] and BASE.API.native_address(meta['HostBase'],meta['LoopEntry'],ranges),'Actual native loop address')
            require(len(meta['Modules'])==4 and len({m['Base'] for m in meta['Modules']})==4,'Four actual loaded modules')
            for side,module in zip(SIDES,meta['Modules']):require(module['Name']==side and module['Path']==str(recorded/'inputs'/(side+'.dll')) and module['Base']>0 and module['Export']-module['Base']==images[side]['RVA'],'Actual timed export binding')
            last=meta['StartQpc'];t={}
            for case,sample in groups(index,samples):
                ci,si,begin,finish,tc,pc,first_cpu,last_cpu=GROUP.unpack(stream.read(GROUP.size));require((ci,si)==(case,sample),'Exact case/sample sequence');require(last<=begin<finish and tc>=0 and pc>=0 and first_cpu==last_cpu==2,'Logical clocks and CPU');last=finish;cursor=begin;totals=[0]*4;gaps=0
                for expected in chunks(index,case,sample,cases[case]['Calls']):
                    side,offset,count,slot,gap,duration=CHUNK.unpack(stream.read(CHUNK.size));require((side,offset,count,slot)==expected,'Exact mirrored chunk order/count/buffer');require(gap>=0 and duration>0,'Positive chunk and gap');cursor+=gap+duration;gaps+=gap;totals[side]+=duration;chunk_count+=1;chunk_ms.append(duration/meta['Frequency']*1000)
                require(cursor==finish,'Exact group span and gaps');spans.append((finish-begin)/meta['Frequency']*1000);gap_ms.append(gaps/meta['Frequency']*1000)
                for side in range(4):
                    count=cases[case]['Calls'];runs=struct.unpack('<I',stream.read(4))[0];require(0<runs<=count,'RLE run count');values=[struct.unpack('<iI',stream.read(8)) for _ in range(runs)]
                    require(sum(n for _,n in values)==count and all(n>0 and value==cases[case]['Expected'] for value,n in values) and all(a[0]!=b[0] for a,b in zip(values,values[1:])),'Every complete timed output');timed+=count;t[case,sample,side]=totals[side];logical.append(totals[side]/meta['Frequency']*1000)
            require(stream.read(8)==b'CSCHEND!','Native footer');n,c,finish=struct.unpack('<IIq',stream.read(16));require((n,c)==(28*samples,28*samples*128) and finish>=last and not stream.read(1),'Complete logical/chunk records');times.append(t)
    def summary(v):return dict(min=min(v),median=statistics.median(v),max=max(v))
    stats=dict(families={},qualification_failures=[dict(case='smoke',reason='Never eligible')],protection_failures=[],qualified=False) if smoke else analyze(times,min(logical))
    for family in stats['families'].values():
        for row,c in zip(family['cases'],cases):row['name']=c['Name']
    return dict(kind=plan['kind'],policy=policy(),native=plan['prepared_receipt'],timed_outputs=timed,chunks=chunk_count,process_ids=sorted(pids),logical_service_ms=summary(logical),chunk_ms=summary(chunk_ms),gap_ms=summary(gap_ms),span_ms=summary(spans),process_metadata=metadata,**stats)
if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','verify-prepared','smoke','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==3,'prepare <before-cli> <after-cli> <new-directory>');prepare(*paths)
    elif args.action in ['smoke','run']:require(len(paths)==2,'smoke/run <prepared-directory> <new-directory>');measure(*paths,smoke=args.action=='smoke')
    else:require(len(paths)==1,'verify/verify-prepared <directory>');print(json.dumps((verify if args.action=='verify' else verify_prepared)(paths[0]),ensure_ascii=False,indent=2))
