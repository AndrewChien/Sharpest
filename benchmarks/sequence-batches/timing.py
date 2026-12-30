"""One native batch with both Rust references, six roles and six A/A families."""
import argparse,datetime,importlib.util,json,math,os,shutil,statistics,struct,subprocess,sys,time
from functools import cache
from pathlib import Path
sys.dont_write_bytecode=True
HERE=Path(__file__).parent

def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module

S=load('batch_study',HERE/'study.py')
require,sha,read,save=S.require,S.sha,S.read,S.save
SIDES=['sharp-a','sharp-b','rust-a','rust-b','internal-a','internal-b']
LOADS=[[(i+j)%6 for j in range(6)] for i in range(6)]+[[5,4,3,2,1,0]]
SEED=0x2690AA10
ROW=struct.Struct('<5i4q2I')
# (numerator mode/side, denominator mode/side)
COMPARISONS={'scalar-sharp-aa':(0,1,0,0),'scalar-rust-aa':(0,3,0,2),
    'batch-sharp-aa':(1,1,1,0),'batch-rust-aa':(1,3,1,2),
    'scalar-internal-aa':(0,5,0,4),'batch-internal-aa':(1,5,1,4),
    'scalar-sharp/rust':(0,0,0,2),'batch-sharp/rust':(1,0,1,2),
    'scalar-sharp/internal':(0,0,0,4),'batch-sharp/internal':(1,0,1,4),
    'scalar-internal/rust':(0,4,0,2),'batch-internal/rust':(1,4,1,2),
    'sharp-batch/scalar':(1,0,0,0),'rust-batch/scalar':(1,2,0,2),'internal-batch/scalar':(1,4,0,4)}

def policy():
    return dict(primary='Rust internal functions with inline hints; export reuse retained',revision=2,processes=7,samples=12,warmups=2,cases=36,family=37,comparisons=15,
        seed=SEED,load_orders=LOADS,affinity=4,minimum_window_ms=1,aa_factor=1.03,maximum_result_buffer_bytes=S.LIMIT,
        calls='length=0:16777208; otherwise min(262144,max(256,8388608//length)). Fixed before measurements; no adaptive budgets.',
        schedule='Six reversal pairs from relabeled rotated [0,1,5,2,4,3] rows per case/process. Each mode has six distinct role orders, each twice; every role/position and directed adjacency occurs twice. Mode order mirrored. Multiply-high LCG permutations. Samples are not independent processes.',
        checking='All seven indices at128 calls/window, two mirrored samples and no warmups; wrong-expected native negative control. Checks excluded from timing.',
        statistic='Median of six mirrored paired log ratios in each process; geometric mean across seven processes. All aggregate equally weights all36cases.',
        uncertainty='Exact1716multinomial compositions, weights total7^7. Each tail .05/(2*37*15); nominal bootstrap Bonferroni allocation, not exact coverage guarantee.',
        qualification='Six A/A families (Sharpest, Rust export reuse, Rust internal functions; scalar and batch): every37interval within [1/1.03,1.03]; every timed window>=1ms. One frozen batch, failures retained.',
        criterion='Only if qualified, Sharpest vs BOTH Rust references each path aggregate upper<=1.10 is an exploratory runtime gate. Disclose all case uppers>1.25 for both references. No whole-language acceptance.',
        storage='One preallocated output buffer<=64MiB including eight guards. Every actual logical result checked and losslessly RLE serialized after every window; no overwriting intermediate results.',
        scope='Native Rust host, indirect scalar calls or one exported batch call, allocation/initialization/fold/free/output writes inside windows. Normal callee optimizations allowed. Scalar/batch differences include inlining and allocation effects, not pure CLR transition costs. Reset, warmup, checks, RLE and I/O excluded. No new GC, process-memory, build-time or full-language claim.')

def shuffled(n,state):
    values=list(range(n))
    for i in range(n-1,0,-1):
        state=(1664525*state+1013904223)&0xffffffff;j=(state*(i+1))>>32;values[i],values[j]=values[j],values[i]
    return values,state

def orders(index,case):
    basis=[tuple((v+r)%6 for v in [0,1,5,2,4,3]) for r in range(6)]
    labels,state=shuffled(6,(SEED+index*36+case)^0x9E3779B9);pairs,state=shuffled(6,state);rows=[]
    for pair in pairs:
        state=(1664525*state+1013904223)&0xffffffff;v=tuple(labels[r] for r in basis[pair]);rows.append(v[::-1] if state>>31 else v)
    return rows

