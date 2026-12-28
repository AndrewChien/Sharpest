"""Five-role Fastenshtein carrier with five exact fixed-base loading epochs."""
from pathlib import Path
import argparse,datetime,gzip,importlib.util,itertools,json,math,shutil,statistics,struct,subprocess,tempfile,time
ROOT=Path(__file__).resolve().parents[3]
def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module
NATIVE=load('single_column_native',ROOT/'benchmarks/fastenshtein/nested-fixed/native.py')
PE=load('fixed_loading_pe',ROOT/'benchmarks/fastenshtein/nested-fixed/pe.py')
REFERENCE=load('single_column_pe',ROOT/'benchmarks/fastenshtein/initialization/measure.py')
require,sha,read,save=NATIVE.require,NATIVE.sha,NATIVE.read,NATIVE.save
SIDES=['before','duplicate','reference','after','rust'];ORDERS=list(itertools.permutations(range(5)))
PAIRS=[order for order in ORDERS if order<order[::-1]]
GROUP=struct.Struct('<iiqqqqII');CHUNK=struct.Struct('<iiiiqq')
AGGREGATES=[('main17',list(range(15))+[18,19]),('all20',list(range(20))),('single26',list(range(20,46))),('all46',list(range(46)))]
SOURCES=['benchmarks/fastenshtein/nested-fixed/'+n for n in ['study.py','native.py','pe.py','mapping.rs','layout.rs','test_study.py','host.rs','README.md']]+[
    'benchmarks/fastenshtein/nested-balanced/native.py',
    'benchmarks/fastenshtein/single-column/native.py',
    'benchmarks/fastenshtein/drop-impact/native.py',
    'benchmarks/fastenshtein/initialization/measure.py','eng/analyze-fastenshtein-costs.py',
    'eng/verify-fastenshtein.py','eng/verify-ref-local-codegen.py','modules/Fastenshtein/StaticLevenshtein.sp',
    'benchmarks/fastenshtein/main.rs','benchmarks/fastenshtein/Probe.cs',
    *['benchmarks/fastenshtein/'+part+'/'+n for part in ['host','heap-host'] for n in ['Host.csproj','Program.cs','packages.lock.json']],
    'benchmarks/retained-objects/host/HeapObservation.cs','third_party/fastenshtein/StaticLevenshtein.cs',
    'third_party/fastenshtein/LICENSE','third_party/fastenshtein/upstream.json','global.json','Directory.Build.props']

def inventory(folder):return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file() and p!=folder/'manifest.json'}
def sources():return {name:sha(ROOT/name) for name in SOURCES}
def policy():
    return dict(revision=245,roles=SIDES,processes=7,epochs=5,samples_per_epoch=5,samples=25,warmups=8,affinity_cpu=2,cases=46,family=50,chunks_per_side=48,
        fixed_bases=PE.BASES,load_orders=[[load_order(p,e) for e in range(5)] for p in range(7)],aggregates=[name for name,_ in AGGREGATES],
        chronology='Protocol committed before new timing and implementation. Untimed fixed mapping and occupied-slot observations may precede commit. One independent qualification with current compiler before any production edit, then one candidate batch only. Preserve round242 protection failures and failed243/244 qualifications.',
        statistic='Within each process, equal mean of five epoch medians of five paired log ratios of48-chunk service sums; equal-case aggregate logs; geometric mean across7 processes; exact1716 compositions/7^7 weights; each tail alpha=.05/50 separately per comparison.',
        qualification='Every duplicate/before case and aggregate interval inside[1/1.03,1.03], every logical role service>=5ms, each of all five roles visits the same five actual module bases exactly once per process, every epoch actually unloaded. Smoke never qualifies; failed independent qualification blocks implementation and candidate sampling.',
        protection='Every candidate after/before and after/reference endpoint upper<=1.03; every after/Rust endpoint upper<=1.10. Additional single26 after/before upper<0.95 required. Preserve all failures; all46 and old20/main17 cannot waive any single-column endpoint.',
        scheduling='Five loading epochs rotate all five roles through the same five fixed bases. Every actual base must equal the predetermined slot; occupied slots cause load failure. Fixed PE variants retain section layouts and differ only by declared DIR64 pointers and fixed-loading headers. Per sample24 canonical permutation/reverse pairs indexed by(sample*24+pair+case+process)%60. Each epoch5 samples covers all120 permutations twice, each role position/directed neighbor48 times. Five buffers rotate by(side+sample+case+process)%5; each role visits every buffer once per epoch. Validate/RLE after240 chunks.',
        scope='All46 original242 tasks and answers, Calls rounded up to48 before observation. Current before7412d8, historical reference f21980, duplicate exact current, candidate after, Rust O2. Complete C ABI task including allocation/free/output stores. Loading/unloading/warmup excluded. No RSS/GC/deployment/build-time/full-language claim.')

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

