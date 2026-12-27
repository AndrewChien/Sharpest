"""Measure complete Span fill tasks against Rust and a parent; replay every timed return."""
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


NAMES=['ints', 'ints_loop', 'bytes', 'bytes_loop', 'chars', 'chars_loop', 'pairs', 'pairs_loop', 'clear', 'clear_loop', 'nullable', 'nullable_loop', 'tiny', 'tiny_loop', 'padded', 'padded_loop', 'nested', 'nested_loop', 'wide', 'wide_loop']

@cache
def cases(precise=False):
    oracle=load('loop_values',ROOT/'benchmarks/span-fill/study.py')
    rows=[]
    for export,name in enumerate(NAMES):
        for length in [0,1,7,17,257,4096,65536]:
            seed=-2147483648 if length%2==0 else 2147483647
            rows.append(dict(Name=f'{name}={length},{seed}',Export=export,First=length,Seed=seed,Flag=0,
                Calls=min(262144,max(32,1048576//max(length,1))),Expected=oracle.expected(name,length,seed),
                Group='target' if name in ['pairs','tiny','padded','nested'] or precise and name in ['pairs_loop','tiny_loop','padded_loop','nested_loop'] else 'control'))
    return rows

def bundle():
    return struct.pack('<i',140)+b''.join(struct.pack('<iiiiii',c['Export'],c['First'],c['Seed'],c['Flag'],c['Calls'],c['Expected']) for c in cases())

def policy(precise=False):
    result=dict(primary='after/Rust',processes=7,samples=16 if precise else 12,warmups=8,cases=140,family=143,
        aggregates=['all','target','control'],load_orders=[ORDERS[i%6] for i in range(7)],
        calls='clamp(1048576/max(length,1),32,262144)',
        statistic='Within-process median of 12 paired log ratios; geometric mean across seven processes. Aggregates equally weight their own cases.',
        uncertainty='Exact 1716 multinomial compositions, weight 7^7; one-sided alpha=0.05/143 separately per comparison, not joint coverage.',
        criteria='Every after/before case and aggregate upper<=1.03; every target after/Rust case and target aggregate upper<=1.10; target after/before aggregate upper<1. Other Rust comparisons remain reported gaps. One batch, no resampling. Full language gate and unchanged actual CSV code/resources required.',
        scope='Twenty two-int C ABI fill tasks across scalar, padded, nested, tiny and wide layouts, including allocation, complete initialization, fill, complete fold and cleanup. Actual timed returns losslessly RLE encoded after timing. Excludes startup, loading, warmup, checks and serialization. Actual CSV before/after .text and heap observations must be identical; CSV is not timed in this study. No whole-process memory, GC, compilation speed or full-language claim.')
    if precise:result['statistic']=result['statistic'].replace('12 paired','16 paired')
    if precise:result.update(affinity_mask=4,precision='All after/before case and aggregate upper/lower<=1.03; fixed CPU 2 and 16 paired samples; no sample deletion or adaptive stopping.')
    if precise:
        result['targets']='Both Fill and explicit-loop pairs/tiny/padded/nested tasks; all other cases remain controls and retain parent protection.'
        result['criteria']=result['criteria'].replace('unchanged actual CSV code/resources required.', 'separate complete CSV parent/Rust timing and identical actual CSV heap resources required.')
        result['scope']=result['scope'].replace('Actual CSV before/after .text and heap observations must be identical; CSV is not timed in this study.', 'Actual CSV heap observations must be identical; CSV is always timed separately under csv-row-scan/recheck.py policy, including when its code is unchanged.')
    return result


def sequence(index,precise=False):
    state=(0x5EED7811+index)&0xffffffff
    def shuffled(count):
        nonlocal state
        values=list(range(count))
        for i in range(count-1,0,-1):state=(1664525*state+1013904223)&0xffffffff;j=state%(i+1);values[i],values[j]=values[j],values[i]
        return values
    return [(case,sample,side) for sample in range(16 if precise else 12) for case in shuffled(140) for side in shuffled(3)]


def run(before,after,rust,host,output,precise=False):
    output.mkdir(parents=True,exist_ok=False);inputs=output/'inputs';inputs.mkdir()
    for side,path in zip(SIDES+['host'],[before,after,rust,host]):shutil.copyfile(path,inputs/(side+('.exe' if side=='host' else '.dll')))
    (inputs/'inputs.bin').write_bytes(bundle())
    plan=dict(policy=policy(precise),precise=precise,cases=cases(precise),recorded_directory=str(output),input_sha256={p.name:sha(p) for p in inputs.iterdir()})
    save(output/'plan.json',plan);launches=[]
    for index in range(7):
        raw=output/f'{index}.bin';args=[inputs/'host.exe',*[inputs/(s+'.dll') for s in SIDES],inputs/'inputs.bin',index,index%6,raw]+(['precise'] if precise else [])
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
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(.05/143*7**7)),
                upper=quantile(math.ceil((1-.05/143)*7**7)-1),process_logs=logs)


