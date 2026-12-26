"""Pair before/after/Rust moved-handle and readonly-control exports in seven native processes."""
from pathlib import Path
from functools import cache
import argparse,datetime,gzip,hashlib,importlib.util,json,math,shutil,statistics,struct,subprocess,sys,time
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[2]
ROW=struct.Struct('<iiiiqqqqII')
SIDES=['before','after','rust']
ORDERS=[[0,1,2],[2,1,0],[1,0,2],[2,0,1],[0,2,1],[1,2,0]]


def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module


PE=load('native_image_and_bootstrap',ROOT/'benchmarks/interface-borrows/timing/measure.py')


def require(ok,message):
    if not ok:raise ValueError(message)


def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))


def save(path,value):
    with path.open('x',encoding='utf-8') as output:json.dump(value,output,ensure_ascii=False,indent=2);output.write('\n')


@cache
def cases():
    oracle=load('moved_handle_oracle',ROOT/'benchmarks/moved-handle-clearing/verify.py')
    rows=[]
    for export,name in enumerate(['array_swap','list_swap','array_control','list_control']):
        for count in [0,1,2,17,257,4096,65536]:
            for seed in [7,-2147483648]:
                rows.append(dict(Name=f'{name}={count},seed={seed}',Export=export,First=count,Seed=seed,
                    Calls=max(8,min(8192,131072//max(1,count))),Expected=oracle.oracle(count,seed),
                    Group='empty' if count==0 else 'target' if export<2 else 'control'))
    require(len(rows)==56,'Declared complete timing matrix');return rows


def bundle():
    return struct.pack('<i',56)+b''.join(struct.pack('<iiiii',c['Export'],c['First'],c['Seed'],c['Calls'],c['Expected']) for c in cases())


def policy():
    return dict(primary='after/Rust',processes=7,samples=12,warmups=8,cases=56,family=59,
        aggregates=['target','empty','control'],load_orders=[ORDERS[i%6] for i in range(7)],
        statistic='Median of 12 paired sample log ratios per process/case; geometric mean across seven independent processes. Aggregates equally weight their cases within each process.',
        uncertainty='Exact 1716 multinomial bootstrap compositions, total weight 7^7; one-sided lower and upper alpha=0.05/59 separately for 56 cases and three aggregates per comparison. No joint coverage claim across comparisons.',
        criteria='Report every after/Rust case/aggregate against upper<=1.10. Candidate adoption requires after/before each case/aggregate upper<=1.03 and target aggregate upper<1. Preserve all remaining Rust failures separately; one batch, no resampling to pass.',
        scope='Native two-buffer array/List replacement or readonly control; allocate and initialize buffers, run the declared rounds, fold every final element, free both buffers and store every output. Excludes startup, loading, input decoding, warmup, verification and serialization. Request accounting, process memory, GC, compilation speed and full-language acceptance are separate.')


def sequence(index):
    state=(0x5EED7811+index)&0xffffffff
    def shuffled(count):
        nonlocal state
        values=list(range(count))
        for i in range(count-1,0,-1):state=(1664525*state+1013904223)&0xffffffff;j=state%(i+1);values[i],values[j]=values[j],values[i]
        return values
    return [(case,sample,side) for sample in range(12) for case in shuffled(56) for side in shuffled(3)]


def run(before,after,rust,host,output):
    output.mkdir(parents=True,exist_ok=False);inputs=output/'inputs';inputs.mkdir()
    for side,path in zip(SIDES+['host'],[before,after,rust,host]):shutil.copyfile(path,inputs/(side+('.exe' if side=='host' else '.dll')))
    (inputs/'inputs.bin').write_bytes(bundle())
    plan=dict(policy=policy(),cases=cases(),recorded_directory=str(output),input_sha256={p.name:sha(p) for p in inputs.iterdir()})
    save(output/'plan.json',plan);launches=[]
    for index in range(7):
        raw=output/f'{index}.bin';args=[inputs/'host.exe',*[inputs/(s+'.dll') for s in SIDES],inputs/'inputs.bin',index,index%6,raw]
        started=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
        with (output/f'{index}.log').open('xb') as log:process=subprocess.Popen(list(map(str,args)),cwd=ROOT,stdout=log,stderr=subprocess.STDOUT);code=process.wait()
        launches.append(dict(index=index,pid=process.pid,command=list(map(str,args)),exit_code=code,started_utc=started,
                             completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick))
        require(code==0,'Native process failed; preserve batch')
        with raw.open('rb') as source,gzip.open(raw.with_suffix('.bin.gz'),'wb',compresslevel=6) as target:shutil.copyfileobj(source,target)
        raw.unlink();print('Completed native process',index,process.pid,flush=True)
    require(all(sha(inputs/n)==d for n,d in plan['input_sha256'].items()),'Actual measurement inputs unchanged')
    save(output/'launches.json',dict(plan_sha256=sha(output/'plan.json'),launches=launches))


def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(v) for v in logs),'Seven finite process ratios')
    values=sorted((math.exp(sum(n*v for n,v in zip(parts,logs))/7),weight) for parts,weight in PE.REFERENCE.weights())
    def quantile(rank):
        seen=0
        for value,weight in values:
            seen+=weight
            if seen>rank:return value
        raise ValueError('Bootstrap weighted rank')
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(.05/59*7**7)),
                upper=quantile(math.ceil((1-.05/59)*7**7)-1),process_logs=logs)


