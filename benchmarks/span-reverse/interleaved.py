"""Fixed-chunk mirrored Reverse timing; preserves the separate historical protocol.

Use calibrate / verify-calibration before run / verify. Every output and QPC interval
is retained; no filtering, resampling, timing subtraction or threshold relaxation.
"""
from array import array
from pathlib import Path
import argparse,datetime,gzip,importlib.util,json,math,shutil,statistics,struct,subprocess,sys,time
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('legacy_reverse',Path(__file__).with_name('timing.py'))
OLD=importlib.util.module_from_spec(spec);spec.loader.exec_module(OLD)
require,sha,read,save=OLD.require,OLD.sha,OLD.read,OLD.save
cases,bundle,bounds=OLD.cases,OLD.bundle,OLD.bounds
SIDES=OLD.SIDES
HEADER=struct.Struct('<iiiiqqqqII')


def policy():
    return dict(OLD.policy(),pairing='For each case/pair, split Calls into fixed chunks. Each chunk executes a shuffled three-side order immediately followed by its reverse, with separate complete output buffers for each turn/side.',
        granularity='chunk=clamp(262144/max(length,1),4,4096); final chunk uses its exact remainder. No data-dependent tuning.',
        clock='Primary elapsed time is the sum of every positive QPC chunk interval for each side/turn. Every intervening gap is recorded; gaps, validation and RLE are excluded. Timer cost is not subtracted. Coarse GetThreadTimes is diagnostic only.',
        buffers='Six max(Calls) int32 buffers; logical turn*3+side maps to physical (logical+case+pair+process)%6. All prefixes initialized to bitwise-not(Expected) before each pair.',
        protection='Complete language/native value/resource gate required. Owned Reverse, Fill and CSV complete O0/O2 DLLs, IR, original inputs and heap rows must stay byte-identical before sampling. Only Copy Reverse lowering is in scope.',
        scope='Same 84 complete allocation/initialization/middle-reversal/sentinel-fold/cleanup tasks as the historical protocol. Fixed small interleaving is a distinct execution regime; all outputs and every QPC duration/gap retained. No isolated long-batch, startup, whole-process memory, GC or compile-time claim.')


def pairs(index):
    sequence=list(OLD.sequence(index))
    for start in range(0,len(sequence),6):
        group=sequence[start:start+6]
        yield group[0][0],group[0][1]//2,[s for _,_,s in group[:3]]