def fixed_path(folder,slot,side):return folder/'fixed'/str(slot)/(side+'.dll')

def prepare_fixed(folder):
    images=[];probe=folder/'probe'
    (folder/'fixed-values').mkdir()
    for slot,base in enumerate(PE.BASES):
        for side in SIDES:
            original=(probe/'release'/('before.dll' if side=='duplicate' else side+'.dll')).read_bytes();path=fixed_path(folder,slot,side);path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(PE.fixed(original,base))
            images.append(dict(slot=slot,side=side,**PE.receipt(original,path.read_bytes(),base)))
            label=f'{slot}-{side}';NATIVE.command(folder,[*NATIVE.host(probe),path,label,folder/'fixed-values'/(label+'.gz')],f'fixed-checks/{label}/values.json')
            for mode in ['guard','aliases']:NATIVE.command(folder,[*NATIVE.host(probe),mode,path],f'fixed-checks/{label}/{mode}.json')
            for kind in range(8):NATIVE.command(folder,[*NATIVE.host(probe),'invalid',path,kind],f'fixed-checks/{label}/invalid-{kind}.log',expected=70)
            NATIVE.command(folder,[*NATIVE.host(probe,True),path,probe/'inputs.bin'],f'fixed-checks/{label}/heap.json')
    save(folder/'fixed-images.json',images)
    for index in range(7):
        for mode in ['layout','collision']:NATIVE.command(folder,[folder/'layout.exe',folder,index,mode,probe/'inputs.bin',folder/f'layout/{index}-{mode}.json'],f'layout/{index}-{mode}.log')