def sequence(index,checking=False):
    require(0<=index<7,'Seven process indices');state=SEED+index
    for pair in range(1 if checking else 6):
        cases,state=shuffled(36,state)
        for case in cases:
            roles=orders(index,case)[pair]
            for mirror in range(2):
                modes=[0,1] if (case+pair+index+mirror)%2==0 else [1,0]
                for mode in modes:
                    for side in roles if mirror==0 else roles[::-1]:yield case,pair*2+mirror,mode,side

def schedule_check(rows):
    require(len(rows)==5184 and len(set(rows))==5184 and set(rows)=={(c,s,m,r) for c in range(36) for s in range(12) for m in range(2) for r in range(6)},'Complete schedule')
    for case in range(36):
        for mode in range(2):
            sets=[];positions=[[0]*6 for _ in range(6)];adjacency=[[0]*6 for _ in range(6)]
            for sample in range(12):
                roles=tuple(r for c,s,m,r in rows if (c,s,m)==(case,sample,mode));sets.append(roles)
                for pos,r in enumerate(roles):positions[r][pos]+=1
                for a,b in zip(roles,roles[1:]):adjacency[a][b]+=1
            require(len(set(sets))==6 and all(sets.count(v)==2 for v in set(sets)) and all(sets[s]==sets[s+1][::-1] for s in range(0,12,2)),'Six role orders each repeated twice with exact mirrors')
            require(all(v==2 for row in positions for v in row) and all(v==(0 if a==b else 2) for a,row in enumerate(adjacency) for b,v in enumerate(row)),'Role positions and adjacency balance')
    for at in range(0,len(rows),24):
        first,second=rows[at:at+12],rows[at+12:at+24]
        require(first[0][2]!=second[0][2] and first[6][2]!=second[6][2],'Mode order mirrored')
    return dict(windows=len(rows),distinct_per_case_mode=6,role_position_count=2,directed_adjacency_count=2)

@cache
def weights():
    def parts(left,n):
        if n==1:yield(left,);return
        for value in range(left+1):
            for tail in parts(left-value,n-1):yield(value,)+tail
    return [(p,math.factorial(7)//math.prod(math.factorial(n) for n in p)) for p in parts(7,7)]

def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(v) for v in logs),'Seven finite process log ratios')
    values=sorted((math.exp(sum(n*v for n,v in zip(p,logs))/7),w) for p,w in weights())
    def quantile(rank):
        count=0
        for value,w in values:
            count+=w
            if count>rank:return value
        raise ValueError('Bootstrap rank')
    tail=.05/(2*37*len(COMPARISONS))
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(tail*7**7)),upper=quantile(math.ceil((1-tail)*7**7)-1),process_logs=logs)

def qualify(families,short):
    failed=[dict(comparison=k,name=row['name'],lower=row['lower'],upper=row['upper']) for k,f in families.items() if k.endswith('-aa') for row in f['cases']+[dict(name='all',**f['all'])] if row['lower']<1/1.03 or row['upper']>1.03]
    return dict(qualified=not failed and not short,aa_failed=failed,short_windows=short)

def summarize(processes):
    families={}
    for name,(nm,ns,dm,ds) in COMPARISONS.items():
        logs=[[statistics.median([(math.log(p[c,2*j,nm,ns])-math.log(p[c,2*j,dm,ds])+math.log(p[c,2*j+1,nm,ns])-math.log(p[c,2*j+1,dm,ds]))/2 for j in range(6)]) for c in range(36)] for p in processes]
        families[name]=dict(cases=[dict(name=c['name'],**bounds([p[i] for p in logs])) for i,c in enumerate(S.cases())],all=bounds([statistics.mean(p) for p in logs]))
    return families

def image_helper(output):return load('scan_pe',output/'source/image-helper.py')

