"""Diagnose sequence loops with .NET 10 JIT, NativeAOT, natural GC and ArrayPool."""
from pathlib import Path
import argparse,datetime,gzip,hashlib,importlib.util,json,math,os,platform,shutil,statistics,struct,subprocess,sys,time
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[3]
BASE=ROOT/'benchmarks/sequence-loop-bounds'
ROW=struct.Struct('<iiiiqqqqiiii')
FOOT=struct.Struct('<qiiiq')
SIDES=['sharpest','rust','dotnet-direct','dotnet-pooled']
NAMES=['forward','reverse','countdown','span_reverse','span_countdown','control']

def policy():
    return {'processes':7,'warmups':8,'samples':12,'cases':36,
        'calls':'same frozen input and call counts as sequence-loop-bounds/study.py',
        'sides':SIDES,'randomization':'fixed per-process LCG Fisher-Yates, all cases and sides each sample',
        'gc':'No forced collection or NoGCRegion. Record per-window and whole-worker natural collection counts, pauses and allocated bytes.',
        'dotnet_gate':'Per-case Sharpest/fastest JIT-or-NativeAOT implementation one-sided adjusted upper < 1; suite upper <= 0.90; 37 comparisons.'}

def save(path,value):
    with path.open('x',encoding='utf-8') as f:json.dump(value,f,ensure_ascii=False,indent=2);f.write('\n')

def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module

PE=load('native_image_and_bootstrap',ROOT/'benchmarks/interface-borrows/timing/measure.py')
TIMING=load('sequence_timing',BASE/'timing.py')

def require(ok,message):
    if not ok:raise ValueError(message)

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))

def sequence(index):
    state=(0x7A11C0DE+index)&0xffffffff
    def shuffled(count):
        nonlocal state
        values=list(range(count))
        for i in range(count-1,0,-1):
            state=(state*1664525+1013904223)&0xffffffff;j=state%(i+1);values[i],values[j]=values[j],values[i]
        return values
    for sample in range(12):
        for case in shuffled(36):
            for side in shuffled(4):yield case,sample,side

def launch(carrier,host_dir,sharpest,rust,output):
    require(carrier in ('jit-pgo','nativeaot'),'Unknown .NET carrier')
    require(not output.exists(),'Output directory must be new')
    host_dir=host_dir.resolve();sharpest=sharpest.resolve();rust=rust.resolve()
    require(host_dir.is_dir() and sharpest.is_file() and rust.is_file(),'Missing frozen inputs')
    output.mkdir(parents=True);inputs=output/'inputs';inputs.mkdir()
    shutil.copytree(host_dir,inputs/'host')
    shutil.copyfile(sharpest,inputs/'sharpest.dll');shutil.copyfile(rust,inputs/'rust.dll')
    (inputs/'inputs.bin').write_bytes(TIMING.bundle())
    host=inputs/'host'/'ManagedJit.dll' if carrier=='jit-pgo' else inputs/'host'/'ManagedAot.exe'
    require(host.is_file(),'Expected JIT DLL or NativeAOT executable in host directory')
    files=[p for p in inputs.rglob('*') if p.is_file()]
    plan={'carrier':carrier,'system':{'platform':platform.platform(),'machine':platform.machine(),
        'processor':platform.processor(),'cpu_count':os.cpu_count()},
        'dotnet_info':subprocess.check_output(['dotnet','--info'],text=True,errors='replace'),
        'policy':policy(),
        'qualification':'diagnostic-only; no A/A qualification, no standalone native timing, carriers run in separate batches',
        'host_dir':str(host_dir),'recorded_directory':str(output.resolve()),
        'input_sha256':{str(p.relative_to(inputs)):sha(p) for p in files}}
    with (output/'plan.json').open('x',encoding='utf-8') as f:json.dump(plan,f,ensure_ascii=False,indent=2);f.write('\n')
    env=os.environ.copy()
    for key in list(env):
        if key.upper().startswith(('COMPLUS_','DOTNET_')):env.pop(key)
    if carrier=='jit-pgo':env.update({'DOTNET_TieredCompilation':'1','DOTNET_TieredPGO':'1','DOTNET_ReadyToRun':'0','DOTNET_QuickJit':'1','DOTNET_QuickJitForLoops':'1'})
    launches=[];previous=None
    for index in range(7):
        raw=output/f'{index}.bin';record=inputs/f'{index}.bin'
        command=[str(host),carrier,str(inputs/'sharpest.dll'),str(inputs/'rust.dll'),str(inputs/'inputs.bin'),str(index),str(index%2),str(record)]
        if carrier=='jit-pgo':command=[shutil.which('dotnet') or 'dotnet',*command]
        started=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
        with raw.open('xb') as log:process=subprocess.Popen(command,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,env=env);code=process.wait()
        completed=datetime.datetime.now(datetime.timezone.utc).isoformat();launches.append({'index':index,'pid':process.pid,'command':command,'exit_code':code,
            'started_utc':started,'completed_utc':completed,'elapsed_seconds':time.perf_counter()-tick})
        save(output/f'launch-{index}.json',launches[-1])
        require(code==0,'Worker failed; preserve the full batch, launch identity and logs')
        with record.open('rb') as source,gzip.open(record.with_suffix('.bin.gz'),'wb',compresslevel=6) as target:shutil.copyfileobj(source,target)
        record.unlink();print(f'Completed {carrier} worker {index}, pid {process.pid}',flush=True)
        if previous is not None:require(datetime.datetime.fromisoformat(started)>=previous,'Workers must run sequentially')
        previous=datetime.datetime.fromisoformat(completed)
    with (output/'launches.json').open('x',encoding='utf-8') as f:json.dump({'plan_sha256':sha(output/'plan.json'),'launches':launches},f,ensure_ascii=False,indent=2);f.write('\n')

