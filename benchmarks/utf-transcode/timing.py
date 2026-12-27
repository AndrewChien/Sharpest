"""Native full-call UTF transcoding versus Rust. run/verify <paths>; no historical inputs."""
import argparse,datetime,gzip,hashlib,importlib.util,json,math,platform,shutil,statistics,struct,subprocess,sys,time
from functools import cache
from pathlib import Path
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[2]
SIDES=['sharpest','rust']
ROW=struct.Struct('<iiiiqqqqII')


def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module


STUDY=load('utf_transcoding',Path(__file__).with_name('study.py'))
PE=load('native_image_bootstrap',ROOT/'benchmarks/interface-borrows/timing/measure.py')
require,sha,read=STUDY.require,STUDY.sha,STUDY.read


def save(path,value):
    with path.open('x',encoding='utf-8') as output:json.dump(value,output,ensure_ascii=False,indent=2);output.write('\n')


@cache
def cases():
    rows=[]
    def add(name,kind,source):
        try:output=source.decode('utf-8' if kind==0 else 'utf-16-le').encode('utf-16-le' if kind==0 else 'utf-8');error=-1
        except UnicodeDecodeError as e:output=b'';error=e.start//(1 if kind==0 else 2)
        rows.append(dict(name=name,kind=kind,source=source.hex(),output=output.hex(),error=error,
                         calls=max(32,min(32768,1048576//max(1,len(source))))))
    for n in [32,4096]:
        for name,pattern in [('ascii','Sharpest\0UTF8'),('bmp','中文界'),('supplementary','😀𝄞'),('mixed','a中😀\0\ufeffe\u0301')]:
            text=pattern*n
            for kind in [0,1]:add(f'{name}-{n}-'+['decode','encode'][kind],kind,text.encode('utf-8' if kind==0 else 'utf-16-le'))
    for kind in [0,1]:add('empty-'+['decode','encode'][kind],kind,b'')
    for n in [32,4096]:
        for kind in [0,1]:
            valid=('A'*n).encode('utf-8' if kind==0 else 'utf-16-le');bad=b'\xff' if kind==0 else b'\x00\xd8'
            for name,source in [('early',bad+valid),('late',valid+bad)]:add(f'invalid-{name}-{n}-'+['decode','encode'][kind],kind,source)
    require(len(rows)==26,'Fixed complete case inventory');return rows


def bundle():
    return struct.pack('<ii',0x00870001,26)+b''.join(struct.pack('<iiiii',c['kind'],c['error'],len(bytes.fromhex(c['source']))//(1 if c['kind']==0 else 2),len(bytes.fromhex(c['output']))//(2 if c['kind']==0 else 1),c['calls'])+bytes.fromhex(c['source'])+bytes.fromhex(c['output']) for c in cases())


def policy():
    return dict(primary='Sharpest/Rust',processes=7,samples=12,warmups=8,cases=26,family=29,affinity_mask=4,
        aggregates=['all','decode','encode'],seed=0x5EED8701,
        statistic='Median of six mirrored paired log ratios per process; geometric mean across seven processes. Aggregates equally weight their own cases.',
        uncertainty='Exact 1716 multinomial compositions, weight 7^7. Each tail alpha=0.05/29 within this Rust comparison; no joint two-tail or full-language coverage.',
        criterion='Exploratory aggregate all upper<=1.10; all individual upper>1.25 disclosed. One fixed batch; no deletion or retry to pass.',
        scope='Complete strict conversion, output allocation/initialization, full in-DLL element comparison and cleanup, plus native indirect call and status store. Startup, loading, warmup, input construction, status validation/serialization excluded. No isolated conversion-only, process memory, GC, compilation or whole-language conclusion.')


def sequence(index):
    state=(policy()['seed']+index)&0xffffffff
    def shuffled(count):
        nonlocal state
        values=list(range(count))
        for i in range(count-1,0,-1):state=(1664525*state+1013904223)&0xffffffff;j=state%(i+1);values[i],values[j]=values[j],values[i]
        return values
    for pair in range(6):
        for case in shuffled(26):
            order=shuffled(2)
            for sample,sides in [(pair*2,order),(pair*2+1,list(reversed(order)))]:
                for side in sides:yield case,sample,side


def run(study,host,output):
    # This gate replays every prepared native result and checks exact production library identity.
    correctness=STUDY.verify(study)
    output.mkdir(parents=True,exist_ok=False);inputs=output/'inputs';inputs.mkdir()
    for side,name in [('sharpest','sharpest-o2.dll'),('rust','rust_o2.dll')]:shutil.copy2(study/name,inputs/(side+'.dll'))
    shutil.copy2(host,inputs/'host.exe');(inputs/'inputs.bin').write_bytes(bundle())
    sources={str(p.relative_to(ROOT)):sha(p) for p in [Path(__file__),Path(__file__).with_name('timing-host.rs'),Path(__file__).with_name('study.py'),Path(__file__).with_name('Kernels.sp'),Path(__file__).with_name('reference.rs'),ROOT/'lib/Sharpest.Text/Utf8.sp',ROOT/'lib/Sharpest.Text/UtfTranscoder.sp']}
    plan=dict(policy=policy(),cases=cases(),recorded_directory=str(output),input_sha256={p.name:sha(p) for p in inputs.iterdir()},sources=sources,
              prepared_sha256=sha(study/'prepared.json'),correctness=correctness,versions=read(study/'versions.json'),machine=platform.uname()._asdict(),
              frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat())
    save(output/'plan.json',plan);launches=[]
    for index in range(7):
        raw=output/f'{index}.bin';args=[inputs/'host.exe',inputs/'sharpest.dll',inputs/'rust.dll',inputs/'inputs.bin',index,raw]
        started=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
        with (output/f'{index}.log').open('xb') as log:process=subprocess.Popen(list(map(str,args)),cwd=ROOT,stdout=log,stderr=subprocess.STDOUT);code=process.wait()
        launches.append(dict(index=index,pid=process.pid,command=list(map(str,args)),exit_code=code,started_utc=started,
                             completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick))
        save(output/f'{index}.launch.json',launches[-1])
        require(code==0,'Native process failed; preserve batch')
        with raw.open('rb') as source,gzip.open(raw.with_suffix('.bin.gz'),'wb') as target:shutil.copyfileobj(source,target)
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
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(.05/29*7**7)),
                upper=quantile(math.ceil((1-.05/29)*7**7)-1),process_logs=logs)


def verify(output):
    plan,launches=read(output/'plan.json'),read(output/'launches.json');recorded=Path(plan['recorded_directory'])
    require(plan['policy']==policy() and plan['cases']==cases(),'Fixed policy and complete independent oracle')
    for name,digest in plan['sources'].items():require(sha(ROOT/name)==digest,'Actual measured source '+name)
    require(set(plan['input_sha256'])=={'sharpest.dll','rust.dll','host.exe','inputs.bin'},'Exact timing inputs')
    for name,digest in plan['input_sha256'].items():require(sha(output/'inputs'/name)==digest,'Actual input SHA '+name)
    require((output/'inputs/inputs.bin').read_bytes()==bundle(),'Independent full input/output reconstruction')
    require(launches['plan_sha256']==sha(output/'plan.json') and len(launches['launches'])==7,'Fixed actual launch count')
    images={side:PE.image(output/'inputs'/(side+'.dll')) for side in SIDES};host_ranges,_=PE.image(output/'inputs/host.exe')
    pids=set();timed=0;durations=[];all_times=[];metadata=[];previous=datetime.datetime.fromisoformat(plan['frozen_utc'])
    for index,launch in enumerate(launches['launches']):
        require(read(output/f'{index}.launch.json')==launch,'Actual per-process launch record')
        command=[str(recorded/'inputs/host.exe'),*[str(recorded/'inputs'/(s+'.dll')) for s in SIDES],str(recorded/'inputs/inputs.bin'),str(index),str(recorded/f'{index}.bin')]
        require((launch['index'],launch['command'],launch['exit_code'])==(index,command,0),'Actual native invocation')
        start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc'])
        require(previous<=start<end and launch['elapsed_seconds']>0,'Sequential independent processes');previous=end
        with gzip.open(output/f'{index}.bin.gz','rb') as stream:
            require(stream.read(8)==b'UTFTR203','Native binary magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata length')
            meta=json.loads(stream.read(size));metadata.append(meta)
            require((meta['Carrier'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'])==('Native',index,[0,1] if index%2==0 else [1,0],8,12),'Native process policy')
            require(meta['AffinityMask']==4 and meta['PreviousAffinityMask']&4==4,'Actual thread affinity')
            require(meta['PID']==launch['pid'] and meta['PID'] not in pids and meta['TID']>0,'Unique actual process');pids.add(meta['PID'])
            created=meta['ProcessCreationFileTime']/10000000-11644473600
            require(start.timestamp()-.2<=created<=end.timestamp(),'Actual process creation')
            require(meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'Native carrier and QPC')
            require(meta['Host']==command[0] and meta['HostBase']>0 and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host_ranges),'Actual native batch address')
            require(len(meta['Modules'])==2 and len({m['Base'] for m in meta['Modules']})==2,'Two actual loaded modules')
            for side,module in zip(SIDES,meta['Modules']):
                require(module['Name']==side and module['Path']==str(recorded/'inputs'/(side+'.dll')) and module['Base']>0 and
                        [p-module['Base'] for p in module['Exports']]==[images[side][1][n] for n in ['decode','encode']],'Actual export addresses')
            last=meta['StartQpc'];times={}
            for case,sample,side in sequence(index):
                ci,si,ki,count,begin,finish,tc,pc,first_cpu,last_cpu=ROW.unpack(stream.read(ROW.size))
                require((ci,si,ki,count)==(case,sample,side,cases()[case]['calls']),'Exact sample order and count')
                require(last<=begin<finish and tc>=0 and pc>=0 and first_cpu==last_cpu==2,'Sample clocks and pinned CPU');last=finish
                run_count=struct.unpack('<I',stream.read(4))[0];require(0<run_count<=count,'RLE run count')
                runs=[struct.unpack('<iI',stream.read(8)) for _ in range(run_count)]
                require(sum(n for _,n in runs)==count and all(n>0 and v==0 for v,n in runs),'Every timed complete-comparison status')
                require(all(a[0]!=b[0] for a,b in zip(runs,runs[1:])),'Canonical lossless runs')
                timed+=count;times[case,sample,side]=(finish-begin)/meta['Frequency'];durations.append(times[case,sample,side]*1000)
            require(stream.read(8)==b'UTFTREND','Native footer');count,finish=struct.unpack('<Iq',stream.read(12))
            require(count==26*12*2 and finish>=last and not stream.read(1),'Complete native result inventory');all_times.append(times)
    rows=[]
    for case,c in enumerate(cases()):
        logs=[statistics.median(statistics.mean(math.log(times[case,s,0]/times[case,s,1]) for s in [2*p,2*p+1]) for p in range(6)) for times in all_times]
        ns={side:math.exp(statistics.mean(math.log(statistics.median(t[case,s,k] for s in range(12))/c['calls']*1e9) for t in all_times)) for k,side in enumerate(SIDES)}
        rows.append(dict(name=c['name'],kind=c['kind'],ns_per_call=ns,**bounds(logs)))
    aggregates={group:bounds([statistics.mean(rows[i]['process_logs'][p] for i,c in enumerate(cases()) if group=='all' or c['kind']==['decode','encode'].index(group)) for p in range(7)]) for group in policy()['aggregates']}
    return dict(policy=policy(),timed_comparison_statuses=timed,process_ids=sorted(pids),cases=rows,aggregates=aggregates,
                exploratory_rust_gate_passed=aggregates['all']['upper']<=1.10,
                individual_gaps=[r['name'] for r in rows if r['upper']>1.25],
                batch_ms=dict(min=min(durations),median=statistics.median(durations),max=max(durations)),process_metadata=metadata)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='run':require(len(paths)==3,'run <prepared-study> <native-host.exe> <new-directory>');run(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
