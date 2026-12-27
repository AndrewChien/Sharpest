"""Measure complete reverse tasks with palindromic triplets; replay every timed return."""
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


NAMES=['ints','ints_loop','bytes','bytes_loop','chars','chars_loop','bools','bools_loop','pairs','pairs_loop','nullable','nullable_loop']

@cache
def cases():
    oracle=load('reverse_values',ROOT/'benchmarks/span-reverse/study.py');rows=[]
    for export,name in enumerate(NAMES):
        for length in [0,1,7,17,257,4096,65536]:
            seed=-2147483648 if length%2==0 else 2147483647
            rows.append(dict(Name=f'{name}={length},{seed}',Export=export,First=length,Seed=seed,Flag=0,
                Calls=min(1048576,max(128,4194304//max(length,1))),Expected=oracle.expected(name,length,seed),
                Group='control' if name.endswith('_loop') else 'target'))
    return rows


def bundle():
    return struct.pack('<i',84)+b''.join(struct.pack('<iiiiii',c['Export'],c['First'],c['Seed'],c['Flag'],c['Calls'],c['Expected']) for c in cases())


def policy():
    return dict(primary='after/Rust',processes=7,samples=16,warmups=8,cases=84,family=87,
        aggregates=['all','target','control'],load_orders=[ORDERS[i%6] for i in range(7)],affinity_mask=4,
        calls='clamp(4194304/max(length,1),128,1048576)',
        pairing='Eight pairs of mirrored triplets per case: a shuffled three-side order followed immediately by its reverse; case order shuffled independently per pair/process.',
        statistic='Mean of the two mirrored paired log ratios, median of eight pairs within each process, geometric mean across seven independent processes. Aggregates equally weight their own cases.',
        uncertainty='Exact 1716 multinomial compositions, weight 7^7; one-sided alpha=0.05/87 separately per comparison and tail, not joint coverage.',
        criteria='All after/before case and aggregate upper<=1.03 and upper/lower<=1.03; all target after/Rust case and target aggregate upper<=1.10; target after/before aggregate upper<1. One fixed batch per comparison; no resampling or sample deletion.',
        calibration='A separate same-DLL A/A batch must have all after/before intervals within [1/1.03,1.03] and upper/lower<=1.03 before optimization timing is eligible. The exact policy/host and parent/Rust libraries must match.',
        protection='Full language gate and complete native semantic/heap checks required. Existing Fill and CSV controls must have byte-identical complete O0/O2 DLLs, IR, original inputs and actual heap rows before any timed batch; otherwise reject this scoped candidate before sampling.',
        scope='Twelve complete two-int C ABI reverse tasks: allocation, full initialization, middle-view reversal, full sentinel fold and cleanup. All actual timed outputs losslessly RLE encoded outside timing. Excludes startup, loading, warmup, validation and serialization. No whole-process memory, GC or compile-time claim.')


def sequence(index):
    state=(0x5EED7811+index)&0xffffffff
    def shuffled(count):
        nonlocal state
        values=list(range(count))
        for i in range(count-1,0,-1):state=(1664525*state+1013904223)&0xffffffff;j=state%(i+1);values[i],values[j]=values[j],values[i]
        return values
    for pair in range(8):
        for case in shuffled(84):
            order=shuffled(3)
            for sample,sides in [(pair*2,order),(pair*2+1,list(reversed(order)))]:
                for side in sides:yield case,sample,side


def measure(before,after,rust,host,output):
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
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(.05/87*7**7)),
                upper=quantile(math.ceil((1-.05/87)*7**7)-1),process_logs=logs)


