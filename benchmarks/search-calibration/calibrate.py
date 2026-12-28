"""Frozen dual-value search A/A qualification and Rust baseline. One fixed batch, no candidate."""
import argparse
import datetime
import importlib.util
import json
import math
import os
from pathlib import Path
import shutil
import statistics
import subprocess
import sys
import time
from functools import cache

HERE=Path(__file__).resolve().parent

def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module

BUILD=load('search_build',HERE/'study.py' if (HERE/'study.py').is_file() else HERE.parent/'index-of-any/study.py')
NATIVE=load('native_checks',HERE/'native_helpers.py' if (HERE/'native_helpers.py').is_file() else HERE.parent/'writable-exports/hot_timing.py')
require,read,save,sha=BUILD.require,BUILD.read,BUILD.save,BUILD.sha
SIDES=['a','b','rust']
SEED=0x5EED8C30
ORDERS=[[0,1,2],[2,1,0],[1,2,0],[0,2,1],[2,0,1],[1,0,2]]
FEATURES='-sse3,-ssse3,-sse4.1,-sse4.2,-avx,-avx2,-bmi,-bmi2'

@cache
def cases():
    rows=[]
    for width in [2,1]:
        for length in BUILD.LENGTHS:
            for shape in BUILD.SHAPES:
                expected=-1 if length==0 or shape=='miss' else 0 if shape in ['first','both'] else length//2 if shape=='middle' else length-1
                first=0xd800 if width==2 else 0;second=first if shape=='equal' else 0xffff if width==2 else 255
                scanned=length if expected<0 else expected+1
                rows.append(dict(width=width,length=length,shape=shape,first=first,second=second,expected=expected,
                    calls=max(256,min(2097152,67108864//max(scanned,1)))))
    return rows

def policy():
    return dict(protocol='search-aa-v1',primary='a/Rust SSE2',qualification='b/a',cases=180,family=183,comparisons=2,processes=7,samples=12,warmups=2,
        seed=SEED,affinity_mask=4,target='x86_64-pc-windows-msvc',cpu='x86-64',features=FEATURES,
        budget='clamp(64Mi/max(expected<0?length:expected+1,1),256,2Mi) calls/window, fixed before sampling; every return stored separately, at most8MiB.',
        scheduling='Six mirrored pairs; each of six three-role permutations twice per case/process. Every role occupies each position four times; each directed adjacency four times. Fixed LCG multiply-high shuffle; no independence claim.',
        checking='All7 processes, all180 cases and all12 samples at128 calls/window; every return and complete source/guards checked. Check records are not performance samples.',
        statistic='Median of six mirrored mean log ratios per process; equal-weight case means within aggregates; geometric mean across seven processes.',
        uncertainty='Exact1716 multinomial compositions, total7^7; each tail .05/(2*183*2). Nominal bootstrap Bonferroni allocation; not an exact coverage guarantee.',
        aggregates=['all180','char90','byte90'],minimum_window_ms=1,
        criterion='Two complete Sharpest DLL copies must be byte-identical. All183 b/a intervals within[1/1.03,1.03], all interval upper/lower<=1.03, and every timed window>=1ms. One fixed batch, no resampling, omission or threshold change.',
        interpretation='Report all a/Rust intervals and case uppers>1.25 even if A/A fails. Only qualified measurements can support this protocol; no optimization is tested or adopted.',
        scope='Native indirect search plus per-return i32 store, repeatedly reused source, warmed DLLs. Allocation/reset, full return/source checking and RLE serialization outside timing. No full CSV, heap/RSS, GC, startup, compile-time or full-language claim.')

def shuffled(count,state):
    values=list(range(count))
    for i in range(count-1,0,-1):
        state=(1664525*state+1013904223)&0xffffffff;j=(state*(i+1))>>32;values[i],values[j]=values[j],values[i]
    return values,state

@cache
def role_orders(index,case):
    labels,state=shuffled(3,(SEED+index*180+case)^0x9E3779B9);pairs,_=shuffled(6,state);basis=[(0,1,2),(1,2,0),(2,0,1)]
    return tuple(tuple(labels[v] for v in basis[p%3])[::(-1 if p>=3 else 1)] for p in pairs)

def sequence(index):
    require(0<=index<7,'Seven process indices');state=SEED+index
    for pair in range(6):
        order,state=shuffled(180,state)
        for case in order:
            sides=role_orders(index,case)[pair]
            for sample,roles in [(2*pair,sides),(2*pair+1,sides[::-1])]:
                for side in roles:yield case,sample,side

@cache
def weights():return NATIVE.weights()

def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(x) for x in logs),'Seven finite process log ratios')
    values=sorted((math.exp(sum(n*v for n,v in zip(parts,logs))/7),weight) for parts,weight in weights())
    count=7**7;rank=math.floor(.05/(2*183*2)*count)
    def quantile(at):
        total=0
        for value,weight in values:
            total+=weight
            if total>at:return value
        raise ValueError('Bootstrap rank')
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(rank),upper=quantile(count-rank-1),process_logs=logs)

def command(folder,args,name,env=None):
    args=list(map(str,args));started=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
    with (folder/(name+'.log')).open('xb') as log:
        process=subprocess.Popen(args,stdout=log,stderr=subprocess.STDOUT,env=env);code=process.wait()
    receipt=dict(command=args,pid=process.pid,exit_code=code,started_utc=started,
        completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick)
    if env is not None:receipt['codegen_environment']={k:env[k] for k in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES']}
    save(folder/(name+'.command.json'),receipt);require(code==0,'Command failed; retain '+str(folder/name));return receipt

def inventory(folder):return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file() and p!=folder/'manifest.json'}

def frozen(folder):require(inventory(folder)==read(folder/'manifest.json'),'Exact frozen inventory')

def invocation(inputs,index,mode,path):return list(map(str,[inputs/'host.exe',*[inputs/(side+'.dll') for side in SIDES],index,mode,path]))

def invoke(folder,index,mode):
    name=('check-' if mode=='check' else '')+str(index)
    return command(folder,invocation(folder/'inputs',index,mode,folder/(name+'.jsonl')),name)

def parse_window(row,expected,c,index,frequency,last,checking):
    calls=128 if checking else c['calls']
    require(tuple(row[k] for k in ['case','sample','side'])==expected and row['calls']==calls,'Exact sample order and call count')
    require(all(type(row[k]) is int for k in ['case','sample','side','calls','start','end','thread_cpu','process_cpu','first_cpu','last_cpu']),'Integer native observation fields')
    require(last<=row['start']<row['end'] and row['thread_cpu']>=0 and row['process_cpu']>=0 and row['first_cpu']==row['last_cpu']==2,'Pinned sample clocks')
    runs=row['returns']
    require(row['source_intact'] is True and len(runs)==1 and runs==[[c['expected'],calls]] and all(type(v) is int for v in runs[0]),'Every full return and source/guard comparison')
    seconds=(row['end']-row['start'])/frequency
    short=None if checking or seconds*1000>=1 else dict(process=index,case=expected[0],sample=expected[1],side=SIDES[expected[2]],ms=seconds*1000)
    return seconds,short

def parse_process(folder,index,checking,recorded):
    name=('check-' if checking else '')+str(index);mode='check' if checking else 'time';launch=read(folder/(name+'.command.json'))
    require(launch['command']==invocation(recorded/'inputs',index,mode,recorded/(name+'.jsonl')) and launch['exit_code']==0,'Actual native invocation')
    begin,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']);require(begin<end and launch['elapsed_seconds']>0,'Actual process interval')
    host=NATIVE.image(folder/'inputs/host.exe');images={side:NATIVE.image(folder/'inputs'/(side+'.dll')) for side in SIDES}
    times={};short=[];durations=[];calls=0
    with (folder/(name+'.jsonl')).open(encoding='utf-8') as stream:
        meta=json.loads(next(stream));require((meta['protocol'],meta['mode'],meta['index'],meta['pid'],meta['load_order'])==('search-aa-v1',mode,index,launch['pid'],ORDERS[index%6]),'Native process identity and policy')
        created=meta['creation_filetime']/10000000-11644473600
        require(begin.timestamp()-.2<=created<=end.timestamp() and meta['tid']>0,'Actual process creation')
        require(meta['clr']==[0,0,0] and meta['affinity']==4 and meta['previous_affinity']&4==4 and meta['frequency']>0 and meta['start_qpc']>0,'Native carrier affinity and QPC')
        require(meta['warmups']==(0 if checking else 2) and meta['samples']==12,'Native warmups and samples')
        require(meta['host']==str(recorded/'inputs/host.exe') and meta['host_base']>0 and any(a<=meta['batch_entry']-meta['host_base']<b for a,b in host[0]),'Actual host and batch address')
        require(len(meta['modules'])==3 and len({m['base'] for m in meta['modules']})==3,'Three distinct actual modules')
        for side,module in zip(SIDES,meta['modules']):
            require(module['role']==side and module['base']>0 and module['path']==str(recorded/'inputs'/(side+'.dll')) and
                [p-module['base'] for p in module['exports']]==[images[side][1][n] for n in ['chars','bytes']],'Actual loaded export addresses')
        last=meta['start_qpc']
        for expected in sequence(index):
            row=json.loads(next(stream));c=cases()[expected[0]];seconds,small=parse_window(row,expected,c,index,meta['frequency'],last,checking)
            times[expected]=seconds;durations.append(seconds*1000);last=row['end'];calls+=row['calls']
            if small:short.append(small)
        footer=json.loads(next(stream));require(footer['rows']==6480 and footer['end_qpc']>=last and footer['clr']==[0,0,0] and not stream.read(),'Complete native stream and footer')
    return dict(meta=meta,times=times,short=short,durations=durations,calls=calls,launch=launch)

def compiler_files(cli):return {p.name:sha(p) for p in sorted(cli.parent.iterdir()) if p.suffix in ['.dll','.json']}

def prepare(cli,folder):
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir();inputs=folder/'inputs';inputs.mkdir()
    for name in ['calibrate.py','host.rs','test_calibrate.py']:shutil.copy2(HERE/name,source/name)
    shutil.copy2(Path(BUILD.__file__),source/'study.py');shutil.copy2(Path(NATIVE.__file__),source/'native_helpers.py')
    for name in ['Kernels.sp','main.rs']:shutil.copy2(HERE.parent/'index-of-any'/name,source/name)
    compiler=compiler_files(cli);save(folder/'compiler.json',dict(cli=str(cli),files=compiler))
    rustc=Path(subprocess.check_output(['rustup','which','rustc'],text=True).strip())
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))));dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    save(folder/'tools.json',dict(rustc=str(rustc),rustc_sha256=sha(rustc),rust_version=subprocess.check_output([rustc,'-vV'],text=True),
        dotnet=subprocess.check_output(['dotnet','--info'],text=True),dumpbin=str(dumpbin),dumpbin_sha256=sha(dumpbin),target=policy()['target'],cpu='x86-64',features=FEATURES))
    env=os.environ.copy();env.update(SHARPEST_TARGET_CPU='x86-64',SHARPEST_TARGET_FEATURES=FEATURES);env.pop('SHARPEST_LLVM_PASSES',None)
    for profile,level in [('dev',0),('release',2)]:
        path=folder/profile;path.mkdir();exports=[value for name,method in zip(BUILD.NAMES,['Chars','Bytes','ScalarChars','ScalarBytes']) for value in ['--export',name+'=Search.'+method]]
        require(compiler_files(cli)==compiler,'Compiler unchanged before native build')
        command(folder,['dotnet',cli,'build-library',source/'Kernels.sp',*exports,'--profile',profile,'-o',path/'sharpest.dll'],profile+'-sharpest',env)
        require(compiler_files(cli)==compiler,'Compiler unchanged during native build')
        rust=path/'rust.dll'
        command(folder,[rustc,source/'main.rs','--edition=2024','--target='+policy()['target'],'--crate-type=cdylib','--crate-name=search_calibration',
            '-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+FEATURES,
            '--remap-path-prefix='+str(source)+'=/sharpest-search-calibration',
            f'--emit=link={rust},obj={rust.with_suffix(".obj")},llvm-ir={rust.with_suffix(".ll")},asm={rust.with_suffix(".s")}'],profile+'-rust')
        for side in ['sharpest','rust']:
            command(folder,[dumpbin,'/nologo','/disasm',path/(side+'.dll')],profile+'-'+side+'-disasm')
            command(folder,[dumpbin,'/nologo','/headers','/exports','/imports','/pdata',path/(side+'.dll')],profile+'-'+side+'-pe')
    save(folder/'correctness.json',BUILD.correctness(folder))
    for side,original in [('a','sharpest'),('b','sharpest'),('rust','rust')]:shutil.copy2(folder/'release'/(original+'.dll'),inputs/(side+'.dll'))
    args=[rustc,source/'host.rs','--edition=2024','-C','opt-level=2','-C','target-cpu=x86-64','-C','target-feature='+FEATURES]
    command(folder,[*args,'--test','-o',folder/'host-tests.exe'],'host-tests-build');command(folder,[folder/'host-tests.exe'],'host-tests')
    command(folder,[*args,'-C','panic=abort','-C','codegen-units=1','-o',inputs/'host.exe'],'host-build')
    command(folder,[dumpbin,'/nologo','/disasm',inputs/'host.exe'],'host-disasm');command(folder,[dumpbin,'/nologo','/headers','/imports',inputs/'host.exe'],'host-pe')
    save(folder/'plan.json',dict(policy=policy(),cases=cases(),recorded_directory=str(folder),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    for index in range(7):invoke(folder,index,'check');parse_process(folder,index,True,folder)
    save(folder/'manifest.json',inventory(folder))

def verify_prepared(folder):
    frozen(folder);plan=read(folder/'plan.json');require(plan['policy']==policy() and plan['cases']==cases(),'Fixed policy and full matrix')
    require(sha(folder/'source/calibrate.py')==sha(Path(__file__)) and sha(folder/'source/host.rs')==sha(HERE/'host.rs'),'Exact active and frozen verifier/host')
    require(sha(folder/'source/study.py')==sha(Path(BUILD.__file__)) and sha(folder/'source/native_helpers.py')==sha(Path(NATIVE.__file__)),'Exact reusable validation helpers')
    require((folder/'inputs/a.dll').read_bytes()==(folder/'inputs/b.dll').read_bytes()==(folder/'release/sharpest.dll').read_bytes(),'Complete byte-identical Sharpest A/A inputs')
    require((folder/'inputs/rust.dll').read_bytes()==(folder/'release/rust.dll').read_bytes(),'Exact Rust input')
    require(read(folder/'tools.json')['features']==FEATURES,'Explicit common target features')
    recorded=Path(plan['recorded_directory'])
    for profile,level in [('dev',0),('release',2)]:
        sharp=read(folder/(profile+'-sharpest.command.json'));rust=read(folder/(profile+'-rust.command.json'))
        require(sharp['exit_code']==rust['exit_code']==0 and sharp['codegen_environment']==dict(SHARPEST_TARGET_CPU='x86-64',SHARPEST_TARGET_FEATURES=FEATURES),'Actual Sharpest codegen environment')
        expected=[read(folder/'tools.json')['rustc'],str(recorded/'source/main.rs'),'--edition=2024','--target='+policy()['target'],
            '--crate-type=cdylib','--crate-name=search_calibration','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1',
            '-C','target-cpu=x86-64','-C','target-feature='+FEATURES,'--remap-path-prefix='+str(recorded/'source')+'=/sharpest-search-calibration',
            f'--emit=link={recorded/profile/"rust.dll"},obj={recorded/profile/"rust.obj"},llvm-ir={recorded/profile/"rust.ll"},asm={recorded/profile/"rust.s"}']
        require(rust['command']==expected,'Actual Rust compilation-unit target and optimization flags')
    result=BUILD.correctness(folder);require(result==read(folder/'correctness.json'),'Fresh full search return/source replay')
    checks=[parse_process(folder,index,True,Path(plan['recorded_directory'])) for index in range(7)]
    require(len({r['meta']['pid'] for r in checks})==7,'Distinct native check processes')
    require(all(datetime.datetime.fromisoformat(plan['frozen_utc'])<=datetime.datetime.fromisoformat(r['launch']['started_utc']) for r in checks),'Native checks follow frozen policy')
    require('3 passed; 0 failed' in (folder/'host-tests.log').read_text() and read(folder/'host-tests.command.json')['exit_code']==0,'Three native host model tests')
    return dict(manifest_sha256=sha(folder/'manifest.json'),correctness=result,check_calls=sum(c['calls'] for c in checks),check_windows=7*6480)

def run(prepared,folder):
    receipt=verify_prepared(prepared);folder.mkdir(parents=True,exist_ok=False);shutil.copytree(prepared,folder/'prepared');shutil.copytree(prepared/'inputs',folder/'inputs')
    NATIVE.snapshot(folder,'environment-before')
    save(folder/'plan.json',dict(policy=policy(),cases=cases(),prepared=receipt,recorded_directory=str(folder),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    for index in range(7):invoke(folder,index,'time');print('Completed native process',index,flush=True)
    NATIVE.snapshot(folder,'environment-after');save(folder/'manifest.json',inventory(folder))

def summarize(results):
    families={}
    for name,a,b in [('b/a',1,0),('a/rust',0,2)]:
        rows=[]
        for ci,c in enumerate(cases()):
            logs=[statistics.median(statistics.mean(math.log(r['times'][ci,s,a]/r['times'][ci,s,b]) for s in [2*p,2*p+1]) for p in range(6)) for r in results]
            ns={side:math.exp(statistics.mean(math.log(statistics.median(r['times'][ci,s,k] for s in range(12))/c['calls']*1e9) for r in results)) for k,side in enumerate(SIDES)}
            rows.append(dict(**c,ns_per_call=ns,**bounds(logs)))
        aggregates={name:bounds([statistics.mean(rows[i]['process_logs'][p] for i in indices) for p in range(7)]) for name,indices in
            [('all180',range(180)),('char90',range(90)),('byte90',range(90,180))]}
        families[name]=dict(cases=rows,aggregates=aggregates)
    return families

def qualification(family,short):
    failures=[];excludes=[]
    for row in family['cases']+[dict(name=n,**r) for n,r in family['aggregates'].items()]:
        identity={k:row[k] for k in ['name','width','length','shape'] if k in row}
        if row['lower']<1/1.03 or row['upper']>1.03:failures.append(dict(**identity,criterion='interval within[1/1.03,1.03]',lower=row['lower'],upper=row['upper']))
        if row['upper']/row['lower']>1.03:failures.append(dict(**identity,criterion='upper/lower<=1.03',actual=row['upper']/row['lower']))
        if not row['lower']<=1<=row['upper']:excludes.append(identity)
    return dict(qualified=not failures and not short,failures=failures,excludes_one=excludes,short_windows=short)

def verify(folder):
    frozen(folder);prepared=verify_prepared(folder/'prepared');plan=read(folder/'plan.json');require(plan['policy']==policy() and plan['cases']==cases() and plan['prepared']==prepared,'Fixed sampled policy and inputs')
    require(inventory(folder/'inputs')==inventory(folder/'prepared/inputs'),'Identical actual timed and prepared inputs')
    results=[parse_process(folder,index,False,Path(plan['recorded_directory'])) for index in range(7)]
    require(len({r['meta']['pid'] for r in results})==7,'Distinct timed processes')
    previous=datetime.datetime.fromisoformat(plan['frozen_utc'])
    for result in results:
        launch=result['launch'];start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']);require(previous<=start<end,'Sequential processes after frozen policy');previous=end
    before,after=(read(folder/(n+'.log')) for n in ['environment-before','environment-after'])
    require(datetime.datetime.fromisoformat(before['utc'])<=datetime.datetime.fromisoformat(plan['frozen_utc']) and previous<=datetime.datetime.fromisoformat(after['utc']),'Environment brackets all timing')
    for key in ['computer','memoryBytes','os','cpu','power','environment']:require(before[key]==after[key],'Stable recorded environment '+key)
    families=summarize(results);short=[s for r in results for s in r['short']];durations=[d for r in results for d in r['durations']]
    return dict(policy=policy(),qualification=qualification(families['b/a'],short),families=families,
        rust_individual_gaps=[{k:v for k,v in row.items() if k!='ns_per_call'} for row in families['a/rust']['cases'] if row['upper']>1.25],
        observed_calls=sum(r['calls'] for r in results),observed_windows=len(durations),window_ms=dict(min=min(durations),median=statistics.median(durations),max=max(durations)),
        prepared=prepared,process_metadata=[r['meta'] for r in results],environment=dict(before=before,after=after),manifest_sha256=sha(folder/'manifest.json'))

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','verify-prepared','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==2,'prepare <cli.dll> <new-directory>');prepare(*paths)
    elif args.action=='run':require(len(paths)==2,'run <prepared-directory> <new-directory>');run(*paths)
    else:require(len(paths)==1,'verify[-prepared] <directory>');print(json.dumps((verify_prepared if args.action=='verify-prepared' else verify)(paths[0]),indent=2))