def parse(path,launch,recorded,index,checking=False,pe=None):
    mode='check' if checking else 'time';output=recorded.parent/(f'check-{index}.bin' if checking else f'{index}.bin')
    args=list(map(str,[recorded/'host.exe',*[recorded/(s+'.dll') for s in SIDES],recorded/'inputs.bin',index,mode,output]))
    require([launch[k] for k in ['index','command','exit_code']]==[index,args,0],'Actual native invocation')
    begin,end=[datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']]
    require(begin<end and launch['elapsed_seconds']>0 and 0<launch['qpc_before']<launch['qpc_after'] and launch['frequency']>0,'Actual launch clocks')
    pe=pe or image_helper(path.parent);actual=path.parent/'inputs';images={s:pe.image(actual/(s+'.dll')) for s in SIDES};host=pe.image(actual/'host.exe')[0]
    def exact(f,n):
        value=f.read(n);require(len(value)==n,'Complete binary record');return value
    times={};durations=[];short=[];total=0
    with path.open('rb') as f:
        require(exact(f,8)==b'SCANB269','Binary magic');size=struct.unpack('<I',exact(f,4))[0];require(0<size<100000,'Bounded metadata');meta=json.loads(exact(f,size))
        require([meta[k] for k in ['Carrier','Index','Testing','Warmups','Samples','LoadOrder']]==['Native',index,checking,0 if checking else 2,2 if checking else 12,LOADS[index]],'Native protocol')
        require(meta['PID']==launch['pid'] and meta['PID']>0 and meta['TID']>0,'Actual process identity')
        created=meta['Creation']/1e7-11644473600
        require(begin.timestamp()-.01<=created<=end.timestamp(),'Actual process creation time')
        require(meta['Frequency']==launch['frequency'] and launch['qpc_before']<=meta['Start']<launch['qpc_after'],'Actual QPC span/frequency')
        require(meta['Affinity']==4 and meta['PreviousAffinity']&4==4 and meta['Clr']==[0,0,0],'Native carrier and affinity')
        require(meta['Host']==args[0] and meta['HostBase']>0 and len(meta['Loops'])==len(set(meta['Loops']))==2 and all(any(a<=p-meta['HostBase']<b for a,b in host) for p in meta['Loops']),'Actual host loop addresses')
        require(len(meta['Modules'])==6 and len({m['Base'] for m in meta['Modules']})==6 and meta['Output']>0 and meta['Output']%4==0,'Six modules and aligned output')
        for side,m in zip(SIDES,meta['Modules']):
            require(m['Base']>0 and m['Path']==str(recorded/(side+'.dll')),'Actual loaded module path/base')
            for key,names in [('Scalars',S.NAMES),('Batches',[n+'_batch' for n in S.NAMES])]:
                require([v-m['Base'] for v in m[key]]==[images[side][1][n] for n in names] and all(any(a<=v-m['Base']<b for a,b in images[side][0]) for v in m[key]),'Actual native export addresses')
        last=meta['Start']
        for ci,si,mi,ki in sequence(index,checking):
            case,sample,mode,side,calls,start,finish,tc,pc,first,last_cpu=ROW.unpack(exact(f,ROW.size));c=S.cases()[ci];expected_calls=128 if checking else c['calls']
            require((case,sample,mode,side,calls)==(ci,si,mi,ki,expected_calls),'Exact sample inventory/order/budget')
            require(last<=start<=finish<=launch['qpc_after'] and (checking or start<finish) and tc>=0 and pc>=0 and first==last_cpu==2,'Pinned monotonic sample clocks');last=finish
            require(max(tc,pc)/1e7<=launch['elapsed_seconds']+.1,'CPU time bounded by external process interval')
            n=struct.unpack('<I',exact(f,4))[0];require(n==1,'Canonical full actual RLE stream')
            value,count=struct.unpack('<iI',exact(f,8));require(value==c['expected'] and count==calls,'Every actual logical result')
            require(struct.unpack('<8i',exact(f,32))==(0x5A5A5A5A,)*8,'Both complete guards')
            seconds=(finish-start)/meta['Frequency'];times[case,sample,mode,side]=seconds;durations.append(seconds*1000);total+=calls
            if not checking and seconds*1000<1:short.append(dict(process=index,case=c['name'],sample=sample,mode=mode,side=SIDES[side],ms=seconds*1000))
        require(exact(f,8)==b'ENDSB269','Completed native footer');rows,finish,restored=struct.unpack('<IqQ',exact(f,20))
        require(rows==len(times) and last<=finish<=launch['qpc_after'] and restored==meta['PreviousAffinity'] and not f.read(1),'Complete inventory, affinity restoration and EOF')
    return dict(meta=meta,times=times,durations=durations,short=short,total=total)

def qpc():
    import ctypes
    v=ctypes.c_int64();require(ctypes.windll.kernel32.QueryPerformanceCounter(ctypes.byref(v))!=0,'Parent QPC');return v.value

def frequency():
    import ctypes
    v=ctypes.c_int64();require(ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(v))!=0,'Parent QPC frequency');return v.value

