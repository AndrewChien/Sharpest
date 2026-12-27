"""Frozen before/after/Rust UTF study with same-byte A/A qualification.

calibrate <before-study> <candidate-study> <host.exe> <parent.zip> <new-directory>
verify-calibration <directory>; run <passed-calibration> <new-directory>; verify <directory>
"""
import argparse,datetime,gzip,importlib.util,json,math,shutil,statistics,struct,subprocess,sys,time,zipfile
from functools import cache
from pathlib import Path
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[2]
def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
BASE=load('utf_timing_base',Path(__file__).with_name('timing.py'))
require,sha,read,save=BASE.require,BASE.sha,BASE.read,BASE.save
SIDES=['before','after','rust'];ROW=BASE.ROW
ORDERS=[[0,1,2],[2,1,0],[1,0,2],[2,0,1],[0,2,1],[1,2,0]]


@cache
def cases():
    rows=[dict(c) for c in BASE.cases()]
    for length in [1,7,15,16,17,31,32,33]:
        text='A'*length
        for kind in [0,1]:rows.append(dict(name=f'tiny-{length}-'+['decode','encode'][kind],kind=kind,source=text.encode('utf-8' if kind==0 else 'utf-16-le').hex(),output=text.encode('utf-16-le' if kind==0 else 'utf-8').hex(),error=-1))
    for index,c in enumerate(rows):
        n=len(bytes.fromhex(c['source']))
        if not n or c['error']==0:c['calls']=1048576
        elif c['error']>0:c['calls']=1048576 if c['error']<=32 else 16384
        elif n<128:c['calls']=131072
        elif n<4096:c['calls']=32768
        else:c['calls']=max(128,1048576//n)
        c['group']='target' if c['name'] in ['ascii-32-decode','ascii-4096-decode','invalid-late-32-decode','invalid-late-4096-decode'] else 'control'
        c['legacy']=index<26
    require(len(rows)==42,'All old cases plus sixteen tiny controls');return rows


def bundle():
    return struct.pack('<ii',0x00880001,42)+b''.join(struct.pack('<iiiii',c['kind'],c['error'],len(bytes.fromhex(c['source']))//(1 if c['kind']==0 else 2),len(bytes.fromhex(c['output']))//(2 if c['kind']==0 else 1),c['calls'])+bytes.fromhex(c['source'])+bytes.fromhex(c['output']) for c in cases())


def policy():
    return dict(primary='after/Rust',processes=7,samples=12,warmups=8,cases=42,family=46,seed=0x5EED8801,affinity_mask=4,
        aggregates=['all','legacy','target','control'],minimum_window_ms=1,
        statistic='Median of six mirrored paired log ratios per process; geometric mean across seven processes; equal case weights within aggregates.',
        uncertainty='Exact 1716 multinomial compositions, total weight 7^7. Each tail alpha=.05/46 per comparison separately; no joint-tail or cross-comparison coverage.',
        calibration='Identical complete parent DLL bytes in before and after roles; every case/aggregate interval inside [1/1.03,1.03]; every timed window >=1ms. One batch; failure blocks candidate timing.',
        adoption='All after/before case and aggregate upper<=1.03; target aggregate upper<1; after/Rust all and original-26 aggregate upper<=1.10; all windows>=1ms. Full language and resource gates required. Every individual remaining Rust upper>1.25 retained and explained.',
        scope='Complete strict conversion, output allocation/initialization, full in-DLL element comparison and cleanup, indirect call and status store. Construction, startup/loading, warmup, validation/serialization excluded. No RSS, GC, compilation or full-language claim.')


def sequence(index):
    state=(policy()['seed']+index)&0xffffffff
    def shuffled(n):
        nonlocal state
        values=list(range(n))
        for i in range(n-1,0,-1):state=(1664525*state+1013904223)&0xffffffff;j=state%(i+1);values[i],values[j]=values[j],values[i]
        return values
    for pair in range(6):
        for case in shuffled(42):
            order=shuffled(3)
            for sample,sides in [(pair*2,order),(pair*2+1,list(reversed(order)))]:
                for side in sides:yield case,sample,side


def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(v) for v in logs),'Seven finite process log ratios')
    values=sorted((math.exp(sum(n*v for n,v in zip(parts,logs))/7),weight) for parts,weight in BASE.PE.REFERENCE.weights())
    def quantile(rank):
        total=0
        for value,weight in values:
            total+=weight
            if total>rank:return value
        raise ValueError('Weighted bootstrap rank')
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(.05/46*7**7)),upper=quantile(math.ceil((1-.05/46)*7**7)-1),process_logs=logs)