def verify(output):
    plan,launches=read(output/'plan.json'),read(output/'launches.json');recorded=Path(plan['recorded_directory'])
    require(plan['policy']==policy() and plan['cases']==cases(),'Fixed policy and complete oracle')
    require(set(plan['input_sha256'])=={'before.dll','after.dll','rust.dll','host.exe','inputs.bin'},'Exact timing inputs')
    for name,digest in plan['input_sha256'].items():require(sha(output/'inputs'/name)==digest,'Actual input SHA '+name)
    require((output/'inputs/inputs.bin').read_bytes()==bundle(),'Independent binary input reconstruction')
    require(launches['plan_sha256']==sha(output/'plan.json') and len(launches['launches'])==7,'Fixed actual launch count')
    images={side:PE.image(output/'inputs'/(side+'.dll')) for side in SIDES};host_ranges,_=PE.image(output/'inputs/host.exe')
    pids=set();timed=0;durations=[];all_times=[];metadata=[];previous=None
    for index,launch in enumerate(launches['launches']):
        command=[str(recorded/'inputs/host.exe'),*[str(recorded/'inputs'/(s+'.dll')) for s in SIDES],str(recorded/'inputs/inputs.bin'),str(index),str(index%6),str(recorded/f'{index}.bin')]
        require((launch['index'],launch['command'],launch['exit_code'])==(index,command,0),'Actual native invocation')
        start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
        require(start<end and launch['elapsed_seconds']>0 and (previous is None or previous<=start),'Sequential independent processes');previous=end
        with gzip.open(output/f'{index}.bin.gz','rb') as stream:
            require(stream.read(8)==b'HANDL181','Native binary magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata length')
            meta=json.loads(stream.read(size));metadata.append(meta)
            require((meta['Carrier'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'])==('Native',index,index%6,8,12),'Native process policy')
            require(meta['PID']==launch['pid'] and meta['PID'] not in pids and meta['TID']>0,'Unique actual process');pids.add(meta['PID'])
            created=meta['ProcessCreationFileTime']/10000000-11644473600
            require(start.timestamp()-.2<=created<=end.timestamp(),'Actual process creation')
            require(meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'Native carrier and QPC')
            require(meta['Host']==command[0] and meta['HostBase']>0 and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host_ranges),'Actual native batch address')
            require(len(meta['Modules'])==3 and len({m['Base'] for m in meta['Modules']})==3,'Three actual loaded modules')
            for side,module in zip(SIDES,meta['Modules']):
                require(module['Name']==side and module['Path']==str(recorded/'inputs'/(side+'.dll')) and module['Base']>0 and
                        [p-module['Base'] for p in module['Exports']]==[images[side][1][n] for n in ['array_swap','list_swap','array_control','list_control']],'Actual export addresses')
            last=meta['StartQpc'];times={}
            for case,sample,side in sequence(index):
                ci,si,ki,count,begin,finish,tc,pc,first_cpu,last_cpu=ROW.unpack(stream.read(ROW.size))
                require((ci,si,ki,count)==(case,sample,side,cases()[case]['Calls']),'Exact sample order and count')
                require(last<=begin<finish and tc>=0 and pc>=0 and first_cpu<4096 and last_cpu<4096,'Sample clocks and CPU');last=finish
                require(stream.read(count*4)==struct.pack('<i',cases()[case]['Expected'])*count,'Every actual timed output')
                timed+=count;times[case,sample,side]=finish-begin;durations.append((finish-begin)/meta['Frequency']*1000)
            require(stream.read(8)==b'HANDLEND','Native footer');count,finish=struct.unpack('<Iq',stream.read(12))
            require(count==2016 and finish>=last and not stream.read(1),'Complete native result inventory');all_times.append(times)
    families={};failures=[]
    for numerator,denominator in [('after','rust'),('after','before'),('before','rust')]:
        a,b=SIDES.index(numerator),SIDES.index(denominator);rows=[]
        for case,c in enumerate(cases()):
            logs=[statistics.median(math.log(times[case,s,a]/times[case,s,b]) for s in range(12)) for times in all_times]
            rows.append(dict(name=c['Name'],group=c['Group'],**bounds(logs)))
        aggregates={group:bounds([statistics.mean(rows[i]['process_logs'][p] for i,c in enumerate(cases()) if c['Group']==group) for p in range(7)]) for group in policy()['aggregates']}
        key=numerator+'/'+denominator;families[key]=dict(cases=rows,aggregates=aggregates)
        if numerator=='after':
            limit=1.10 if denominator=='rust' else 1.03
            for row in rows+[dict(name=name,**v) for name,v in aggregates.items()]:
                if row['upper']>limit:failures.append(dict(comparison=key,name=row['name'],criterion=f'upper<={limit}',actual=row['upper']))
            if denominator=='before' and aggregates['target']['upper']>=1:failures.append(dict(comparison=key,name='target',criterion='upper<1',actual=aggregates['target']['upper']))
    return dict(timed_outputs=timed,process_ids=sorted(pids),families=families,acceptance_failures=failures,
                batch_ms=dict(min=min(durations),median=statistics.median(durations),max=max(durations)),policy=policy(),process_metadata=metadata)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args()
    if args.action=='run':
        require(len(args.paths)==5,'run <before.dll> <after.dll> <rust.dll> <host.exe> <new-directory>');run(*(p.resolve() for p in args.paths))
    else:
        require(len(args.paths)==1,'verify <directory>');print(json.dumps(verify(args.paths[0].resolve()),ensure_ascii=False,indent=2))