def verify(output):
    plan,launches=read(output/'plan.json'),read(output/'launches.json');recorded=Path(plan['recorded_directory'])
    samples=16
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
            require(stream.read(8)==b'REVR0199','Native binary magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata length')
            meta=json.loads(stream.read(size));metadata.append(meta)
            require((meta['Carrier'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'])==('Native',index,index%6,8,samples),'Native process policy')
            require(meta['AffinityMask']==4 and meta['PreviousAffinityMask']&4==4,'Actual thread affinity')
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
            for case,sample,side in sequence(index):
                ci,si,ki,count,begin,finish,tc,pc,first_cpu,last_cpu=ROW.unpack(stream.read(ROW.size))
                require((ci,si,ki,count)==(case,sample,side,cases()[case]['Calls']),'Exact sample order and count')
                require(last<=begin<finish and tc>=0 and pc>=0 and first_cpu<4096 and last_cpu<4096,'Sample clocks and CPU');last=finish
                require(first_cpu==last_cpu==2,'Pinned sample CPU')
                run_count=struct.unpack('<I',stream.read(4))[0]
                require(0<run_count<=count,'RLE run count')
                runs=[struct.unpack('<iI',stream.read(8)) for _ in range(run_count)]
                require(sum(n for _,n in runs)==count and all(n>0 and value==cases()[case]['Expected'] for value,n in runs),'Every losslessly encoded timed output')
                require(all(a[0]!=b[0] for a,b in zip(runs,runs[1:])),'Canonical lossless runs')
                timed+=count;times[case,sample,side]=finish-begin;durations.append((finish-begin)/meta['Frequency']*1000)
            require(stream.read(8)==b'OUTRTEND','Native footer');count,finish=struct.unpack('<Iq',stream.read(12))
            require(count==84*samples*3 and finish>=last and not stream.read(1),'Complete native result inventory');all_times.append(times)
    families={};failures=[]
    for numerator,denominator in [('after','rust'),('after','before'),('before','rust')]:
        a,b=SIDES.index(numerator),SIDES.index(denominator);rows=[]
        for case,c in enumerate(cases()):
            logs=[statistics.median(statistics.mean(math.log(times[case,s,a]/times[case,s,b]) for s in [2*p,2*p+1]) for p in range(8)) for times in all_times]
            rows.append(dict(name=c['Name'],group=c['Group'],**bounds(logs)))
        aggregates={group:bounds([statistics.mean(rows[i]['process_logs'][p] for i,c in enumerate(cases()) if group=='all' or c['Group']==group) for p in range(7)]) for group in policy()['aggregates']}
        key=numerator+'/'+denominator;families[key]=dict(cases=rows,aggregates=aggregates)
        if numerator=='after':
            for row in rows:
                limit=1.10 if denominator=='rust' else 1.03
                if (denominator=='before' or row['group']=='target') and row['upper']>limit:failures.append(dict(comparison=key,name=row['name'],criterion=f'upper<={limit}',actual=row['upper']))
            for name,row in aggregates.items():
                limit=1.10 if denominator=='rust' else 1.03
                if (denominator=='before' or name=='target') and row['upper']>limit:failures.append(dict(comparison=key,name=name,criterion=f'upper<={limit}',actual=row['upper']))
            if denominator=='before' and aggregates['target']['upper']>=1:failures.append(dict(comparison=key,name='target',criterion='upper<1',actual=aggregates['target']['upper']))
            if denominator=='before':
                for name,row in [(r['name'],r) for r in rows]+list(aggregates.items()):
                    if row['upper']/row['lower']>1.03:failures.append(dict(comparison=key,name=name,criterion='upper/lower<=1.03',actual=row['upper']/row['lower']))
    rust_unmet=[dict(name=row['name'],group=row['group'],ratio=row['ratio'],upper=row['upper']) for row in families['after/rust']['cases'] if row['upper']>1.10]
    return dict(timed_outputs=timed,process_ids=sorted(pids),families=families,acceptance_failures=failures,rust_case_gaps=rust_unmet,
                batch_ms=dict(min=min(durations),median=statistics.median(durations),max=max(durations)),policy=policy(),process_metadata=metadata)


def run(before,after,rust,host,calibration,output):
    report=verify_calibration(calibration)
    require(report['calibrated'],'Passed same-policy A/A required before optimization timing')
    plan=read(calibration/'calibration-plan.json')
    require(plan['input_sha256']=={n:sha(p) for n,p in [('sharpest.dll',before),('rust.dll',rust),('host.exe',host)]},'Exact calibrated parent/Rust/host bytes')
    require(not output.exists(),'New optimization directory required')
    output.mkdir(parents=True)
    shutil.copytree(calibration,output/'calibration')
    measure(before,after,rust,host,output/'timing')


def verify_optimization(output):
    calibration=verify_calibration(output/'calibration')
    require(calibration['calibrated'],'Passed same-policy A/A required')
    plan=read(output/'calibration/calibration-plan.json');timing=read(output/'timing/plan.json')
    require(all(plan['input_sha256'][a]==timing['input_sha256'][b] for a,b in [('sharpest.dll','before.dll'),('rust.dll','rust.dll'),('host.exe','host.exe')]),'Actual calibrated parent/Rust/host')
    launches=read(output/'calibration/timing/launches.json')['launches']
    require(datetime.datetime.fromisoformat(launches[-1]['completed_utc'])<=datetime.datetime.fromisoformat(read(output/'timing/launches.json')['launches'][0]['started_utc']),'A/A completed before optimization sampling')
    return verify(output/'timing')


def calibrate(sharpest,rust,host,output):
    output.mkdir(parents=True,exist_ok=False)
    save(output/'calibration-plan.json',dict(policy=policy(),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
        sources={n:sha(Path(__file__).parent/n) for n in ['timing.py','timing-host.rs','study.py']},
        input_sha256={n:sha(p) for n,p in [('sharpest.dll',sharpest),('rust.dll',rust),('host.exe',host)]}))
    measure(sharpest,sharpest,rust,host,output/'timing')


def verify_calibration(output):
    plan=read(output/'calibration-plan.json');require(plan['policy']==policy(),'Frozen mirrored calibration policy')
    require(set(plan['sources'])=={'timing.py','timing-host.rs','study.py'} and set(plan['input_sha256'])=={'sharpest.dll','rust.dll','host.exe'},'Exact calibration inventory')
    for name,digest in plan['sources'].items():require(sha(Path(__file__).parent/name)==digest,'Frozen calibration source '+name)
    paths=output/'timing/inputs'
    for name in ['before.dll','after.dll']:require(sha(paths/name)==plan['input_sha256']['sharpest.dll'],'Same complete DLL bytes '+name)
    for name in ['rust.dll','host.exe']:require(sha(paths/name)==plan['input_sha256'][name],'Actual calibration input '+name)
    require(plan['input_sha256']['sharpest.dll']!=plan['input_sha256']['rust.dll'],'Distinct Rust third module')
    report=verify(output/'timing');launches=read(output/'timing/launches.json')['launches']
    require(datetime.datetime.fromisoformat(plan['frozen_utc'])<=datetime.datetime.fromisoformat(launches[0]['started_utc']),'Calibration policy predates samples')
    family=report['families']['after/before'];rows=[(r['name'],r) for r in family['cases']]+list(family['aggregates'].items());failures=[];bias=[]
    for name,row in rows:
        if row['lower']<1/1.03 or row['upper']>1.03:failures.append(dict(name=name,criterion='interval within [1/1.03,1.03]',lower=row['lower'],upper=row['upper']))
        if row['upper']/row['lower']>1.03:failures.append(dict(name=name,criterion='upper/lower<=1.03',actual=row['upper']/row['lower']))
        if row['upper']<1 or row['lower']>1:bias.append(dict(row,name=name,direction='after faster' if row['upper']<1 else 'before faster'))
    return dict(policy=policy(),calibrated=not failures,calibration_failures=failures,bias_flags=bias,original_optimization_report=report)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify','calibrate','verify-calibration']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='run':require(len(paths)==6,'run <before.dll> <after.dll> <rust.dll> <host.exe> <passed-calibration-directory> <new-directory>');run(*paths)
    elif args.action=='calibrate':require(len(paths)==4,'calibrate <sharpest.dll> <rust.dll> <host.exe> <new-directory>');calibrate(*paths)
    else:
        require(len(paths)==1,'verify/verify-calibration <directory>');print(json.dumps((verify_optimization if args.action=='verify' else verify_calibration)(paths[0]),ensure_ascii=False,indent=2))