def chunk_size(length):return min(4096,max(4,262144//max(length,1)))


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
        launches.append(dict(index=index,pid=process.pid,command=list(map(str,args)),exit_code=code,started_utc=started,completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick))
        require(code==0,'Native process failed; preserve batch')
        with raw.open('rb') as source,gzip.open(raw.with_suffix('.bin.gz'),'wb',compresslevel=6) as target:shutil.copyfileobj(source,target)
        raw.unlink();print('Completed interleaved native process',index,process.pid,flush=True)
    require(all(sha(inputs/n)==d for n,d in plan['input_sha256'].items()),'Actual inputs unchanged')
    save(output/'launches.json',dict(plan_sha256=sha(output/'plan.json'),launches=launches))


def statistics_report(all_times):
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
    gaps=[dict(name=r['name'],group=r['group'],ratio=r['ratio'],upper=r['upper']) for r in families['after/rust']['cases'] if r['upper']>1.10]
    return dict(families=families,acceptance_failures=failures,rust_case_gaps=gaps)


def verify(output):
    plan,launches=read(output/'plan.json'),read(output/'launches.json');recorded=Path(plan['recorded_directory'])
    require(plan['policy']==policy() and plan['cases']==cases(),'Fixed policy and complete oracle')
    require(set(plan['input_sha256'])=={'before.dll','after.dll','rust.dll','host.exe','inputs.bin'},'Exact input inventory')
    for name,digest in plan['input_sha256'].items():require(sha(output/'inputs'/name)==digest,'Actual input SHA '+name)
    require((output/'inputs/inputs.bin').read_bytes()==bundle(),'Independent complete binary input')
    require(launches['plan_sha256']==sha(output/'plan.json') and len(launches['launches'])==7,'Fixed actual launch count')
    images={s:OLD.PE.image(output/'inputs'/(s+'.dll')) for s in SIDES};host_ranges,_=OLD.PE.image(output/'inputs/host.exe')
    pids=set();timed=0;chunks=0;durations=[];all_times=[];metadata=[];previous=None
    for index,launch in enumerate(launches['launches']):
        command=[str(recorded/'inputs/host.exe'),*[str(recorded/'inputs'/(s+'.dll')) for s in SIDES],str(recorded/'inputs/inputs.bin'),str(index),str(index%6),str(recorded/f'{index}.bin')]
        require((launch['index'],launch['command'],launch['exit_code'])==(index,command,0),'Actual native invocation')
        start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
        require(start<end and launch['elapsed_seconds']>0 and (previous is None or previous<=start),'Sequential independent processes');previous=end
        with gzip.open(output/f'{index}.bin.gz','rb') as stream:
            require(stream.read(8)==b'REVI0201','Interleaved binary magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata length')
            meta=json.loads(stream.read(size));metadata.append(meta)
            require((meta['Carrier'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'])==('Native',index,index%6,8,16),'Native policy')
            require(meta['AffinityMask']==4 and meta['PreviousAffinityMask']&4==4,'Actual thread affinity')
            require(meta['PID']==launch['pid'] and meta['PID'] not in pids and meta['TID']>0,'Unique actual process');pids.add(meta['PID'])
            created=meta['ProcessCreationFileTime']/10000000-11644473600
            require(start.timestamp()-.2<=created<=end.timestamp(),'Actual process creation')
            require(meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'Native carrier and QPC')
            require(meta['OutputBuffers']==6 and meta['OutputCapacity']==max(c['Calls'] for c in cases()),'Exact bounded output buffers')
            require(meta['Host']==command[0] and meta['HostBase']>0 and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host_ranges),'Actual native loop address')
            require(len(meta['Modules'])==3 and len({m['Base'] for m in meta['Modules']})==3,'Three actual loaded modules')
            for side,module in zip(SIDES,meta['Modules']):
                require(module['Name']==side and module['Path']==str(recorded/'inputs'/(side+'.dll')) and module['Base']>0 and [p-module['Base'] for p in module['Exports']]==[images[side][1][n] for n in OLD.NAMES],'Actual export addresses')
            last=meta['StartQpc'];times={}
            for case,pair,order in pairs(index):
                ci,pi,chunk,count,begin,finish,tc,pc,first_cpu,last_cpu=HEADER.unpack(stream.read(HEADER.size));c=cases()[case]
                require((ci,pi,chunk,count)==(case,pair,chunk_size(c['First']),c['Calls']),'Exact interleaved pair and chunk shape')
                require(last<=begin<finish and tc>=0 and pc>=0 and first_cpu==last_cpu==2,'Actual pair clocks and CPU');last=finish
                require(struct.unpack('<IIII',stream.read(16))==(*order,(case+pair+index)%6),'Actual side order and output rotation')
                count_chunks=(count+chunk-1)//chunk;data=array('q');data.frombytes(stream.read(count_chunks*6*16))
                if sys.byteorder!='little':data.byteswap()
                require(len(data)==count_chunks*12,'All actual QPC intervals')
                gaps=data[::2];ticks=data[1::2]
                require(min(gaps)>=0 and min(ticks)>0 and sum(gaps)+sum(ticks)==finish-begin,'Complete monotonic QPC timeline')
                side_order=order+list(reversed(order))
                for position,side in enumerate(side_order):
                    total=sum(ticks[position::6]);times[case,pair*2+position//3,side]=total;durations.append(total/meta['Frequency']*1000)
                chunks+=count_chunks*6
                for logical in range(6):
                    runs=struct.unpack('<I',stream.read(4))[0];require(0<runs<=count,'RLE run count')
                    values=[struct.unpack('<iI',stream.read(8)) for _ in range(runs)]
                    require(sum(n for _,n in values)==count and all(n>0 and v==c['Expected'] for v,n in values),'Every losslessly encoded actual output')
                    require(all(a[0]!=b[0] for a,b in zip(values,values[1:])),'Canonical lossless output runs');timed+=count
            require(stream.read(8)==b'OUTITEND','Interleaved native footer');count,finish=struct.unpack('<Iq',stream.read(12))
            require(count==84*8 and finish>=last and not stream.read(1),'Complete native pair inventory');all_times.append(times)
            require((finish-meta['StartQpc'])/meta['Frequency']<=launch['elapsed_seconds']+.25,'Native QPC span within actual launch wall time')
    return dict(timed_outputs=timed,timed_chunks=chunks,process_ids=sorted(pids),**statistics_report(all_times),batch_ms=dict(min=min(durations),median=statistics.median(durations),max=max(durations)),policy=policy(),process_metadata=metadata)


def calibrate(sharpest,rust,host,output):
    output.mkdir(parents=True,exist_ok=False)
    save(output/'calibration-plan.json',dict(policy=policy(),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),sources={n:sha(Path(__file__).parent/n) for n in ['interleaved.py','interleaved-host.rs','timing.py','study.py']},input_sha256={n:sha(p) for n,p in [('sharpest.dll',sharpest),('rust.dll',rust),('host.exe',host)]}))
    measure(sharpest,sharpest,rust,host,output/'timing')


def verify_calibration(output):
    plan=read(output/'calibration-plan.json');require(plan['policy']==policy(),'Frozen interleaved calibration policy')
    require(set(plan['sources'])=={'interleaved.py','interleaved-host.rs','timing.py','study.py'} and set(plan['input_sha256'])=={'sharpest.dll','rust.dll','host.exe'},'Exact calibration inventory')
    for name,digest in plan['sources'].items():require(sha(Path(__file__).parent/name)==digest,'Frozen calibration source '+name)
    paths=output/'timing/inputs'
    for name in ['before.dll','after.dll']:require(sha(paths/name)==plan['input_sha256']['sharpest.dll'],'Same complete DLL bytes '+name)
    for name in ['rust.dll','host.exe']:require(sha(paths/name)==plan['input_sha256'][name],'Actual calibration input '+name)
    require(plan['input_sha256']['sharpest.dll']!=plan['input_sha256']['rust.dll'],'Distinct Rust third module')
    report=verify(output/'timing');launches=read(output/'timing/launches.json')['launches']
    require(datetime.datetime.fromisoformat(plan['frozen_utc'])<=datetime.datetime.fromisoformat(launches[0]['started_utc']),'Policy predates samples')
    family=report['families']['after/before'];rows=[(r['name'],r) for r in family['cases']]+list(family['aggregates'].items());failures=[];bias=[]
    for name,row in rows:
        if row['lower']<1/1.03 or row['upper']>1.03:failures.append(dict(name=name,criterion='interval within [1/1.03,1.03]',lower=row['lower'],upper=row['upper']))
        if row['upper']/row['lower']>1.03:failures.append(dict(name=name,criterion='upper/lower<=1.03',actual=row['upper']/row['lower']))
        if row['upper']<1 or row['lower']>1:bias.append(dict(row,name=name,direction='after faster' if row['upper']<1 else 'before faster'))
    return dict(policy=policy(),calibrated=not failures,calibration_failures=failures,bias_flags=bias,original_optimization_report=report)


def run(before,after,rust,host,calibration,output):
    report=verify_calibration(calibration);require(report['calibrated'],'Passed same-policy interleaved A/A required')
    plan=read(calibration/'calibration-plan.json')
    require(plan['input_sha256']=={n:sha(p) for n,p in [('sharpest.dll',before),('rust.dll',rust),('host.exe',host)]},'Exact calibrated parent/Rust/host bytes')
    require(not output.exists(),'New optimization directory required');output.mkdir(parents=True)
    shutil.copytree(calibration,output/'calibration');measure(before,after,rust,host,output/'timing')


def verify_optimization(output):
    calibration=verify_calibration(output/'calibration');require(calibration['calibrated'],'Passed same-policy interleaved A/A required')
    plan=read(output/'calibration/calibration-plan.json');timing=read(output/'timing/plan.json')
    require(all(plan['input_sha256'][a]==timing['input_sha256'][b] for a,b in [('sharpest.dll','before.dll'),('rust.dll','rust.dll'),('host.exe','host.exe')]),'Actual calibrated parent/Rust/host')
    require(datetime.datetime.fromisoformat(read(output/'calibration/timing/launches.json')['launches'][-1]['completed_utc'])<=datetime.datetime.fromisoformat(read(output/'timing/launches.json')['launches'][0]['started_utc']),'A/A completed before candidate timing')
    return verify(output/'timing')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['calibrate','verify-calibration','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='calibrate':require(len(paths)==4,'calibrate <sharpest.dll> <rust.dll> <host.exe> <new-directory>');calibrate(*paths)
    elif args.action=='run':require(len(paths)==6,'run <before.dll> <after.dll> <rust.dll> <host.exe> <passed-calibration> <new-directory>');run(*paths)
    else:require(len(paths)==1,'verify/verify-calibration <directory>');print(json.dumps((verify_calibration if args.action=='verify-calibration' else verify_optimization)(paths[0]),ensure_ascii=False,indent=2))