def measure(before,after,rust,host,output):
    output.mkdir(parents=True,exist_ok=False);inputs=output/'inputs';inputs.mkdir()
    for name,p in zip(SIDES+['host'],[before,after,rust,host]):shutil.copy2(p,inputs/(name+('.exe' if name=='host' else '.dll')))
    (inputs/'inputs.bin').write_bytes(bundle());save(output/'plan.json',dict(policy=policy(),cases=cases(),recorded_directory=str(output),input_sha256={p.name:sha(p) for p in inputs.iterdir()}));launches=[]
    for index in range(7):
        raw=output/f'{index}.bin';args=[inputs/'host.exe',*[inputs/(s+'.dll') for s in SIDES],inputs/'inputs.bin',index,index%6,raw]
        start=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
        with (output/f'{index}.log').open('xb') as log:p=subprocess.Popen(list(map(str,args)),cwd=ROOT,stdout=log,stderr=subprocess.STDOUT);code=p.wait()
        row=dict(index=index,pid=p.pid,command=list(map(str,args)),exit_code=code,started_utc=start,completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick)
        launches.append(row);save(output/f'{index}.launch.json',row);require(code==0,'Native process failed; preserve batch')
        with raw.open('rb') as src,gzip.open(raw.with_suffix('.bin.gz'),'wb') as dst:shutil.copyfileobj(src,dst)
        raw.unlink();print('Completed native process',index,p.pid,flush=True)
    save(output/'launches.json',dict(plan_sha256=sha(output/'plan.json'),launches=launches))


