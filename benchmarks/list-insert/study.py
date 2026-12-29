"""Measure complete ordered insertion tasks against Rust with a simultaneous identical-DLL control."""
from pathlib import Path
from functools import cache
import argparse,datetime,gzip,hashlib,importlib.util,json,math,shutil,statistics,struct,subprocess,time

ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
SIDES=['sharpest_a','sharpest_b','rust']
NAMES=['scalar','scalar_grow','owned','owned_grow']
ORDERS=[[0,1,2],[2,1,0],[1,0,2],[2,0,1],[0,2,1],[1,2,0]]
GROUP=struct.Struct('<iiqqqqII');CHUNK=struct.Struct('<iiiiqq')
SOURCES=['benchmarks/list-insert/study.py','benchmarks/list-insert/timing-host.rs',
    'benchmarks/list-insert/test_study.py','benchmarks/list-insert/probe.py',
    'benchmarks/list-insert/codegen.py','benchmarks/list-insert/Kernels.sp','benchmarks/list-insert/main.rs',
    'benchmarks/named-arguments/probe.py','benchmarks/interface-borrows/timing/measure.py','eng/analyze-fastenshtein-costs.py']

def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module

PE=load('insert_timing_pe',ROOT/'benchmarks/interface-borrows/timing/measure.py')
ORACLE=load('insert_timing_oracle',HERE/'probe.py')
require,sha,read,save=PE.require,PE.sha,PE.read,PE.save

@cache
def cases():
    rows=[]
    shapes=[(0,0),(1,1),(16,0),(16,8),(16,16),(256,0),(256,128),(256,256)]
    for export,name in enumerate(NAMES):
        for n,index in shapes:
            calls=({0:262144,1:262144,16:262144,256:32768} if export<2 else {0:131072,1:131072,16:16384,256:2048})[n]
            rows.append(dict(Name=f'{name}={n},{index},7',Export=export,Width=n,Index=index,Seed=7,
                Calls=calls,Expected=ORACLE.expected(n,index,7),Group='core' if n>0 else 'control'))
    return rows

def bundle():return struct.pack('<i',32)+b''.join(struct.pack('<iiiiii',*[c[k] for k in ['Export','Width','Index','Seed','Calls','Expected']]) for c in cases())

def policy():
    return dict(format='LICH262A',primary='sharpest_b/Rust core',processes=7,samples=12,warmups=8,cases=32,chunks_per_side=32,
        family=35,aggregates=['all','core','control'],affinity_cpu=2,load_orders=[ORDERS[i%6] for i in range(7)],
        scheduling='Each case/sample uses 16 role permutations followed by their reverses, each role gets 32 equal chunks. Permutation=(sample+pair+case+process)%6. Fixed seeded case shuffle; rotating output slots.',
        statistic='Within-process median of twelve paired log ratios of summed chunk service times; geometric mean across seven processes. Each aggregate equally weights its own cases. Core includes all 28 initially nonempty insertion cases, including exact-capacity growth. Four initially empty cases remain controls.',
        uncertainty='Exact 1716 multinomial compositions with total weight 7^7; lower/upper each one-sided alpha=0.05/35 separately per comparison family. No joint coverage across families.',
        qualification='Identical sharpest_a/sharpest_b DLL bytes; all 32 cases and three aggregates b/a bounds inside [1/1.03,1.03], every logical service sample>=5ms. One formal batch, no filtering or resampling to pass. Smoke never qualifies.',
        criteria='Only after A/A qualification: primary b/Rust core upper<=1.10; report all case upper>1.25. All cases and controls remain reported regardless of qualification. No compiler candidate adoption in this protocol.',
        scope='Normal O2 three-int C ABI complete construct/insert/read-all/drop tasks, including output stores. Sum of chunk service intervals excludes gaps, loading, warmup, verification and serialization. No isolated long-window, RSS, GC or full-language acceptance claim.')

