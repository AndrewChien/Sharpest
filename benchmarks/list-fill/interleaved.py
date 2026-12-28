"""Fixed 32-chunk mirrored fill measurement; historical long-window evidence stays separate."""
from pathlib import Path
import argparse,datetime,gzip,hashlib,json,math,shutil,statistics,struct,subprocess,time
import timing as BASE
require,sha,read,save=BASE.require,BASE.sha,BASE.read,BASE.save
ROOT=BASE.ROOT;HERE=Path(__file__).resolve().parent
GROUP=struct.Struct('<iiqqqqII');CHUNK=struct.Struct('<iiiiqq')
SOURCES=['benchmarks/list-fill/interleaved.py','benchmarks/list-fill/interleaved-host.rs','benchmarks/list-fill/test_interleaved.py',
    'benchmarks/list-fill/timing.py','benchmarks/list-fill/probe.py','benchmarks/named-arguments/probe.py',
    'benchmarks/interface-borrows/timing/measure.py','eng/analyze-fastenshtein-costs.py']

def inventory(folder):return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file() and p!=folder/'manifest.json'}
def source_hashes():return {name:sha(ROOT/name) for name in SOURCES}
def digest(value):return hashlib.sha256(json.dumps(value,sort_keys=True,separators=(',',':')).encode()).hexdigest()

def policy():
    return dict(BASE.policy(),format='LFCH237A',chunks_per_side=32,
        statistic='Within-process median of twelve paired log ratios of summed 32-chunk service times; geometric mean across seven processes. Aggregates equally weight their own cases. All six initial permutations occur 32 times per case across twelve logical samples.',
        scheduling='Each logical case/sample splits unchanged Calls into 32 equal slices. Sixteen pairs each run a role permutation then its reverse; permutation=(sample+pair+case+process)%6. Every chunk, gap and complete output is retained.',
        buffers='Three max(Calls) int32 buffers; role maps to slot=(side+sample+case+process)%3. Every prefix is poisoned with bitwise-not(Expected) before its logical sample. Each role uses every physical buffer four times across twelve samples.',
        clock='Primary logical duration sums all 32 positive QPC service intervals per role. No timer subtraction or sample filtering. Whole-triplet QPC and coarse thread/process CPU are diagnostic; intervening gaps and deferred verification/serialization are excluded from primary service time.',
        qualification='One pre-change A/A batch with byte-identical before/after inputs, all 32 cases and 3 aggregates after/before CI inside [1/1.03,1.03], every logical role sample >=5ms. Failed qualification blocks candidate implementation, timing and adoption. No resampling to pass. Smoke is never eligible.',
        criteria='After qualification, one candidate batch after full language/value/resource gate. All after/before case/aggregate upper<=1.03; target upper<1; after/Rust all upper<=1.10; report every case upper>1.25. Every logical role sample >=5ms. Fixed call budgets and uncertainty unchanged.',
        scope='Same four complete fill/fold/drop C ABI tasks and 32 inputs as historical protocol. Fixed interleaving and rotating output buffers are a distinct execution regime; service sums do not claim isolated long-window or whole-triplet wall throughput. No RSS, GC or build-time acceptance claim.')

def groups(index,samples=12):
    sequence=BASE.sequence(index)
    return [(case,sample) for case,sample,side in sequence if side==0 and sample<samples]

def chunks(index,case,sample):
    count=BASE.cases()[case]['Calls']//32;rotation=(sample+case+index)%3
    return [(side,(pair*2+turn)*count,count,(side+rotation)%3) for pair in range(16) for turn in range(2)
        for side in (BASE.ORDERS[(sample+pair+case+index)%6] if turn==0 else BASE.ORDERS[(sample+pair+case+index)%6][::-1])]