def verify(output):
    plan,launches=read(output/'plan.json'),read(output/'launches.json');recorded=Path(plan['recorded_directory'])
    precise=plan.get('precise',False);require(type(precise) is bool,'Fixed precision profile');samples=16 if precise else 12
    require(plan['policy']==policy(precise) and plan['cases']==cases(precise),'Fixed policy and complete oracle')
    require(set(plan['input_sha256'])=={'before.dll','after.dll','rust.dll','host.exe','inputs.bin'},'Exact timing inputs')
    for name,digest in plan['input_sha256'].items():require(sha(output/'inputs'/name)==digest,'Actual input SHA '+name)
    require((output/'inputs/inputs.bin').read_bytes()==bundle(),'Independent binary input reconstruction')
    require(launches['plan_sha256']==sha(output/'plan.json') and len(launches['launches'])==7,'Fixed actual launch count')
    images={side:PE.image(output/'inputs'/(side+'.dll')) for side in SIDES};host_ranges,_=PE.image(output/'inputs/host.exe')
    pids=set();timed=0;durations=[];all_times=[];metadata=[];previous=None
    for index,launch in enumerate(launches['launches']):
        command=[str(recorded/'inputs/host.exe'),*[str(recorded/'inputs'/(s+'.dll')) for s in SIDES],str(recorded/'inputs/inputs.bin'),str(index),str(index%6),str(recorded/f'{index}.bin')]+(['precise'] if precise else [])
        require((launch['index'],launch['command'],launch['exit_code'])==(index,command,0),'Actual native invocation')
        start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
        require(start<end and launch['elapsed_seconds']>0 and (previous is None or previous<=start),'Sequential independent processes');previous=end
        with gzip.open(output/f'{index}.bin.gz','rb') as stream:
            require(stream.read(8)==b'FILL0192','Native binary magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata length')
            meta=json.loads(stream.read(size));metadata.append(meta)
            require((meta['Carrier'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'])==('Native',index,index%6,8,samples),'Native process policy')
            if precise:require(meta['AffinityMask']==4 and meta['PreviousAffinityMask']&4==4,'Actual thread affinity')
            require(meta['PID']==launch['pid'] and meta['PID'] not in pids and meta['TID']>0,'Unique actual process');pids.add(meta['PID'])
            created=meta['ProcessCreationFileTime']/10000000-11644473600
            require(start.timestamp()-.2<=created<=end.timestamp(),'Actual process creation')
            require(meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'Native carrier and QPC')
            require(meta['Host']==command[0] and meta['HostBase']>0 and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host_ranges),'Actual native batch address')
            require(len(meta['Modules'])==3 and len({m['Base'] for m in meta['Modules']})==3,'Three actual loaded modules')
            for side,module in zip(SIDES,meta['Modules']):
                require(module['Name']==side and module['Path']==str(recorded/'inputs'/(side+'.dll')) and module['Base']>0 and
                        [p-module['Base'] for p in module['Exports']]==[images[side][1][n] for n in NAMES],'Actual export addresses')
            last=meta['StartQpc'];times={}
            for case,sample,side in sequence(index,precise):
                ci,si,ki,count,begin,finish,tc,pc,first_cpu,last_cpu=ROW.unpack(stream.read(ROW.size))
                require((ci,si,ki,count)==(case,sample,side,cases()[case]['Calls']),'Exact sample order and count')
                require(last<=begin<finish and tc>=0 and pc>=0 and first_cpu<4096 and last_cpu<4096,'Sample clocks and CPU');last=finish
                if precise:require(first_cpu==last_cpu==2,'Pinned sample CPU')
                run_count=struct.unpack('<I',stream.read(4))[0]
                require(0<run_count<=count,'RLE run count')
                runs=[struct.unpack('<iI',stream.read(8)) for _ in range(run_count)]
                require(sum(n for _,n in runs)==count and all(n>0 and value==cases()[case]['Expected'] for value,n in runs),'Every losslessly encoded timed output')
                require(all(a[0]!=b[0] for a,b in zip(runs,runs[1:])),'Canonical lossless runs')
                timed+=count;times[case,sample,side]=finish-begin;durations.append((finish-begin)/meta['Frequency']*1000)
            require(stream.read(8)==b'OUTRTEND','Native footer');count,finish=struct.unpack('<Iq',stream.read(12))
            require(count==140*samples*3 and finish>=last and not stream.read(1),'Complete native result inventory');all_times.append(times)
    families={};failures=[]
    for numerator,denominator in [('after','rust'),('after','before'),('before','rust')]:
        a,b=SIDES.index(numerator),SIDES.index(denominator);rows=[]
        for case,c in enumerate(cases(precise)):
            logs=[statistics.median(math.log(times[case,s,a]/times[case,s,b]) for s in range(samples)) for times in all_times]
            rows.append(dict(name=c['Name'],group=c['Group'],**bounds(logs)))
        aggregates={group:bounds([statistics.mean(rows[i]['process_logs'][p] for i,c in enumerate(cases(precise)) if group=='all' or c['Group']==group) for p in range(7)]) for group in policy(precise)['aggregates']}
        key=numerator+'/'+denominator;families[key]=dict(cases=rows,aggregates=aggregates)
        if numerator=='after':
            for row in rows:
                limit=1.10 if denominator=='rust' else 1.03
                if (denominator=='before' or row['group']=='target') and row['upper']>limit:failures.append(dict(comparison=key,name=row['name'],criterion=f'upper<={limit}',actual=row['upper']))
            for name,row in aggregates.items():
                limit=1.10 if denominator=='rust' else 1.03
                if (denominator=='before' or name=='target') and row['upper']>limit:failures.append(dict(comparison=key,name=name,criterion=f'upper<={limit}',actual=row['upper']))
            if denominator=='before' and aggregates['target']['upper']>=1:failures.append(dict(comparison=key,name='target',criterion='upper<1',actual=aggregates['target']['upper']))
            if precise and denominator=='before':
                for name,row in [(r['name'],r) for r in rows]+list(aggregates.items()):
                    if row['upper']/row['lower']>1.03:failures.append(dict(comparison=key,name=name,criterion='upper/lower<=1.03',actual=row['upper']/row['lower']))
    rust_unmet=[dict(name=row['name'],group=row['group'],ratio=row['ratio'],upper=row['upper']) for row in families['after/rust']['cases'] if row['upper']>1.10]
    return dict(timed_outputs=timed,process_ids=sorted(pids),families=families,acceptance_failures=failures,rust_case_gaps=rust_unmet,
                batch_ms=dict(min=min(durations),median=statistics.median(durations),max=max(durations)),policy=policy(precise),process_metadata=metadata)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify']);parser.add_argument('paths',nargs='+',type=Path);parser.add_argument('--precise',action='store_true');args=parser.parse_args()
    if args.action=='run':
        require(len(args.paths)==5,'run <before.dll> <after.dll> <rust.dll> <host.exe> <new-directory>');run(*(p.resolve() for p in args.paths),precise=args.precise)
    else:
        require(len(args.paths)==1,'verify <directory>');print(json.dumps(verify(args.paths[0].resolve()),ensure_ascii=False,indent=2))