def groups(index,samples=12):
    state=(0x5EED7811+index)&0xffffffff;rows=[]
    for sample in range(samples):
        order=list(range(32))
        for i in range(31,0,-1):state=(1664525*state+1013904223)&0xffffffff;j=state%(i+1);order[i],order[j]=order[j],order[i]
        rows.extend((case,sample) for case in order)
    return rows

def chunks(index,case,sample):
    count=cases()[case]['Calls']//32;rotation=(sample+case+index)%3
    return [(side,(pair*2+turn)*count,count,(side+rotation)%3) for pair in range(16) for turn in range(2)
        for side in (ORDERS[(sample+pair+case+index)%6] if turn==0 else ORDERS[(sample+pair+case+index)%6][::-1])]

def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(v) for v in logs),'Seven finite independent process ratios')
    values=sorted((math.exp(sum(n*v for n,v in zip(parts,logs))/7),weight) for parts,weight in PE.REFERENCE.weights())
    def quantile(rank):
        seen=0
        for value,weight in values:
            seen+=weight
            if seen>rank:return value
        raise ValueError('Weighted bootstrap rank')
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(.05/35*7**7)),
        upper=quantile(math.ceil((1-.05/35)*7**7)-1),process_logs=logs)

def analyze(all_times,minimum):
    families={}
    for numerator,denominator in [(1,2),(0,2),(1,0)]:
        rows=[]
        for case,c in enumerate(cases()):
            logs=[statistics.median(math.log(times[case,s,numerator]/times[case,s,denominator]) for s in range(12)) for times in all_times]
            rows.append(dict(name=c['Name'],group=c['Group'],**bounds(logs)))
        aggregates={group:bounds([statistics.mean(rows[i]['process_logs'][p] for i,c in enumerate(cases()) if group=='all' or c['Group']==group) for p in range(7)]) for group in policy()['aggregates']}
        families[SIDES[numerator]+'/'+SIDES[denominator]]=dict(cases=rows,aggregates=aggregates)
    aa=families['sharpest_b/sharpest_a']
    failures=[dict(name=r['name'],lower=r['lower'],upper=r['upper']) for r in aa['cases']+[dict(name=n,**v) for n,v in aa['aggregates'].items()]
        if r['lower']<1/1.03 or r['upper']>1.03]
    if minimum<5:failures.append(dict(name='minimum_logical_service_ms',criterion='>=5',actual=minimum))
    main=families['sharpest_b/rust'];slow=[dict(name=r['name'],ratio=r['ratio'],upper=r['upper']) for r in main['cases'] if r['upper']>1.25]
    return dict(families=families,qualification_failures=failures,qualified=not failures,
        primary_core_passed=not failures and main['aggregates']['core']['upper']<=1.10,slow_cases=slow)

def inventory(folder):return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file() and p!=folder/'manifest.json'}
def sources():return {n:sha(ROOT/n) for n in SOURCES}

def measure(sharpest,rust,host,output,smoke=False):
    output.mkdir(exist_ok=False,parents=True);inputs=output/'inputs';inputs.mkdir()
    for name,p in zip(SIDES+['host'],[sharpest,sharpest,rust,host]):shutil.copy2(p,inputs/(name+('.exe' if name=='host' else '.dll')))
    (inputs/'inputs.bin').write_bytes(bundle());source=sources()
    for name in SOURCES:
        p=output/'source'/name;p.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(ROOT/name,p)
    plan=dict(mode='smoke' if smoke else 'formal',policy=policy(),cases=cases(),recorded_directory=str(output),source_sha256=source,
        input_sha256={p.name:sha(p) for p in inputs.iterdir()})
    save(output/'plan.json',plan);launches=[]
    for index in range(1 if smoke else 7):
        raw=output/f'{index}.bin';args=[inputs/'host.exe',*[inputs/(s+'.dll') for s in SIDES],inputs/'inputs.bin',index,raw,plan['mode']]
        started=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
        with (output/f'{index}.log').open('xb') as log:process=subprocess.Popen(list(map(str,args)),stdout=log,stderr=subprocess.STDOUT);code=process.wait()
        launch=dict(index=index,pid=process.pid,command=list(map(str,args)),exit_code=code,started_utc=started,
            completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick)
        save(output/f'{index}.launch.json',launch);launches.append(launch);require(code==0,'Actual native process failed; keep batch')
        with raw.open('rb') as src,gzip.open(raw.with_suffix('.bin.gz'),'wb',compresslevel=6) as target:shutil.copyfileobj(src,target)
        raw.unlink();print('Completed ordered-insertion process',index,process.pid,flush=True)
    require(sources()==source and all(sha(inputs/n)==v for n,v in plan['input_sha256'].items()),'Protocol and native inputs unchanged')
    save(output/'launches.json',dict(plan_sha256=sha(output/'plan.json'),launches=launches));save(output/'manifest.json',inventory(output))