def analyze(all_times,minimum,kind):
    families={};failures=[];qualification=[]
    for numerator,denominator in [('after','rust'),('after','before'),('before','rust')]:
        a,b=BASE.SIDES.index(numerator),BASE.SIDES.index(denominator);rows=[]
        for case,c in enumerate(BASE.cases()):
            logs=[statistics.median(math.log(times[case,s,a]/times[case,s,b]) for s in range(12)) for times in all_times]
            rows.append(dict(name=c['Name'],group=c['Group'],**BASE.bounds(logs)))
        aggregates={group:BASE.bounds([statistics.mean(rows[i]['process_logs'][p] for i,c in enumerate(BASE.cases()) if group=='all' or c['Group']==group) for p in range(7)]) for group in policy()['aggregates']}
        key=numerator+'/'+denominator;families[key]=dict(cases=rows,aggregates=aggregates)
        members=rows+[dict(name=name,**v) for name,v in aggregates.items()]
        if kind=='qualification' and key=='after/before':
            qualification.extend(dict(name=r['name'],lower=r['lower'],upper=r['upper']) for r in members if r['lower']<1/1.03 or r['upper']>1.03)
        if kind=='candidate' and numerator=='after':
            for row in members:
                limit=1.10 if denominator=='rust' and row['name']=='all' else (1.25 if denominator=='rust' else 1.03)
                if row['upper']>limit:failures.append(dict(comparison=key,name=row['name'],criterion=f'upper<={limit}',actual=row['upper']))
            if denominator=='before' and aggregates['target']['upper']>=1:failures.append(dict(comparison=key,name='target',criterion='upper<1',actual=aggregates['target']['upper']))
    if minimum<5:(qualification if kind=='qualification' else failures).append(dict(name='minimum_logical_service_ms',actual=minimum,criterion='>=5'))
    return dict(families=families,qualification_failures=qualification,acceptance_failures=failures)

def eligible(report):return report['kind']=='qualification' and report['qualification_batch'] and not report['qualification_failures']

def measure(before,after,rust,host,output,kind,qualification=None):
    source=source_hashes();output.mkdir(parents=True,exist_ok=False);inputs=output/'inputs';inputs.mkdir()
    for side,path in zip(BASE.SIDES+['host'],[before,after,rust,host]):shutil.copyfile(path,inputs/(side+('.exe' if side=='host' else '.dll')))
    (inputs/'inputs.bin').write_bytes(BASE.bundle())
    for name in SOURCES:
        target=output/'source'/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(ROOT/name,target)
    plan=dict(kind=kind,policy=policy(),cases=BASE.cases(),source_sha256=source,recorded_directory=str(output),input_sha256={p.name:sha(p) for p in inputs.iterdir()})
    if qualification is not None:
        report=verify(qualification);require(eligible(report),'Passing independent qualification before candidate output')
        shutil.copytree(qualification,output/'qualification');plan['qualification_report_sha256']=digest(report)
    require((sha(inputs/'before.dll')==sha(inputs/'after.dll'))==(kind!='candidate'),'Exact A/A or changed candidate identity')
    save(output/'plan.json',plan);launches=[];smoke=kind=='smoke'
    for index in range(1 if smoke else 7):
        raw=output/f'{index}.bin';args=[inputs/'host.exe',*[inputs/(s+'.dll') for s in BASE.SIDES],inputs/'inputs.bin',index,raw,'smoke' if smoke else 'formal']
        started=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
        with (output/f'{index}.log').open('xb') as log:process=subprocess.Popen(list(map(str,args)),cwd=ROOT,stdout=log,stderr=subprocess.STDOUT);code=process.wait()
        launches.append(dict(index=index,pid=process.pid,command=list(map(str,args)),exit_code=code,started_utc=started,completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick))
        require(code==0,'Native process failed; preserve batch')
        with raw.open('rb') as src,gzip.open(raw.with_suffix('.bin.gz'),'wb',compresslevel=6) as target:shutil.copyfileobj(src,target)
        raw.unlink();print('Completed interleaved fill process',index,process.pid,flush=True)
    require(source_hashes()==source and all(sha(inputs/n)==d for n,d in plan['input_sha256'].items()),'Frozen sources and actual inputs unchanged')
    save(output/'launches.json',dict(plan_sha256=sha(output/'plan.json'),launches=launches));save(output/'manifest.json',inventory(output))