def verify_fixed(folder):
    probe=folder/'probe';images=[];expected=NATIVE.ORACLE.expected_records();digest=__import__('hashlib').sha256(expected).hexdigest().upper()
    with tempfile.TemporaryDirectory(prefix='sharpest-fixed-replay-') as name:
        scratch=Path(name)
        for slot,base in enumerate(PE.BASES):
            for side in SIDES:
                path=fixed_path(folder,slot,side);original=(probe/'release'/('before.dll' if side=='duplicate' else side+'.dll')).read_bytes()
                images.append(dict(slot=slot,side=side,**PE.receipt(original,path.read_bytes(),base)))
                label=f'{slot}-{side}';saved=read(folder/f'fixed-checks/{label}/values.json')
                require(saved==dict(Implementation=label,Inputs=262864,ResultsSHA256=digest) and gzip.decompress((folder/'fixed-values'/(label+'.gz')).read_bytes())==expected,'Every fixed saved complete output')
                fresh=scratch/(label+'.gz');actual=json.loads(subprocess.check_output(list(map(str,[*NATIVE.host(probe),path,label,fresh]))))
                require(actual==saved and gzip.decompress(fresh.read_bytes())==expected,'Every fixed fresh complete output')
                for mode,oracle in [('guard',NATIVE.expected_guards()),('aliases',NATIVE.expected_aliases())]:
                    require(read(folder/f'fixed-checks/{label}/{mode}.json')==oracle and json.loads(subprocess.check_output(list(map(str,[*NATIVE.host(probe),mode,path]))))==oracle,'Every fixed protected/aliased buffer')
                for kind in range(8):
                    require(read(folder/f'fixed-checks/{label}/invalid-{kind}.log.receipt.json')['exit_code']==70,'Saved fixed invalid descriptor')
                    process=subprocess.run(list(map(str,[*NATIVE.host(probe),'invalid',path,kind])),stdout=subprocess.PIPE,stderr=subprocess.PIPE);require(process.returncode==70,'Actual fixed invalid descriptor')
                heap=read(folder/f'fixed-checks/{label}/heap.json');NATIVE.inspect_heap(heap)
                actual=json.loads(subprocess.check_output(list(map(str,[*NATIVE.host(probe,True),path,probe/'inputs.bin']))));NATIVE.inspect_heap(actual)
                baseline=read(probe/('heap/release-'+('before' if side=='duplicate' else side)+'.json'));require(actual==heap==baseline,'All fixed native heap metrics retained')
        for index in range(7):
            for mode in ['layout','collision']:
                saved=read(folder/f'layout/{index}-{mode}.json');fresh=scratch/f'{index}-{mode}.json'
                subprocess.run(list(map(str,[folder/'layout.exe',folder,index,mode,probe/'inputs.bin',fresh])),check=True,stdout=subprocess.PIPE,stderr=subprocess.PIPE);actual=read(fresh)
                for value in [saved,actual]:
                    require(value['pid']>0 and value['process']==index and value['mode']==mode and value['unloaded'] is True and len(value['records'])==25,'Complete actual untimed native mapping/control process')
                    for i,row in enumerate(value['records']):
                        if mode=='collision':require(row['slot']==i//5 and row['side']==i%5 and row['handle']==0 and row['error']>0,'Occupied actual fixed slot rejects loading without fallback')
                        else:
                            epoch,side=divmod(i,5);slot=load_order(index,epoch).index(side);rva=export_summary(fixed_path(folder,slot,SIDES[side]).read_bytes())['RVA']
                            require(row==dict(epoch=epoch,slot=slot,side=side,base=PE.BASES[slot],export=PE.BASES[slot]+rva,values=46),'All five roles visit exact five actual bases with complete values')
    require(images==read(folder/'fixed-images.json'),'Exact original-to-fixed derivation receipts')
    return dict(fixed_native_results=25*262864,fixed_guard_cases=1600,fixed_alias_cases=500,fixed_invalid_runs=200,fixed_heap_windows=1150,fixed_positive_controls=1150,fixed_layout_results=8050,fixed_collision_rejections=175)
def prepare(before,reference,after,folder):
    freeze(folder);start=sources();save(folder/'plan.json',dict(policy=policy(),sources=start))
    NATIVE.prepare(before,reference,after,folder/'probe')
    NATIVE.command(folder,['rustc',ROOT/'benchmarks/fastenshtein/nested-fixed/host.rs','--edition=2024','-C','opt-level=3','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-o',folder/'host.exe'],'host.log')
    NATIVE.command(folder,['rustc',ROOT/'benchmarks/fastenshtein/nested-fixed/layout.rs','--edition=2024','-C','opt-level=3','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-o',folder/'layout.exe'],'layout-host.log')
    prepare_fixed(folder)
    require(sources()==start,'Unchanged preparation sources');save(folder/'manifest.json',inventory(folder))

def verify_prepared(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact prepared inventory');plan=read(folder/'plan.json')
    require(plan==dict(policy=policy(),sources=sources()) and all(sha(folder/'source'/n)==v for n,v in plan['sources'].items()),'Fixed prepared policy and sources')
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
    processes,epoch_count,samples_per_epoch,warmups=(1,1,1,1) if smoke else (7,5,5,8);samples=epoch_count*samples_per_epoch
    require(launches['plan_sha256']==sha(folder/'plan.json') and len(launches['launches'])==processes,'Complete actual launches')
    images={s:export_summary((inputs/(s+'.dll')).read_bytes()) for s in SIDES};ranges=NATIVE.COST.executable_ranges((inputs/'host.exe').read_bytes());times=[];pids=set();prior=None;timed=0;chunk_count=0;logical=[];chunk_ms=[];gap_ms=[];spans=[];metadata=[];epoch_metadata=[];layouts=[]
    def json_record(stream):
        size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata length');return json.loads(stream.read(size))
    for index,launch in enumerate(launches['launches']):
        require(read(folder/f'{index}.launch.json')==launch,'Exact per-process launch preserved before exit check')
        command=[str(recorded/'inputs/host.exe'),*[str(recorded/'inputs'/(s+'.dll')) for s in SIDES],str(recorded/'inputs/inputs.bin'),str(index),str(recorded/f'{index}.bin'),'smoke' if smoke else 'formal']
        require((launch['index'],launch['command'],launch['exit_code'])==(index,command,0),'Actual native invocation');start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']);require(start<end and launch['elapsed_seconds']>0 and (prior is None or prior<=start),'Sequential independent processes');prior=end
        with gzip.open(folder/f'{index}.bin.gz','rb') as stream:
            require(stream.read(8)==b'FSCH245A','Native format');meta=json_record(stream);metadata.append(meta)
            require((meta['Carrier'],meta['Mode'],meta['ProcessIndex'],meta['Warmups'],meta['Samples'],meta['Epochs'],meta['SamplesPerEpoch'],meta['ChunksPerSide'])==('Native','smoke' if smoke else 'formal',index,warmups,samples,epoch_count,samples_per_epoch,48),'Native process policy')
            created=meta['ProcessCreationFileTime']/10000000-11644473600;require(start.timestamp()-.2<=created<=end.timestamp() and meta['PID']==launch['pid'] and meta['PID'] not in pids and meta['TID']>0,'Actual independent process');pids.add(meta['PID'])
            require(meta['AffinityMask']==4 and meta['PreviousAffinityMask']&4==4 and meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'Native affinity and clocks')
            capacity=max(c['Calls'] for c in cases);buffers=meta['OutputBuffers'];require(meta['OutputCapacity']==capacity and len(buffers)==5 and all(0<a<a+capacity*4<2**64 and a%4==0 for a in buffers) and all(a+capacity*4<=b for a,b in zip(sorted(buffers),sorted(buffers)[1:])),'Five actual disjoint complete buffers')
            require(meta['Host']==command[0] and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in ranges),'Actual native loop address')
            last=meta['StartQpc'];t={};epochs=[];schedule=groups(index,samples)
            for epoch in range(epoch_count):
                em=json_record(stream);epochs.append(em)
                require(em['Epoch']==epoch and em['LoadOrder']==load_order(index,epoch) and em['StartQpc']>=last,'Actual loading epoch/order/clocks')
                require(len(em['Modules'])==5 and len({m['Base'] for m in em['Modules']})==5,'Five actual loaded modules')
                for side,module in zip(SIDES,em['Modules']):
                    slot=load_order(index,epoch).index(SIDES.index(side))
                    require(module['Name']==side and module['Path']==str(fixed_path(recorded/'inputs',slot,side)) and module['Base']==PE.BASES[slot] and module['Export']-module['Base']==images[side]['RVA'],'Actual fixed timed export binding')
                last=em['StartQpc']
                for case,sample in schedule[epoch*samples_per_epoch*46:(epoch+1)*samples_per_epoch*46]:
                    ci,si,begin,finish,tc,pc,first_cpu,last_cpu=GROUP.unpack(stream.read(GROUP.size));require((ci,si)==(case,sample),'Exact case/sample sequence');require(last<=begin<finish and tc>=0 and pc>=0 and first_cpu==last_cpu==2,'Logical clocks and CPU');last=finish;cursor=begin;totals=[0]*5;gaps=0
                    for expected in chunks(index,case,sample,cases[case]['Calls']):
                        side,offset,count,slot,gap,duration=CHUNK.unpack(stream.read(CHUNK.size));require((side,offset,count,slot)==expected,'Exact mirrored chunk order/count/buffer');require(gap>=0 and duration>0,'Positive chunk and gap');cursor+=gap+duration;gaps+=gap;totals[side]+=duration;chunk_count+=1;chunk_ms.append(duration/meta['Frequency']*1000)
                    require(cursor==finish,'Exact group span and gaps');spans.append((finish-begin)/meta['Frequency']*1000);gap_ms.append(gaps/meta['Frequency']*1000)
                    for side in range(5):
                        count=cases[case]['Calls'];runs=struct.unpack('<I',stream.read(4))[0];require(0<runs<=count,'RLE run count');values=[struct.unpack('<iI',stream.read(8)) for _ in range(runs)]
                        require(sum(n for _,n in values)==count and all(n>0 and value==cases[case]['Expected'] for value,n in values) and all(a[0]!=b[0] for a,b in zip(values,values[1:])),'Every complete timed output');timed+=count;t[case,sample,side]=totals[side];logical.append(totals[side]/meta['Frequency']*1000)
                closed=json_record(stream);require(closed['Epoch']==epoch and closed['CompletedQpc']>=last and closed['UnloadedHandles']==[0]*5 and closed['ClrModuleHandles']==[0]*3,'Actual epoch unload and native-only state');last=closed['CompletedQpc'];em['closure']=closed
            require(stream.read(8)==b'FSCHEND!','Native footer');n,c,finish=struct.unpack('<IIq',stream.read(16));require((n,c)==(46*samples,46*samples*240) and finish>=last and not stream.read(1),'Complete logical/chunk records');times.append(t);epoch_metadata.append(epochs)
            if not smoke:layouts.extend(layout_failures(epochs,index))
    def summary(v):return dict(min=min(v),median=statistics.median(v),max=max(v))
    stats=dict(families={},qualification_failures=[dict(case='smoke',reason='Never eligible')],protection_failures=[],qualified=False) if smoke else analyze(times,min(logical))
    stats['qualification_failures'].extend(layouts);stats['qualified']=stats['qualified'] and not layouts
    for family in stats['families'].values():
        for row,c in zip(family['cases'],cases):row['name']=c['Name']
    return dict(kind=plan['kind'],policy=policy(),native=plan['prepared_receipt'],timed_outputs=timed,chunks=chunk_count,process_ids=sorted(pids),logical_service_ms=summary(logical),chunk_ms=summary(chunk_ms),gap_ms=summary(gap_ms),span_ms=summary(spans),process_metadata=metadata,epoch_metadata=epoch_metadata,load_balance_failures=layouts,**stats)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','verify-prepared','smoke','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==4,'prepare <before-cli> <reference-cli> <after-cli> <new-directory>');prepare(*paths)
    elif args.action in ['smoke','run']:require(len(paths)==2,'smoke/run <prepared-directory> <new-directory>');measure(*paths,smoke=args.action=='smoke')
    else:require(len(paths)==1,'verify/verify-prepared <directory>');print(json.dumps((verify if args.action=='verify' else verify_prepared)(paths[0]),ensure_ascii=False,indent=2))