def verify(output):
    require(inventory(output)==read(output/'manifest.json'),'Exact frozen timing inventory')
    plan=read(output/'plan.json');recorded=Path(plan['recorded_directory']);smoke=plan['mode']=='smoke'
    require(plan['mode'] in ['smoke','formal'] and plan['policy']==policy() and plan['cases']==cases(),'Fixed protocol and full-value oracle')
    require(plan['source_sha256']==sources() and all(sha(output/'source'/n)==d for n,d in plan['source_sha256'].items()),'Exact executable protocol sources')
    require(set(plan['input_sha256'])=={'sharpest_a.dll','sharpest_b.dll','rust.dll','host.exe','inputs.bin'},'Complete actual input set')
    for n,digest in plan['input_sha256'].items():require(sha(output/'inputs'/n)==digest,'Actual input identity '+n)
    require(plan['input_sha256']['sharpest_a.dll']==plan['input_sha256']['sharpest_b.dll'],'Byte-identical A/A control')
    require((output/'inputs/inputs.bin').read_bytes()==bundle(),'Independent complete binary input')
    launches=read(output/'launches.json');processes,samples,warmups=(1,1,1) if smoke else (7,12,8)
    require(launches['plan_sha256']==sha(output/'plan.json') and len(launches['launches'])==processes,'Exact actual launch inventory')
    images={s:PE.image(output/'inputs'/(s+'.dll')) for s in SIDES};host_ranges,_=PE.image(output/'inputs/host.exe')
    pids=set();metadata=[];timed=0;chunk_count=0;logical_ms=[];chunk_ms=[];span_ms=[];gap_ms=[];all_times=[];previous=None
    for index,launch in enumerate(launches['launches']):
        command=[str(recorded/'inputs/host.exe'),*[str(recorded/'inputs'/(s+'.dll')) for s in SIDES],str(recorded/'inputs/inputs.bin'),str(index),str(recorded/f'{index}.bin'),plan['mode']]
        require(launch==read(output/f'{index}.launch.json') and (launch['index'],launch['command'],launch['exit_code'])==(index,command,0),'Actual native command and status')
        start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
        require(start<end and launch['elapsed_seconds']>0 and (previous is None or previous<=start),'Sequential independent native processes');previous=end
        with gzip.open(output/f'{index}.bin.gz','rb') as stream:
            require(stream.read(8)==b'LICH262A','Native record magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Bounded metadata')
            meta=json.loads(stream.read(size));metadata.append(meta)
            require((meta['Carrier'],meta['Mode'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'])==('Native',plan['mode'],index,index%6,warmups,samples),'Actual native execution policy')
            require(meta['PID']==launch['pid'] and meta['PID'] not in pids and meta['TID']>0,'Actual unique process');pids.add(meta['PID'])
            created=meta['ProcessCreationFileTime']/10000000-11644473600
            require(start.timestamp()-.2<=created<=end.timestamp(),'Actual process creation time')
            require(meta['Frequency']>0 and meta['StartQpc']>0 and meta['ClrModuleHandles']==[0,0,0] and meta['AffinityMask']==4 and meta['PreviousAffinityMask']>0,'Native carrier, clocks and fixed CPU')
            require(meta['Host']==command[0] and meta['HostBase']>0 and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host_ranges),'Actual executable batch address')
            require(meta['ChunksPerSide']==32 and meta['OutputCapacity']==max(c['Calls'] for c in cases()) and len(meta['OutputBuffers'])==len(set(meta['OutputBuffers']))==3 and all(a>0 for a in meta['OutputBuffers']),'Actual rotating output buffers')
            require(len(meta['Modules'])==3 and len({m['Base'] for m in meta['Modules']})==3,'Three separately mapped modules')
            for side,module in zip(SIDES,meta['Modules']):
                require(module['Name']==side and module['Path']==str(recorded/'inputs'/(side+'.dll')) and module['Base']>0 and
                    [a-module['Base'] for a in module['Exports']]==[images[side][1][n] for n in NAMES],'Actual loaded exports '+side)
            last=meta['StartQpc'];times={}
            for case,sample in groups(index,samples):
                ci,si,begin,finish,tc,pc,first_cpu,last_cpu=GROUP.unpack(stream.read(GROUP.size))
                require((ci,si)==(case,sample) and last<=begin<finish and tc>=0 and pc>=0 and first_cpu==last_cpu==2,'Exact case/sample order and group clocks')
                totals=[0,0,0];cursor=begin;gaps=0
                for side,offset,count,slot in chunks(index,case,sample):
                    a,b,c,d,gap,duration=CHUNK.unpack(stream.read(CHUNK.size))
                    require((a,b,c,d)==(side,offset,count,slot) and gap>=0 and duration>0,'Exact mirrored chunk and clocks')
                    totals[side]+=duration;cursor+=gap+duration;gaps+=gap;chunk_count+=1;chunk_ms.append(duration/meta['Frequency']*1000)
                require(cursor==finish,'Exact whole-triplet span reconstruction');last=finish
                span_ms.append((finish-begin)/meta['Frequency']*1000);gap_ms.append(gaps/meta['Frequency']*1000)
                for side in range(3):
                    count=cases()[case]['Calls'];n=struct.unpack('<I',stream.read(4))[0];require(0<n<=count,'RLE run count')
                    values=[struct.unpack('<iI',stream.read(8)) for _ in range(n)]
                    require(sum(n for _,n in values)==count and all(n>0 and v==cases()[case]['Expected'] for v,n in values) and all(a[0]!=b[0] for a,b in zip(values,values[1:])),'Every losslessly recorded full timed return')
                    timed+=count;times[case,sample,side]=totals[side];logical_ms.append(totals[side]/meta['Frequency']*1000)
            require(stream.read(8)==b'LICHEND!','Native record footer');n,c,finish=struct.unpack('<IIq',stream.read(16))
            require((n,c)==(32*samples,32*samples*96) and finish>=last and not stream.read(1),'Complete group/chunk inventory');all_times.append(times)
    def summary(values):return dict(min=min(values),median=statistics.median(values),max=max(values))
    stats=dict(families={},qualified=False,primary_core_passed=False,qualification_failures=[dict(name='smoke',criterion='Never eligible')],slow_cases=[]) if smoke else analyze(all_times,min(logical_ms))
    return dict(mode=plan['mode'],timed_outputs=timed,chunks=chunk_count,process_ids=sorted(pids),logical_service_ms=summary(logical_ms),chunk_ms=summary(chunk_ms),
        triplet_span_ms=summary(span_ms),intervening_gap_ms=summary(gap_ms),policy=policy(),process_metadata=metadata,**stats)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['smoke','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action in ['smoke','run']:require(len(paths)==4,'smoke/run <sharpest.dll> <rust.dll> <host.exe> <new-directory>');measure(*paths,smoke=args.action=='smoke')
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