def verify(output):
    require(inventory(output)==read(output/'manifest.json'),'Exact interleaved inventory')
    plan,launches=read(output/'plan.json'),read(output/'launches.json');recorded=Path(plan['recorded_directory']);kind=plan['kind']
    require(kind in ['smoke','qualification','candidate'] and plan['policy']==policy() and plan['cases']==BASE.cases(),'Fixed policy and complete oracle')
    require(plan['source_sha256']==source_hashes() and all(sha(output/'source'/n)==d for n,d in plan['source_sha256'].items()),'Exact executable protocol sources')
    smoke=kind=='smoke';processes,samples,warmups=(1,1,1) if smoke else (7,12,8)
    require(set(plan['input_sha256'])=={'before.dll','after.dll','rust.dll','host.exe','inputs.bin'},'Exact timing inputs')
    for name,value in plan['input_sha256'].items():require(sha(output/'inputs'/name)==value,'Actual input SHA '+name)
    require((output/'inputs/inputs.bin').read_bytes()==BASE.bundle(),'Independent complete binary input')
    aa=plan['input_sha256']['before.dll']==plan['input_sha256']['after.dll'];require(aa==(kind!='candidate'),'A/A or candidate identity')
    if kind=='candidate':
        q=verify(output/'qualification');require(eligible(q) and digest(q)==plan['qualification_report_sha256'],'Passing frozen qualification')
        previous=read(output/'qualification/plan.json')
        for name in ['before.dll','rust.dll','host.exe']:require(plan['input_sha256'][name]==previous['input_sha256'][name],'Exact qualified baseline/Rust/host')
        require(read(output/'qualification/launches.json')['launches'][-1]['completed_utc']<launches['launches'][0]['started_utc'],'Qualification preceded candidate')
    require(launches['plan_sha256']==sha(output/'plan.json') and len(launches['launches'])==processes,'Complete actual launches')
    images={s:BASE.PE.image(output/'inputs'/(s+'.dll')) for s in BASE.SIDES};host_ranges,_=BASE.PE.image(output/'inputs/host.exe')
    pids=set();timed=0;chunk_count=0;logical_ms=[];chunk_ms=[];span_ms=[];gap_ms=[];all_times=[];metadata=[];previous=None
    for index,launch in enumerate(launches['launches']):
        command=[str(recorded/'inputs/host.exe'),*[str(recorded/'inputs'/(s+'.dll')) for s in BASE.SIDES],str(recorded/'inputs/inputs.bin'),str(index),str(recorded/f'{index}.bin'),'smoke' if smoke else 'formal']
        require((launch['index'],launch['command'],launch['exit_code'])==(index,command,0),'Actual native invocation')
        start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']);require(start<end and launch['elapsed_seconds']>0 and (previous is None or previous<=start),'Sequential independent processes');previous=end
        with gzip.open(output/f'{index}.bin.gz','rb') as stream:
            require(stream.read(8)==b'LFCH237A','Interleaved native magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata length');meta=json.loads(stream.read(size));metadata.append(meta)
            require((meta['Carrier'],meta['Mode'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'],meta['ChunksPerSide'])==('Native','smoke' if smoke else 'formal',index,index%6,warmups,samples,32),'Native process policy')
            require(meta['PID']==launch['pid'] and meta['PID'] not in pids and meta['TID']>0,'Unique actual process');pids.add(meta['PID'])
            created=meta['ProcessCreationFileTime']/10000000-11644473600;require(start.timestamp()-.2<=created<=end.timestamp(),'Actual process creation')
            require(meta['AffinityMask']==4 and meta['PreviousAffinityMask']&4==4 and meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'Affinity native carrier and QPC')
            capacity=max(c['Calls'] for c in BASE.cases());buffers=meta['OutputBuffers']
            require(meta['OutputCapacity']==capacity and len(buffers)==3 and all(0<a<a+capacity*4<2**64 and a%4==0 for a in buffers) and all(a+capacity*4<=b for a,b in zip(sorted(buffers),sorted(buffers)[1:])),'Actual disjoint complete output buffers')
            require(meta['Host']==command[0] and meta['HostBase']>0 and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host_ranges),'Actual native batch address')
            require(len(meta['Modules'])==3 and len({m['Base'] for m in meta['Modules']})==3,'Three loaded modules')
            for side,module in zip(BASE.SIDES,meta['Modules']):require(module['Name']==side and module['Path']==str(recorded/'inputs'/(side+'.dll')) and module['Base']>0 and [p-module['Base'] for p in module['Exports']]==[images[side][1][n] for n in BASE.NAMES],'Actual export addresses')
            last=meta['StartQpc'];times={}
            for case,sample in groups(index,samples):
                ci,si,begin,finish,tc,pc,first_cpu,last_cpu=GROUP.unpack(stream.read(GROUP.size));require((ci,si)==(case,sample),'Exact case/sample sequence')
                require(last<=begin<finish and tc>=0 and pc>=0 and first_cpu==last_cpu==2,'Logical clocks and CPU');last=finish;cursor=begin;totals=[0,0,0];gaps=0
                for expected in chunks(index,case,sample):
                    side,offset,count,slot,gap,duration=CHUNK.unpack(stream.read(CHUNK.size));require((side,offset,count,slot)==expected,'Exact mirrored chunk order/count/buffer')
                    require(gap>=0 and duration>0,'Every positive QPC chunk and gap');cursor+=gap+duration;gaps+=gap;totals[side]+=duration;chunk_count+=1;chunk_ms.append(duration/meta['Frequency']*1000)
                require(cursor==finish,'Exact logical span and all gaps');span_ms.append((finish-begin)/meta['Frequency']*1000);gap_ms.append(gaps/meta['Frequency']*1000)
                for side in range(3):
                    count=BASE.cases()[case]['Calls'];runs=struct.unpack('<I',stream.read(4))[0];require(0<runs<=count,'RLE run count');values=[struct.unpack('<iI',stream.read(8)) for _ in range(runs)]
                    require(sum(n for _,n in values)==count and all(n>0 and v==BASE.cases()[case]['Expected'] for v,n in values) and all(a[0]!=b[0] for a,b in zip(values,values[1:])),'Every losslessly recorded timed output')
                    timed+=count;times[case,sample,side]=totals[side];logical_ms.append(totals[side]/meta['Frequency']*1000)
            require(stream.read(8)==b'LFCHEND!','Native footer');n,c,finish=struct.unpack('<IIq',stream.read(16));require((n,c)==(32*samples,32*samples*96) and finish>=last and not stream.read(1),'Complete logical/chunk inventory');all_times.append(times)
    def summary(values):return dict(min=min(values),median=statistics.median(values),max=max(values))
    stats=dict(families={},qualification_failures=[dict(name='smoke',criterion='Never eligible')],acceptance_failures=[]) if smoke else analyze(all_times,min(logical_ms),kind)
    return dict(kind=kind,qualification_batch=kind=='qualification',timed_outputs=timed,chunks=chunk_count,process_ids=sorted(pids),logical_service_ms=summary(logical_ms),chunk_ms=summary(chunk_ms),triplet_span_ms=summary(span_ms),intervening_gap_ms=summary(gap_ms),policy=policy(),process_metadata=metadata,**stats)

def candidate(qualification,after,output):
    report=verify(qualification);require(eligible(report),'Passing independent qualification required before candidate output')
    inputs=qualification/'inputs';require(sha(after)!=sha(inputs/'before.dll'),'A changed candidate required')
    measure(inputs/'before.dll',after,inputs/'rust.dll',inputs/'host.exe',output,'candidate',qualification)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['smoke','qualify','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action in ['smoke','qualify']:
        require(len(paths)==4,'smoke/qualify <baseline.dll> <rust.dll> <host.exe> <new-directory>');before,rust,host,output=paths;measure(before,before,rust,host,output,'smoke' if args.action=='smoke' else 'qualification')
    elif args.action=='run':require(len(paths)==3,'run <passing-qualification> <candidate.dll> <new-directory>');candidate(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
