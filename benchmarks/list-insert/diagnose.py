"""Diagnose identical insertion DLLs with crossed window, endpoint and role controls; never accepts performance."""
from pathlib import Path
import argparse,datetime,gzip,json,math,shutil,statistics,struct,subprocess,time
import study

ROOT=study.ROOT
require,sha,read,save=study.require,study.sha,study.read,study.save
NAMES=['owned_grow','owned','scalar_grow']
GROUP=study.GROUP;CHUNK=struct.Struct('<iiiiiqq')
SOURCES=study.SOURCES+['benchmarks/list-insert/diagnose.py','benchmarks/list-insert/diagnostic-host.rs','benchmarks/list-insert/test_diagnose.py']

def cases():
    return [dict(Name=name,Export=i,Width=1,Index=1,Seed=7,Calls=131072,Expected=study.ORACLE.expected(1,1,7)) for i,name in enumerate(NAMES)]

def cells():
    return [dict(Name=f'{name}/{parts}/{endpoint}',Case=i,Parts=parts,Endpoint=endpoint) for i,name in enumerate(NAMES) for parts in [1,32] for endpoint in ['same','distinct']]

def policy():
    return dict(format='LIDA263A',processes=6,samples=12,warmups=4,cases=cases(),cells=cells(),affinity_cpu=2,
        schedule='Four complete outputs per cell/sample, ABBA or BAAB. One whole window or 32 interleaved parts per output. Mapping swaps every two samples; order alternates; four output buffers rotate. Both maps are loaded in alternating process order. Same-endpoint roles alias one module; distinct roles cross module labels.',
        statistic='Per process median of 12 paired log role-B/A ratios; geometric mean of all six processes. Also retain physical module-B/A (distinct only), outside/inside positions, every sample, span and CPU counters. Descriptive fixed diagnostic; no confidence or causal attribution.',
        scope='Only owned_grow(1,1,7), owned(1,1,7), scalar_grow(1,1,7). Development checks are never eligible; one diagnostic batch, no filtering or resampling to pass. No Rust comparison, compiler candidate or performance acceptance; never requalifies prior batches.')

def bundle():return struct.pack('<i',3)+b''.join(struct.pack('<iiiiii',*[c[k] for k in ['Export','Width','Index','Seed','Calls','Expected']]) for c in cases())

def groups(process,samples):
    state=(0x5EED2631+process)&0xffffffff
    for sample in range(samples):
        order=list(range(12))
        for i in range(11,0,-1):state=(1664525*state+1013904223)&0xffffffff;j=state%(i+1);order[i],order[j]=order[j],order[i]
        yield from ((cell,sample) for cell in order)

def chunks(process,cell,sample):
    config=cells()[cell];count=131072//config['Parts'];mapping=(sample//2+cell+process)%2;reverse=(sample+cell+process)%2
    for part in range(config['Parts']):
        for position,role in enumerate([reverse,1-reverse,1-reverse,reverse]):
            module=(role+mapping)%2 if config['Endpoint']=='distinct' else mapping
            yield position,role,module,part*count,count

def sources():return {n:sha(ROOT/n) for n in SOURCES}
def inventory(folder):return study.inventory(folder)

def measure(dll,host,output,check):
    output.mkdir(parents=True,exist_ok=False);inputs=output/'inputs';inputs.mkdir()
    for name,p in [('a.dll',dll),('b.dll',dll),('host.exe',host)]:shutil.copy2(p,inputs/name)
    (inputs/'inputs.bin').write_bytes(bundle());source=sources()
    for name in SOURCES:
        p=output/'source'/name;p.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(ROOT/name,p)
    mode='check' if check else 'diagnostic'
    plan=dict(mode=mode,policy=policy(),recorded_directory=str(output),source_sha256=source,input_sha256={p.name:sha(p) for p in inputs.iterdir()})
    save(output/'plan.json',plan);launches=[]
    for process in range(1 if check else 6):
        raw=output/f'{process}.bin';args=[inputs/'host.exe',inputs/'a.dll',inputs/'b.dll',inputs/'inputs.bin',process,raw,mode]
        start=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
        with (output/f'{process}.log').open('xb') as log:
            child=subprocess.Popen(list(map(str,args)),stdout=log,stderr=subprocess.STDOUT);code=child.wait()
        launch=dict(index=process,pid=child.pid,command=list(map(str,args)),exit_code=code,started_utc=start,
            completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick)
        save(output/f'{process}.launch.json',launch);launches.append(launch);require(code==0,'Actual diagnostic failed; preserve batch')
        with raw.open('rb') as src,gzip.open(raw.with_suffix('.bin.gz'),'wb') as target:shutil.copyfileobj(src,target)
        raw.unlink();print('Completed insertion diagnostic',process,child.pid,flush=True)
    require(sources()==source and all(sha(inputs/n)==d for n,d in plan['input_sha256'].items()),'Frozen diagnostic inputs unchanged')
    save(output/'launches.json',dict(plan_sha256=sha(output/'plan.json'),launches=launches));save(output/'manifest.json',inventory(output))

