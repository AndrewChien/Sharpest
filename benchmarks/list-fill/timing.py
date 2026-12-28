"""Measure preallocated fills with fixed CPU, balanced roles and independent A/A qualification."""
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


NAMES=['scalar','scalar_control','owned','owned_control']

@cache
def cases():
    oracle=load('list_fill_oracle',ROOT/'benchmarks/list-fill/probe.py');rows=[]
    for export,name in enumerate(NAMES):
        for width in [0,1,16,256]:
            for seed in [7,-2147483648]:
                calls=4194304 if width==0 else ({1:65536,16:32768,256:8192} if export<2 else {1:32768,16:4096,256:256})[width]
                rows.append(dict(Name=f'{name}={width},4,{seed}',Export=export,First=width,Seed=4,Flag=seed,Calls=calls,
                    Expected=oracle.expected(width,4,seed),Group='target' if export in [0,2] and width else 'control'))
    return rows

def bundle():
    return struct.pack('<i',32)+b''.join(struct.pack('<iiiiii',c['Export'],c['First'],c['Seed'],c['Flag'],c['Calls'],c['Expected']) for c in cases())

def policy():
    return dict(primary='after/Rust',processes=7,samples=12,warmups=8,cases=32,family=35,affinity_cpu=2,
        aggregates=['all','target','control'],load_orders=[ORDERS[i%6] for i in range(7)],
        statistic='Within-process median of 12 paired log ratios; geometric mean across seven processes. Aggregates equally weight their own cases. Per case all six role permutations occur twice.',
        uncertainty='Exact 1716 multinomial compositions, weight 7^7; each one-sided alpha=0.05/35 separately per comparison, not joint coverage.',
        qualification='One pre-change A/A batch, byte-identical before/after input DLLs; all 32 cases and 3 aggregates after/before lower>=1/1.03 and upper<=1.03, each sample >=5ms. Failed qualification blocks candidate timing and adoption. No resampling to pass.',
        criteria='After qualification, one candidate batch; all after/before case and aggregate upper<=1.03; target after/before aggregate upper<1; after/Rust core geometric mean upper<=1.10, every case upper>1.25 must be reported. All safety, resources and full language gate required. Each sample >=5ms. No resampling to pass.',
        scope='Four complete three-int fill/fold/drop C ABI tasks. Non-inlined owning factory retains real allocation/free. Output stores timed, lossless RLE after timing. No RSS, GC, compilation or full-language claim.')