def input_inventory(inputs):return {p.name:sha(p) for p in sorted(inputs.iterdir()) if p.is_file()}

def invoke(inputs,index,mode,path,negative=False):
    args=list(map(str,[inputs/'host.exe',*[inputs/(s+'.dll') for s in SIDES],inputs/('wrong.bin' if negative else 'inputs.bin'),index,mode,path]))
    before=input_inventory(inputs);start=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter();start_qpc=qpc()
    with path.with_suffix('.log').open('xb') as log:
        process=subprocess.Popen(args,stdout=log,stderr=subprocess.STDOUT,cwd=S.ROOT);code=process.wait()
    record=dict(index=index,command=args,pid=process.pid,exit_code=code,started_utc=start,completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
        elapsed_seconds=time.perf_counter()-tick,qpc_before=start_qpc,qpc_after=qpc(),frequency=frequency(),inputs_before=before,inputs_after=input_inventory(inputs))
    save(path.with_suffix('.launch.json'),record);require(record['inputs_before']==record['inputs_after'],'Stable actual launch inputs')
    require(code!=0 if negative else code==0,'Native control/run failed; preserve batch')
    return record

ENVIRONMENT=r'''
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[System.Text.UTF8Encoding]::new($false)
$os=Get-CimInstance Win32_OperatingSystem
[ordered]@{
 utc=[DateTime]::UtcNow.ToString('o')
 os=@($os | Select-Object Caption,Version,BuildNumber,LastBootUpTime)
 cpu=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed)
 memoryBytes=(Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory
 power=@(& powercfg /getactivescheme)
 processes=@(Get-Process | Select-Object Id,ProcessName,CPU,WorkingSet64)
} | ConvertTo-Json -Depth 5 -Compress
'''

def snapshot(output,name):
    S.command(output,['powershell','-NoProfile','-NonInteractive','-Command',ENVIRONMENT],name)
    data=read(output/name);require(data['cpu'] and data['power'] and data['processes'],'Actual read-only machine/power/process snapshot')

def run(study,output):
    require(os.name=='nt','Windows native study');S.verify(study);output.mkdir(parents=True,exist_ok=False);inputs=output/'inputs';inputs.mkdir();source=output/'source';source.mkdir()
    for name in ['study.py','timing.py','native-host.rs','image-helper.py','README.md','test_protocol.py']:shutil.copy2(study/'source'/name,source/name)
    require(sha(Path(__file__))==sha(source/'timing.py'),'Exact prepared timing script')
    for role,name in zip(SIDES,['sharpest-o2','sharpest-o2','rust_o2','rust_o2','rust_internal_o2','rust_internal_o2']):shutil.copy2(study/(name+'.dll'),inputs/(role+'.dll'))
    shutil.copy2(study/'native-host.exe',inputs/'host.exe');(inputs/'inputs.bin').write_bytes(S.bundle())
    wrong=bytearray(S.bundle());struct.pack_into('<i',wrong,24,S.cases()[0]['expected']^1);(inputs/'wrong.bin').write_bytes(wrong)
    save(output/'plan.json',dict(policy=policy(),cases=S.cases(),recorded_directory=str(output),input_sha256=input_inventory(inputs),
        prepared_manifest_sha256=sha(study/'manifest.json'),source_sha256={p.name:sha(p) for p in source.iterdir()},schedules=[schedule_check(list(sequence(i))) for i in range(7)]))
    snapshot(output,'before.json')
    for index in range(7):
        path=output/f'check-{index}.bin';launch=invoke(inputs,index,'check',path);parse(path,launch,inputs,index,True)
    path=output/'wrong.bin';invoke(inputs,0,'check',path,negative=True)
    require('Every logical result must match' in path.with_suffix('.log').read_text(encoding='utf-8',errors='replace'),'Actual wrong-expected negative control')
    for index in range(7):
        path=output/f'{index}.bin';launch=invoke(inputs,index,'time',path);parse(path,launch,inputs,index)
    snapshot(output,'after.json');save(output/'report.json',analyze(output));save(output/'manifest.json',S.inventory(output))