def summarize(processes):
    rows=[]
    for cell,c in enumerate(cells()):
        entries=[]
        for process,(_,samples) in enumerate(processes):
            selected=[r for r in samples if r['cell']==cell]
            role=statistics.median(r['role_log'] for r in selected)
            physical=statistics.median(r['physical_log'] for r in selected) if c['Endpoint']=='distinct' else None
            entries.append(dict(process=process,role_b_over_a=math.exp(role),physical_b_over_a=math.exp(physical) if physical is not None else None,
                outside_over_inside=math.exp(statistics.median(r['position_log'] for r in selected)),samples=selected))
        rows.append(dict(**c,role_b_over_a=math.exp(statistics.mean(math.log(r['role_b_over_a']) for r in entries)),
            physical_b_over_a=math.exp(statistics.mean(math.log(r['physical_b_over_a']) for r in entries)) if c['Endpoint']=='distinct' else None,
            outside_over_inside=math.exp(statistics.mean(math.log(r['outside_over_inside']) for r in entries)),processes=entries))
    return rows

def verify(output):
    require(inventory(output)==read(output/'manifest.json'),'Exact diagnostic inventory')
    plan=read(output/'plan.json');recorded=Path(plan['recorded_directory']);mode=plan['mode'];check=mode=='check'
    require(mode in ['check','diagnostic'] and plan['policy']==policy(),'Fixed diagnostic protocol')
    require(plan['source_sha256']==sources() and all(sha(output/'source'/n)==d for n,d in plan['source_sha256'].items()),'Actual executable protocol sources')
    require(set(plan['input_sha256'])=={'a.dll','b.dll','host.exe','inputs.bin'},'Complete diagnostic input set')
    for n,d in plan['input_sha256'].items():require(sha(output/'inputs'/n)==d,'Actual diagnostic input '+n)
    require(plan['input_sha256']['a.dll']==plan['input_sha256']['b.dll'] and (output/'inputs/inputs.bin').read_bytes()==bundle(),'Identical images and independent oracle')
    images=[study.PE.image(output/'inputs'/n) for n in ['a.dll','b.dll']];host_ranges,_=study.PE.image(output/'inputs/host.exe')
    launch=read(output/'launches.json');count,samples=(1,1) if check else (6,12)
    require(launch['plan_sha256']==sha(output/'plan.json') and len(launch['launches'])==count,'Complete process launch inventory')
    pids=set();processes=[];timed=0;pieces=0;logical=[];durations=[];previous=None
    for process,entry in enumerate(launch['launches']):
        command=[str(recorded/'inputs'/n) for n in ['host.exe','a.dll','b.dll','inputs.bin']]+[str(process),str(recorded/f'{process}.bin'),mode]
        require(entry==read(output/f'{process}.launch.json') and (entry['index'],entry['command'],entry['exit_code'])==(process,command,0),'Actual diagnostic command and status')
        start,end=(datetime.datetime.fromisoformat(entry[n]) for n in ['started_utc','completed_utc'])
        require(start<end and entry['elapsed_seconds']>0 and (previous is None or previous<=start),'Sequential diagnostic process windows');previous=end
        with gzip.open(output/f'{process}.bin.gz','rb') as stream:
            require(stream.read(8)==b'LIDA263A','Diagnostic magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Bounded metadata')
            meta=json.loads(stream.read(size));require((meta['Mode'],meta['ProcessIndex'],meta['PID'],meta['Samples'],meta['Warmups'])==(mode,process,entry['pid'],samples,4),'Actual diagnostic identity')
            require(meta['PID'] not in pids and meta['TID']>0,'Independent diagnostic processes');pids.add(meta['PID'])
            created=meta['ProcessCreationFileTime']/10000000-11644473600
            require(start.timestamp()-.2<=created<=end.timestamp() and meta['Frequency']>0 and meta['StartQpc']>0 and meta['ClrModuleHandles']==[0,0,0] and meta['PreviousAffinityMask']>0,'Actual native carrier and creation time')
            require(meta['Host']==command[0] and meta['HostBase']>0 and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host_ranges),'Actual diagnostic loop address')
            require(meta['OutputCapacity']==131072 and len(meta['OutputBuffers'])==len(set(meta['OutputBuffers']))==4 and all(v>0 for v in meta['OutputBuffers']),'Four independent output buffers')
            require(len(meta['Modules'])==2 and len({m['Base'] for m in meta['Modules']})==2,'Two actual DLL mappings')
            for side,module in enumerate(meta['Modules']):
                require(module['Base']>0 and module['Path']==str(recorded/'inputs'/['a.dll','b.dll'][side]) and [a-module['Base'] for a in module['Exports']]==[images[side][1][n] for n in NAMES],'Actual mapped diagnostic exports')
            last=meta['StartQpc'];rows=[];actual_chunks=0
            for cell,sample in groups(process,samples):
                ci,si,begin,finish,tc,pc,first_cpu,last_cpu=GROUP.unpack(stream.read(GROUP.size))
                require((ci,si)==(cell,sample) and last<=begin<finish and tc>=0 and pc>=0 and first_cpu==last_cpu==2,'Exact cell order and group clocks')
                totals=[0]*4;cursor=begin;module_ticks=[0,0]
                for expected in chunks(process,cell,sample):
                    *actual,gap,duration=CHUNK.unpack(stream.read(CHUNK.size))
                    require(tuple(actual)==expected and gap>=0 and duration>0,'Exact crossed diagnostic chunks and clocks')
                    position,role,module,offset,n=actual;totals[position]+=duration;module_ticks[module]+=duration;cursor+=gap+duration;pieces+=1;actual_chunks+=1;durations.append(duration/meta['Frequency']*1000)
                require(cursor==finish,'Complete group reconstruction');last=finish
                for position in range(4):
                    n=struct.unpack('<I',stream.read(4))[0];require(0<n<=131072,'Bounded diagnostic RLE')
                    runs=[struct.unpack('<iI',stream.read(8)) for _ in range(n)]
                    require(sum(n for _,n in runs)==131072 and all(n>0 and v==cases()[cell//4]['Expected'] for v,n in runs) and all(a[0]!=b[0] for a,b in zip(runs,runs[1:])),'Every complete timed return')
                    timed+=131072;logical.append(totals[position]/meta['Frequency']*1000)
                reverse=(sample+cell+process)%2
                outside=totals[0]+totals[3];inside=totals[1]+totals[2]
                a,b=(outside,inside) if reverse==0 else (inside,outside)
                rows.append(dict(cell=cell,sample=sample,role_log=math.log(b/a),physical_log=math.log(module_ticks[1]/module_ticks[0]) if cells()[cell]['Endpoint']=='distinct' else None,
                    position_log=math.log(outside/inside),service_ms=[v/meta['Frequency']*1000 for v in totals],span_ms=(finish-begin)/meta['Frequency']*1000,
                    thread_cpu_100ns=tc,process_cpu_100ns=pc))
            require(stream.read(8)==b'LIDAEND!','Diagnostic footer');n,c,finish=struct.unpack('<IIq',stream.read(16))
            require(n==12*samples and c==actual_chunks and last<=finish<=meta['StartQpc']+math.ceil(entry['elapsed_seconds']*meta['Frequency'])+1 and not stream.read(1),'Complete diagnostic record');processes.append((meta,rows))
    def summary(values):return dict(min=min(values),median=statistics.median(values),max=max(values))
    return dict(mode=mode,performance_accepted=False,requalifies_prior_batch=False,timed_outputs=timed,chunks=pieces,logical_service_ms=summary(logical),chunk_ms=summary(durations),
        metadata=[m for m,_ in processes],cells=summarize(processes),scope=policy()['scope'])

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['check','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='verify':require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
    else:require(len(paths)==3,'check/run <sharpest.dll> <host.exe> <new-directory>');measure(*paths,check=args.action=='check')