def sequence(index):
    state=(0x5EED7811+index)&0xffffffff
    def shuffled(count):
        nonlocal state
        values=list(range(count))
        for i in range(count-1,0,-1):state=(1664525*state+1013904223)&0xffffffff;j=state%(i+1);values[i],values[j]=values[j],values[i]
        return values
    return [(case,sample,side) for sample in range(12) for case in shuffled(32) for side in ORDERS[sample%6]]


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
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(.05/35*7**7)),
                upper=quantile(math.ceil((1-.05/35)*7**7)-1),process_logs=logs)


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
            require(stream.read(8)==b'LFILL236','Native binary magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata length')
            meta=json.loads(stream.read(size));metadata.append(meta)
            require((meta['Carrier'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'])==('Native',index,index%6,8,12),'Native process policy')
            require(meta['PID']==launch['pid'] and meta['PID'] not in pids and meta['TID']>0,'Unique actual process');pids.add(meta['PID'])
            created=meta['ProcessCreationFileTime']/10000000-11644473600
            require(start.timestamp()-.2<=created<=end.timestamp(),'Actual process creation')
            require(meta['AffinityCpu']==2 and meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'Native carrier and QPC')
            require(meta['Host']==command[0] and meta['HostBase']>0 and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host_ranges),'Actual native batch address')
            require(len(meta['Modules'])==3 and len({m['Base'] for m in meta['Modules']})==3,'Three actual loaded modules')
            for side,module in zip(SIDES,meta['Modules']):
                require(module['Name']==side and module['Path']==str(recorded/'inputs'/(side+'.dll')) and module['Base']>0 and
                        [p-module['Base'] for p in module['Exports']]==[images[side][1][n] for n in NAMES],'Actual export addresses')
            last=meta['StartQpc'];times={}
            for case,sample,side in sequence(index):
                ci,si,ki,count,begin,finish,tc,pc,first_cpu,last_cpu=ROW.unpack(stream.read(ROW.size))
                require((ci,si,ki,count)==(case,sample,side,cases()[case]['Calls']),'Exact sample order and count')
                require(last<=begin<finish and tc>=0 and pc>=0 and first_cpu==2 and last_cpu==2,'Sample clocks and CPU');last=finish
                run_count=struct.unpack('<I',stream.read(4))[0]
                require(0<run_count<=count,'RLE run count')
                runs=[struct.unpack('<iI',stream.read(8)) for _ in range(run_count)]
                require(sum(n for _,n in runs)==count and all(n>0 and value==cases()[case]['Expected'] for value,n in runs),'Every losslessly encoded timed output')
                require(all(a[0]!=b[0] for a,b in zip(runs,runs[1:])),'Canonical lossless runs')
                timed+=count;times[case,sample,side]=finish-begin;durations.append((finish-begin)/meta['Frequency']*1000)
            require(stream.read(8)==b'LFILLEND','Native footer');count,finish=struct.unpack('<Iq',stream.read(12))
            require(count==1152 and finish>=last and not stream.read(1),'Complete native result inventory');all_times.append(times)
    families={};failures=[]
    for numerator,denominator in [('after','rust'),('after','before'),('before','rust')]:
        a,b=SIDES.index(numerator),SIDES.index(denominator);rows=[]
        for case,c in enumerate(cases()):
            logs=[statistics.median(math.log(times[case,s,a]/times[case,s,b]) for s in range(12)) for times in all_times]
            rows.append(dict(name=c['Name'],group=c['Group'],**bounds(logs)))
        aggregates={group:bounds([statistics.mean(rows[i]['process_logs'][p] for i,c in enumerate(cases()) if group=='all' or c['Group']==group) for p in range(7)]) for group in policy()['aggregates']}
        key=numerator+'/'+denominator;families[key]=dict(cases=rows,aggregates=aggregates)
        if numerator=='after':
            limit=1.25 if denominator=='rust' else 1.03
            for row in rows+[dict(name=name,**v) for name,v in aggregates.items()]:
                threshold=1.10 if denominator=='rust' and row['name']=='all' else limit
                if row['upper']>threshold:failures.append(dict(comparison=key,name=row['name'],criterion=f'upper<={threshold}',actual=row['upper']))
            if denominator=='before' and aggregates['target']['upper']>=1:failures.append(dict(comparison=key,name='target',criterion='upper<1',actual=aggregates['target']['upper']))
    if min(durations)<5:failures.append(dict(comparison='window',name='minimum_window_ms',criterion='>=5',actual=min(durations)))
    qualification=[]
    aa=plan['input_sha256']['before.dll']==plan['input_sha256']['after.dll']
    if aa:
        f=families['after/before']
        for row in f['cases']+[dict(name=name,**v) for name,v in f['aggregates'].items()]:
            if row['lower']<1/1.03 or row['upper']>1.03:qualification.append(dict(name=row['name'],lower=row['lower'],upper=row['upper']))
        if min(durations)<5:qualification.append(dict(name='minimum_window_ms',actual=min(durations),criterion='>=5'))

    return dict(qualification_batch=aa,qualification_failures=qualification,timed_outputs=timed,process_ids=sorted(pids),families=families,acceptance_failures=failures,
                batch_ms=dict(min=min(durations),median=statistics.median(durations),max=max(durations)),policy=policy(),process_metadata=metadata)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args()
    if args.action=='run':
        require(len(args.paths)==5,'run <before.dll> <after.dll> <rust.dll> <host.exe> <new-directory>');run(*(p.resolve() for p in args.paths))
    else:
        require(len(args.paths)==1,'verify <directory>');print(json.dumps(verify(args.paths[0].resolve()),ensure_ascii=False,indent=2))