def verify_timing(output):
    plan,launches=read(output/'plan.json'),read(output/'launches.json');recorded=Path(plan['recorded_directory'])
    require(plan['policy']==policy() and plan['cases']==cases(),'Fixed policy and complete independent oracle')
    require(set(plan['input_sha256'])=={'before.dll','after.dll','rust.dll','host.exe','inputs.bin'},'Exact timing input set')
    for name,digest in plan['input_sha256'].items():require(sha(output/'inputs'/name)==digest,'Actual timing input '+name)
    require((output/'inputs/inputs.bin').read_bytes()==bundle(),'All independent complete inputs and expected arrays')
    require(launches['plan_sha256']==sha(output/'plan.json') and len(launches['launches'])==7,'Exact launch inventory')
    images={s:BASE.PE.image(output/'inputs'/(s+'.dll')) for s in SIDES};host_ranges,_=BASE.PE.image(output/'inputs/host.exe')
    pids=set();timed=0;durations=[];all_times=[];metadata=[];previous=None;short=[]
    for index,launch in enumerate(launches['launches']):
        command=[str(recorded/'inputs/host.exe'),*[str(recorded/'inputs'/(s+'.dll')) for s in SIDES],str(recorded/'inputs/inputs.bin'),str(index),str(index%6),str(recorded/f'{index}.bin')]
        require(read(output/f'{index}.launch.json')==launch and (launch['index'],launch['command'],launch['exit_code'])==(index,command,0),'Actual native invocation')
        start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
        require((previous is None or previous<=start) and start<end and launch['elapsed_seconds']>0,'Sequential independent processes');previous=end
        with gzip.open(output/f'{index}.bin.gz','rb') as stream:
            require(stream.read(8)==b'UTFTR204','Native binary magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata length');meta=json.loads(stream.read(size));metadata.append(meta)
            require((meta['Carrier'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'])==('Native',index,ORDERS[index%6],8,12),'Native process policy')
            require(meta['AffinityMask']==4 and meta['PreviousAffinityMask']&4==4,'Actual thread affinity')
            require(meta['PID']==launch['pid'] and meta['PID'] not in pids and meta['TID']>0,'Unique actual process');pids.add(meta['PID'])
            created=meta['ProcessCreationFileTime']/10000000-11644473600;require(start.timestamp()-.2<=created<=end.timestamp(),'Actual process creation')
            require(meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'Native carrier and QPC')
            require(meta['Host']==command[0] and meta['HostBase']>0 and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host_ranges),'Actual native batch address')
            require(len(meta['Modules'])==3 and len({m['Base'] for m in meta['Modules']})==3,'Three actually loaded modules')
            for side,module in zip(SIDES,meta['Modules']):require(module['Name']==side and module['Base']>0 and module['Path']==str(recorded/'inputs'/(side+'.dll')) and [p-module['Base'] for p in module['Exports']]==[images[side][1][n] for n in ['decode','encode']],'Actual export addresses')
            last=meta['StartQpc'];times={}
            for case,sample,side in sequence(index):
                ci,si,ki,count,begin,finish,tc,pc,first_cpu,last_cpu=ROW.unpack(stream.read(ROW.size))
                require((ci,si,ki,count)==(case,sample,side,cases()[case]['calls']),'Exact sample order and count')
                require(last<=begin<finish and tc>=0 and pc>=0 and first_cpu==last_cpu==2,'Pinned sample clocks');last=finish
                runs=struct.unpack('<I',stream.read(4))[0];require(0<runs<=count,'RLE run count');values=[struct.unpack('<iI',stream.read(8)) for _ in range(runs)]
                require(sum(n for _,n in values)==count and all(n>0 and v==0 for v,n in values) and all(a[0]!=b[0] for a,b in zip(values,values[1:])),'Every losslessly retained complete-comparison status')
                timed+=count;times[case,sample,side]=(finish-begin)/meta['Frequency'];ms=times[case,sample,side]*1000;durations.append(ms)
                if ms<1:short.append(dict(process=index,case=cases()[case]['name'],sample=sample,side=SIDES[side],ms=ms))
            require(stream.read(8)==b'UTFTREND','Native footer');count,finish=struct.unpack('<Iq',stream.read(12));require(count==42*12*3 and finish>=last and not stream.read(1),'Complete actual timing inventory');all_times.append(times)
    families={};failures=[]
    for numerator,denominator in [('after','rust'),('after','before'),('before','rust')]:
        a,b=SIDES.index(numerator),SIDES.index(denominator);rows=[]
        for case,c in enumerate(cases()):
            logs=[statistics.median(statistics.mean(math.log(t[case,s,a]/t[case,s,b]) for s in [2*p,2*p+1]) for p in range(6)) for t in all_times]
            rows.append(dict(name=c['name'],group=c['group'],**bounds(logs)))
        aggregates={group:bounds([statistics.mean(rows[i]['process_logs'][p] for i,c in enumerate(cases()) if group=='all' or group=='legacy' and c['legacy'] or c['group']==group) for p in range(7)]) for group in policy()['aggregates']}
        key=numerator+'/'+denominator;families[key]=dict(cases=rows,aggregates=aggregates)
        if numerator=='after':
            for row in rows+[dict(name=n,group=n,**r) for n,r in aggregates.items()]:
                relevant=denominator=='before' or row['group'] in ['all','legacy'];limit=1.03 if denominator=='before' else 1.10
                if relevant and row['upper']>limit:failures.append(dict(comparison=key,name=row['name'],criterion=f'upper<={limit}',actual=row['upper']))
            if denominator=='before' and aggregates['target']['upper']>=1:failures.append(dict(comparison=key,name='target',criterion='upper<1',actual=aggregates['target']['upper']))
    return dict(policy=policy(),timed_comparison_statuses=timed,timed_windows=len(durations),process_metadata=metadata,families=families,acceptance_failures=failures,short_windows=short,
                rust_case_gaps=[r['name'] for r in families['after/rust']['cases'] if r['upper']>1.25],batch_ms=dict(min=min(durations),median=statistics.median(durations),max=max(durations)))


def calibrate(before,after,host,parent,output):
    # Freeze and behavior-check both implementations before sampling A/A.
    with zipfile.ZipFile(parent) as archive:
        for n in ['Utf8.sp','UtfTranscoder.sp']:require(archive.read('lib/Sharpest.Text/'+n)==(before/'source'/n).read_bytes(),'Actual Git parent library '+n)
    a=BASE.STUDY.verify(before,before/'source');b=BASE.STUDY.verify(after)
    output.mkdir(parents=True,exist_ok=False);frozen=output/'frozen';frozen.mkdir();shutil.copy2(parent,frozen/'parent.zip')
    for name,p in [('before.dll',before/'sharpest-o2.dll'),('after.dll',after/'sharpest-o2.dll'),('rust.dll',before/'rust_o2.dll'),('host.exe',host)]:shutil.copy2(p,frozen/name)
    for side,study in [('before',before),('after',after)]:shutil.copytree(study/'source',frozen/side)
    protocols=['compare.py','compare-host.rs','timing.py','study.py','Kernels.sp','reference.rs']
    save(output/'calibration-plan.json',dict(policy=policy(),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),before_correctness=a,after_correctness=b,
        source_sha256={n:sha(Path(__file__).parent/n) for n in protocols},frozen_sha256={p.relative_to(frozen).as_posix():sha(p) for p in frozen.rglob('*') if p.is_file()}))
    measure(frozen/'before.dll',frozen/'before.dll',frozen/'rust.dll',frozen/'host.exe',output/'timing')


def verify_calibration(output):
    plan=read(output/'calibration-plan.json');require(plan['policy']==policy(),'Fixed calibration policy')
    require(set(plan['source_sha256'])=={'compare.py','compare-host.rs','timing.py','study.py','Kernels.sp','reference.rs'},'Exact protocol source inventory')
    require(set(plan['frozen_sha256'])=={'before.dll','after.dll','rust.dll','host.exe','parent.zip'}|{side+'/'+name for side in ['before','after'] for name in ['Kernels.sp','reference.rs','Utf8.sp','UtfTranscoder.sp']},'Exact frozen implementation inventory')
    for n,d in plan['source_sha256'].items():require(sha(Path(__file__).parent/n)==d,'Actual frozen protocol '+n)
    for n,d in plan['frozen_sha256'].items():require(sha(output/'frozen'/n)==d,'Actual frozen candidate/parent '+n)
    with zipfile.ZipFile(output/'frozen/parent.zip') as archive:
        for n in ['Utf8.sp','UtfTranscoder.sp']:require(archive.read('lib/Sharpest.Text/'+n)==(output/'frozen/before'/n).read_bytes(),'Real frozen parent library '+n)
    inputs=output/'timing/inputs'
    require((inputs/'before.dll').read_bytes()==(inputs/'after.dll').read_bytes()==(output/'frozen/before.dll').read_bytes(),'Same complete DLL bytes for A/A roles')
    for n in ['rust.dll','host.exe']:require(sha(inputs/n)==plan['frozen_sha256'][n],'Actual calibrated input '+n)
    launches=read(output/'timing/launches.json')['launches'];require(datetime.datetime.fromisoformat(plan['frozen_utc'])<=datetime.datetime.fromisoformat(launches[0]['started_utc']),'Policy and candidate frozen before A/A')
    report=verify_timing(output/'timing');family=report['families']['after/before'];failures=[]
    for row in family['cases']+[dict(name=n,**r) for n,r in family['aggregates'].items()]:
        if row['lower']<1/1.03 or row['upper']>1.03:failures.append(dict(name=row['name'],lower=row['lower'],upper=row['upper']))
    return dict(calibrated=not failures and not report['short_windows'],calibration_failures=failures,report=report)


def run(calibration,output):
    report=verify_calibration(calibration);require(report['calibrated'],'Passed same-policy A/A required; failure blocks candidate sampling')
    output.mkdir(parents=True,exist_ok=False);shutil.copytree(calibration,output/'calibration');frozen=output/'calibration/frozen'
    measure(frozen/'before.dll',frozen/'after.dll',frozen/'rust.dll',frozen/'host.exe',output/'timing')


def verify(output):
    calibration=verify_calibration(output/'calibration');require(calibration['calibrated'],'Actual passed A/A required')
    frozen=read(output/'calibration/calibration-plan.json')['frozen_sha256'];timing=read(output/'timing/plan.json')
    for n in ['before.dll','after.dll','rust.dll','host.exe']:require(timing['input_sha256'][n]==frozen[n],'Actually calibrated and frozen candidate '+n)
    previous=read(output/'calibration/timing/launches.json')['launches'][-1];first=read(output/'timing/launches.json')['launches'][0]
    require(datetime.datetime.fromisoformat(previous['completed_utc'])<=datetime.datetime.fromisoformat(first['started_utc']),'A/A completed before candidate samples')
    return verify_timing(output/'timing')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['calibrate','verify-calibration','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='calibrate':require(len(paths)==5,'calibrate <before-study> <candidate-study> <host.exe> <parent.zip> <new-directory>');calibrate(*paths)
    elif args.action=='run':require(len(paths)==2,'run <passed-calibration> <new-directory>');run(*paths)
    else:require(len(paths)==1,'verify/verify-calibration <directory>');print(json.dumps((verify if args.action=='verify' else verify_calibration)(paths[0]),indent=2))