def bounds(logs,tests=37):
    require(len(logs)==7 and all(math.isfinite(v) for v in logs),'Seven finite paired process ratios')
    require(type(tests) is int and tests>0,'Positive comparison family size')
    values=sorted((math.exp(sum(n*v for n,v in zip(parts,logs))/7),weight) for parts,weight in PE.REFERENCE.weights())
    def quantile(rank):
        seen=0
        for value,weight in values:
            seen+=weight
            if seen>rank:return value
        raise ValueError('Bootstrap weighted rank')
    alpha=.05/tests
    return {'ratio':math.exp(statistics.mean(logs)),'lower':quantile(math.floor(alpha*7**7)),
            'upper':quantile(math.ceil((1-alpha)*7**7)-1),'process_logs':logs}

def read_batch(directory,identities,expected_cases):
    plan=read(directory/'plan.json');launches=read(directory/'launches.json');carrier=plan['carrier']
    require(carrier in ('jit-pgo','nativeaot') and plan['policy']==policy(),'Fixed complete carrier policy')
    require(launches['plan_sha256']==sha(directory/'plan.json') and len(launches['launches'])==7,'Seven fixed workers and plan identity')
    inventory={str(p.relative_to(directory/'inputs')) for p in (directory/'inputs').rglob('*') if p.is_file() and p.name not in {f'{i}.bin.gz' for i in range(7)}}
    require(set(plan['input_sha256'])==inventory and {'inputs.bin','sharpest.dll','rust.dll'}<=inventory,'Exact frozen input inventory')
    for relative,digest in plan['input_sha256'].items():require(sha(directory/'inputs'/relative)==digest,'Frozen input changed: '+relative)
    require((directory/'inputs'/'inputs.bin').read_bytes()==TIMING.bundle(),'Canonical complete task input')
    case_by_index={i:c for i,c in enumerate(expected_cases)};measures=[];previous=None;recorded=Path(plan['recorded_directory'])
    for index,launch_info in enumerate(launches['launches']):
        record=directory/'inputs'/f'{index}.bin.gz';start=datetime.datetime.fromisoformat(launch_info['started_utc']);end=datetime.datetime.fromisoformat(launch_info['completed_utc'])
        elapsed=launch_info['elapsed_seconds']
        require(launch_info['index']==index and launch_info['exit_code']==0 and start<end and math.isfinite(elapsed) and elapsed>0 and (previous is None or previous<=start),'Actual sequential launch')
        require(abs((end-start).total_seconds()-elapsed)<2,'Consistent worker wall clocks');previous=end
        host=recorded/'inputs'/'host'/('ManagedJit.dll' if carrier=='jit-pgo' else 'ManagedAot.exe')
        require(str(host.relative_to(recorded/'inputs')) in inventory,'Frozen host executable')
        tail=[str(host),carrier,str(recorded/'inputs'/'sharpest.dll'),str(recorded/'inputs'/'rust.dll'),str(recorded/'inputs'/'inputs.bin'),str(index),str(index%2),str(recorded/'inputs'/f'{index}.bin')]
        command=launch_info['command'];require(command[1:]==tail if carrier=='jit-pgo' else command==tail,'Actual worker command')
        if carrier=='jit-pgo':require(Path(command[0]).name.lower()=='dotnet.exe','Actual .NET host')
        with gzip.open(record,'rb') as f:
            require(f.read(8)==b'LOOPNET1','Record magic');size=struct.unpack('<i',f.read(4))[0];require(0<size<10000,'Metadata length');meta=json.loads(f.read(size))
            require((meta['Carrier'],meta['ProcessIndex'],meta['LoadOrder'],meta['Architecture'],meta['ServerGc'])==(carrier,index,index%2,'X64',False),'Actual .NET carrier policy')
            identity=(meta['Pid'],meta['ProcessStartedUtc'])
            require(type(meta['Pid']) is int and meta['Pid']>0 and meta['Pid']==launch_info['pid'] and identity not in identities,'Unique actual worker identity');identities.add(identity)
            require(meta['RuntimeVersion']=='10.0.10' and meta['FrameworkDescription']=='.NET 10.0.10','Pinned .NET 10.0.10 runtime')
            created=datetime.datetime.fromisoformat(meta['ProcessStartedUtc'])
            require(start-datetime.timedelta(seconds=1)<=created<=end+datetime.timedelta(seconds=1),'Actual worker creation time')
            if carrier=='jit-pgo':require((meta['TieredCompilation'],meta['TieredPgo'],meta['ReadyToRun'])==('1','1','0'),'Actual JIT PGO settings')
            else:require(meta['TieredCompilation'] is None and meta['TieredPgo'] is None and meta['ReadyToRun'] is None,'NativeAOT carrier environment')
            require(meta['SharpestSha256']==plan['input_sha256']['sharpest.dll'] and meta['RustSha256']==plan['input_sha256']['rust.dll'],'Loaded library identities')
            frequency=meta['Frequency'];require(type(frequency) is int and frequency>0,'QPC frequency');times={};sample_gc={side:{'allocated_bytes':0,'pause_ticks':0,'collections':[0,0,0]} for side in range(4)};last=None;first=None;timed_returns=0
            for ci,si,side in sequence(index):
                raw=f.read(ROW.size);require(len(raw)==ROW.size,'Truncated sample');ci2,si2,side2,calls,begin,finish,allocated,pause,g0,g1,g2,runs=ROW.unpack(raw)
                c=case_by_index[ci]
                require((ci2,si2,side2,calls,runs)==(ci,si,side,c['Calls'],1),'Sample order and exact input')
                require(begin<finish and allocated>=0 and pause>=0 and min(g0,g1,g2)>=0 and (last is None or begin>=last),'Valid clocks and GC counters');last=finish
                if first is None:first=begin
                value,run_calls=struct.unpack('<ii',f.read(8));require(value==c['Expected'] and run_calls==calls,'Complete output batch and independent oracle')
                times[ci,si,side]=(finish-begin)/frequency
                timed_returns+=calls
                record=sample_gc[side];record['allocated_bytes']+=allocated;record['pause_ticks']+=pause
                record['collections'][0]+=g0;record['collections'][1]+=g1;record['collections'][2]+=g2
            require(f.read(8)==b'OUTRTEND','Worker footer');rows=struct.unpack('<i',f.read(4))[0];finish=struct.unpack('<q',f.read(8))[0]
            tail=FOOT.unpack(f.read(FOOT.size));require(rows==36*12*4 and finish>=last and not f.read(1),'Complete record footer')
            all_gc={'allocated_bytes':tail[0],'collections':list(tail[1:4]),'pause_ticks':tail[4]}
            require(all(x>=0 for x in all_gc['collections']) and all_gc['allocated_bytes']>=0 and all_gc['pause_ticks']>=0,'Whole-worker GC metrics')
            require((finish-first)/frequency<=elapsed+.1,'Recorded timing fits actual worker lifetime')
            for key in ('allocated_bytes','pause_ticks'):
                require(sum(x[key] for x in sample_gc.values())<=all_gc[key],'Window counters fit whole-worker '+key)
            for generation in range(3):
                require(sum(x['collections'][generation] for x in sample_gc.values())<=all_gc['collections'][generation],'Window collections fit whole-worker counts')
            require(all_gc['pause_ticks']/10000000<=elapsed+.1,'GC pauses fit actual worker lifetime')
            measures.append({'times':times,'sample_gc':sample_gc,'all_gc':all_gc,'metadata':meta,'timed_returns':timed_returns})
    return carrier,measures