def analyze(output):
    plan=read(output/'plan.json');inputs=output/'inputs';recorded=Path(plan['recorded_directory'])/'inputs'
    require(plan['policy']==policy() and plan['cases']==S.cases(),'Frozen premeasurement policy and inputs')
    require(plan['input_sha256']==input_inventory(inputs) and (inputs/'inputs.bin').read_bytes()==S.bundle(),'Full input identity')
    require(set(plan['input_sha256'])=={s+'.dll' for s in SIDES}|{'host.exe','inputs.bin','wrong.bin'},'Exact measurement input names')
    require(all(sha(inputs/(SIDES[i]+'.dll'))==sha(inputs/(SIDES[i+1]+'.dll')) for i in [0,2,4]),'Three complete byte-identical A/A pairs')
    require(plan['source_sha256']=={p.name:sha(p) for p in (output/'source').iterdir()},'Full frozen source identity')
    require(plan['schedules']==[schedule_check(list(sequence(i))) for i in range(7)],'Independent balanced schedules')
    wrong=bytearray(S.bundle());struct.pack_into('<i',wrong,24,S.cases()[0]['expected']^1);require((inputs/'wrong.bin').read_bytes()==wrong,'Exact negative input')
    negative=read(output/'wrong.launch.json');expected_args=list(map(str,[recorded/'host.exe',*[recorded/(s+'.dll') for s in SIDES],recorded/'wrong.bin',0,'check',recorded.parent/'wrong.bin']))
    require(negative['command']==expected_args and negative['pid']>0 and negative['exit_code']!=0 and negative['inputs_before']==negative['inputs_after']==plan['input_sha256'],'Actual negative invocation')
    require('Every logical result must match' in (output/'wrong.log').read_text(encoding='utf-8',errors='replace') and (output/'wrong.bin').read_bytes()[-28:-20]!=b'ENDSB269','Actual native refusal of wrong expected')
    processes=[];checks=[]
    for checking,collection in [(True,checks),(False,processes)]:
        for index in range(7):
            path=output/(f'check-{index}.bin' if checking else f'{index}.bin');launch=read(path.with_suffix('.launch.json'))
            require(launch['inputs_before']==launch['inputs_after']==plan['input_sha256'],'Actual pre/post launch hashes')
            collection.append(parse(path,launch,recorded,index,checking))
    require(len({(p['meta']['PID'],p['meta']['Creation']) for p in checks+processes})==14,'Fourteen independent successful native processes')
    families=summarize([p['times'] for p in processes]);short=[v for p in processes for v in p['short']];qualification=qualify(families,short)
    return dict(policy=policy(),performance_acceptance=False,qualification=qualification,families=families,
        rust_exploratory_gate={path:qualification['qualified'] and all(families[path+'-sharp/'+reference]['all']['upper']<=1.10 for reference in ['rust','internal']) for path in ['scalar','batch']},
        rust_over_1_25={path+'-sharp/'+reference:[r for r in families[path+'-sharp/'+reference]['cases'] if r['upper']>1.25] for path in ['scalar','batch'] for reference in ['rust','internal']},
        timed_windows=sum(len(p['times']) for p in processes),check_windows=sum(len(p['times']) for p in checks),
        logical_results=sum(p['total'] for p in processes),check_results=sum(p['total'] for p in checks),
        duration_ms=dict(minimum=min(v for p in processes for v in p['durations']),maximum=max(v for p in processes for v in p['durations'])),
        note='Runtime ratios remain diagnostic when qualification fails. No new production candidate or GC comparison; Rust remains primary.')

def verify(output):
    S.check_inventory(output);require(sha(Path(__file__))==sha(output/'source/timing.py') and sha(HERE/'study.py')==sha(output/'source/study.py'),'Exact replay verifiers')
    report=analyze(output);require(read(output/'report.json')==report,'Complete recomputation of all samples and statistics');return report

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='run':require(len(paths)==2,'run <prepared-study> <new-output>');run(*paths)
    else:require(len(paths)==1,'verify <output>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