def verify(jit_directory,aot_directory):
    expected_cases=TIMING.cases();identities=set();batches={}
    for directory in (jit_directory,aot_directory):
        carrier,measures=read_batch(directory.resolve(),identities,expected_cases)
        require(carrier not in batches,'No duplicate carrier directory');batches[carrier]=measures
    require(set(batches)=={'jit-pgo','nativeaot'},'Both JIT and NativeAOT batches are required')
    for name in ('sharpest.dll','rust.dll','inputs.bin'):
        require(sha(jit_directory/'inputs'/name)==sha(aot_directory/'inputs'/name),'Same cross-carrier native task: '+name)
    families={};failures=[]
    def per_block(data,p,ci,side):return statistics.median(data[p]['times'][ci,s,side] for s in range(12))
    # Rust remains the main code-generation comparator; these hosted families supplement its standalone native study.
    for carrier,data in batches.items():
        rows=[]
        for ci,c in enumerate(expected_cases):
            logs=[math.log(per_block(data,p,ci,0)/per_block(data,p,ci,1)) for p in range(7)]
            rows.append({'name':c['Name'],**bounds(logs)})
        aggregate=bounds([statistics.mean(row['process_logs'][p] for row in rows) for p in range(7)])
        families['sharpest/rust-in-'+carrier]={'cases':rows,'aggregate':aggregate,
            'threshold_exceedances':[{'name':row['name'],'upper':row['upper'],'limit':1.25} for row in rows if row['upper']>1.25]+(
                [{'name':'all','upper':aggregate['upper'],'limit':1.10}] if aggregate['upper']>1.10 else [])}
    net_cases=[]
    for ci,c in enumerate(expected_cases):
        logs=[];choices=[]
        for p in range(7):
            candidates=[]
            for carrier,data in batches.items():
                sharp=per_block(data,p,ci,0)
                for side in (2,3):candidates.append((per_block(data,p,ci,side),sharp,carrier,SIDES[side]))
            net,sharp,carrier,implementation=min(candidates,key=lambda x:x[0])
            logs.append(math.log(sharp/net));choices.append({'carrier':carrier,'implementation':implementation})
        row={'name':c['Name'],'choices':choices,**bounds(logs)};net_cases.append(row)
        if row['upper']>=1:failures.append({'case':c['Name'],'criterion':'adjusted upper < 1','actual':row['upper']})
    net_aggregate=bounds([statistics.mean(row['process_logs'][p] for row in net_cases) for p in range(7)])
    if net_aggregate['upper']>.90:failures.append({'case':'all','criterion':'adjusted upper <= 0.90','actual':net_aggregate['upper']})
    families['sharpest/fastest-dotnet']={'cases':net_cases,'aggregate':net_aggregate,'threshold_exceedances':failures}
    gc_summary={};windows={}
    for carrier,data in batches.items():
        windows[carrier]={}
        for side,name in enumerate(SIDES):
            durations=[duration*1000 for x in data for (ci,s,which),duration in x['times'].items() if which==side]
            windows[carrier][name]={'min':min(durations),'median':statistics.median(durations),'max':max(durations)}
        gc_summary[carrier]={'worker':{
            'allocated_bytes':sum(x['all_gc']['allocated_bytes'] for x in data),
            'pause_ticks':sum(x['all_gc']['pause_ticks'] for x in data),
            'collections':[sum(x['all_gc']['collections'][g] for x in data) for g in range(3)]},'sample_windows':{}}
        for side in range(4):
            gc_summary[carrier]['sample_windows'][SIDES[side]]={
                'sample_allocated_bytes':sum(x['sample_gc'][side]['allocated_bytes'] for x in data),
                'sample_pause_ticks':sum(x['sample_gc'][side]['pause_ticks'] for x in data),
                'sample_collections':[sum(x['sample_gc'][side]['collections'][g] for x in data) for g in range(3)]}
    return {'rust_primary_supplement':{k:v for k,v in families.items() if k.startswith('sharpest/rust-')},
            'dotnet_supplement':families['sharpest/fastest-dotnet'],'gc':gc_summary,
            'threshold_exceedances':failures,'sample_window_ms':windows,
            'timed_returns':sum(x['timed_returns'] for data in batches.values() for x in data),
            'qualification':{'status':'diagnostic-only','performance_acceptance':False,
                'limitations':['No A/A stability qualification or minimum timing window gate.',
                    'Both native libraries run inside .NET carriers; CLR transition costs are included.',
                    'Carriers ran in separate batches; process indices are not randomized paired time blocks.',
                    'Tiered PGO only: full-optimization non-tiered JIT is not included; JIT tier stability is unproven.',
                    'No whole-process memory, retained pool footprint or build-speed comparison.']},
            'scope':'Sequence allocation, initialization, scan and native release or naturally occurring GC. Pool rent/return included; pool storage remains live. Native allocation is excluded from GC counters.'}

def main():
    p=argparse.ArgumentParser(description=__doc__);sub=p.add_subparsers(dest='command',required=True)
    r=sub.add_parser('run');r.add_argument('carrier',choices=['jit-pgo','nativeaot']);r.add_argument('host_dir',type=Path);r.add_argument('sharpest',type=Path);r.add_argument('rust',type=Path);r.add_argument('output',type=Path)
    v=sub.add_parser('verify');v.add_argument('jit_directory',type=Path);v.add_argument('aot_directory',type=Path)
    a=p.parse_args()
    if a.command=='run':launch(a.carrier,a.host_dir,a.sharpest,a.rust,a.output.resolve())
    else:print(json.dumps(verify(a.jit_directory,a.aot_directory),ensure_ascii=False,indent=2))

if __name__=='__main__':main()
