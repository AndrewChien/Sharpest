"""One fixed candidate/parent/Rust batch with concurrent parent A/A qualification."""
import argparse
import datetime
import importlib.util
import json
import math
from pathlib import Path
import shutil
import statistics
import struct
from functools import cache

HERE=Path(__file__).resolve().parent
spec=importlib.util.spec_from_file_location('search_calibration',HERE/'calibrate.py');C=importlib.util.module_from_spec(spec);spec.loader.exec_module(C)
require,read,save,sha=C.require,C.read,C.save,C.sha
SIDES=['a','b','after','rust']
ORDERS=[[0,1,3,2],[1,2,0,3],[2,3,1,0],[3,0,2,1]]

def policy():
    return dict(protocol='search-aa-paired-v1',primary='after/Rust SSE2',protection='after/a',qualification='b/a',cases=C.cases(),
        processes=7,samples=8,warmups=2,seed=C.SEED,affinity_mask=4,cpu='x86-64',features=C.FEATURES,
        schedule='Four mirrored Williams pairs; four distinct orders each twice, each role/position twice and each directed adjacency twice. Fixed label/pair/case shuffle; not an independence guarantee.',
        budget=C.policy()['budget'],statistic='Median of four mirrored mean log ratios per process; equal-case aggregate means; geometric mean across seven processes.',
        uncertainty='Exact1716 weighted bootstrap compositions; three families of183 endpoints, each tail .05/(2*183*3). Nominal allocation, no exact coverage guarantee.',
        qualification_criteria='All183 b/a intervals within[1/1.03,1.03], every upper/lower<=1.03 and every timed window>=1ms; byte-identical complete parent DLLs.',
        adoption='A/A qualified, every after/a upper<=1.03 and every after/Rust aggregate upper<=1.10. Rust case uppers>1.25 remain listed. Full language/CSV/single-value/memory checks remain separate requirements.',
        scope=C.policy()['scope'],failure='One frozen batch. Retain every failure and short window. No resampling, removal or threshold changes.')

@cache
def role_orders(index,case):
    labels,state=C.shuffled(4,(C.SEED+index*180+case)^0x9E3779B9);pairs,_=C.shuffled(4,state)
    return tuple(tuple(labels[v] for v in ORDERS[p]) for p in pairs)

def sequence(index):
    require(0<=index<7,'Seven paired process indices');state=C.SEED+index
    for pair in range(4):
        order,state=C.shuffled(180,state)
        for case in order:
            sides=role_orders(index,case)[pair]
            for sample,roles in [(pair*2,sides),(pair*2+1,sides[::-1])]:
                for side in roles:yield case,sample,side

def invocation(inputs,index,mode,path):return list(map(str,[inputs/'host.exe',*[inputs/(side+'.dll') for side in SIDES],index,mode,path]))

def invoke(folder,index,mode):
    name=('check-' if mode=='check' else '')+str(index)
    return C.command(folder,invocation(folder/'inputs',index,mode,folder/(name+'.jsonl')),name)

def parse_window(row,expected,index,frequency,last,checking):
    # Validate the four-role identity before reusing the three-role scalar checks.
    require(all(type(row[k]) is int for k in ['case','sample','side']) and tuple(row[k] for k in ['case','sample','side'])==expected,'Exact paired sample order')
    normalized=dict(row,side=0);scalar_expected=(expected[0],expected[1],0)
    seconds,short=C.parse_window(normalized,scalar_expected,C.cases()[expected[0]],index,frequency,last,checking)
    if short:short['side']=SIDES[expected[2]]
    return seconds,short

def parse_process(folder,index,checking,recorded):
    name=('check-' if checking else '')+str(index);mode='check' if checking else 'time';launch=read(folder/(name+'.command.json'))
    require(launch['command']==invocation(recorded/'inputs',index,mode,recorded/(name+'.jsonl')) and launch['exit_code']==0,'Actual paired invocation')
    begin,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']);require(begin<end and launch['elapsed_seconds']>0,'Actual paired process interval')
    host=C.NATIVE.image(folder/'inputs/host.exe');images={s:C.NATIVE.image(folder/'inputs'/(s+'.dll')) for s in SIDES}
    times={};short=[];durations=[];calls=0
    with (folder/(name+'.jsonl')).open(encoding='utf-8') as stream:
        meta=json.loads(next(stream));require((meta['protocol'],meta['mode'],meta['index'],meta['pid'],meta['load_order'])==('search-aa-paired-v1',mode,index,launch['pid'],ORDERS[index%4]),'Paired native identity and policy')
        created=meta['creation_filetime']/10000000-11644473600
        require(begin.timestamp()-.2<=created<=end.timestamp() and meta['tid']>0,'Actual paired process creation')
        require(meta['clr']==[0,0,0] and meta['affinity']==4 and meta['previous_affinity']&4==4 and meta['frequency']>0 and meta['start_qpc']>0,'Paired native affinity and QPC')
        require(meta['warmups']==(0 if checking else 2) and meta['samples']==8,'Paired native warmups and samples')
        require(meta['host']==str(recorded/'inputs/host.exe') and meta['host_base']>0 and any(a<=meta['batch_entry']-meta['host_base']<b for a,b in host[0]),'Actual paired host and batch entry')
        require(len(meta['modules'])==4 and len({m['base'] for m in meta['modules']})==4,'Four distinct actual modules')
        for side,module in zip(SIDES,meta['modules']):
            require(module['role']==side and module['base']>0 and module['path']==str(recorded/'inputs'/(side+'.dll')) and
                [p-module['base'] for p in module['exports']]==[images[side][1][n] for n in ['chars','bytes']],'Actual paired loaded exports')
        last=meta['start_qpc']
        for expected in sequence(index):
            row=json.loads(next(stream));seconds,small=parse_window(row,expected,index,meta['frequency'],last,checking)
            if small:short.append(small)
            times[expected]=seconds;durations.append(seconds*1000);last=row['end'];calls+=row['calls']
        footer=json.loads(next(stream));require(footer['rows']==5760 and footer['end_qpc']>=last and footer['clr']==[0,0,0] and not stream.read(),'Complete paired stream/footer')
    return dict(meta=meta,times=times,short=short,durations=durations,calls=calls,launch=launch)

def text_bytes(path):
    data=path.read_bytes();pe=struct.unpack_from('<I',data,0x3c)[0];table=pe+24+struct.unpack_from('<H',data,pe+20)[0]
    for index in range(struct.unpack_from('<H',data,pe+6)[0]):
        at=table+index*40
        if data[at:at+8].rstrip(b'\0')==b'.text':
            size,start=struct.unpack_from('<II',data,at+16);return data[start:start+size]
    raise ValueError('Missing actual PE text')

def prepare(before,after,folder):
    checks={n:C.verify_prepared(p) for n,p in [('before',before),('after',after)]}
    for name in ['Kernels.sp','main.rs']:require(sha(before/'source'/name)==sha(after/'source'/name),'Identical candidate input '+name)
    require(text_bytes(before/'release/rust.dll')==text_bytes(after/'release/rust.dll'),'Identical complete Rust text control')
    require(read(before/'tools.json')==read(after/'tools.json'),'Identical recorded toolchains and target')
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir();inputs=folder/'inputs';inputs.mkdir()
    for name in ['compare.py','compare_host.rs','test_compare.py']:shutil.copy2(HERE/name,source/name)
    for path in (after/'source').iterdir():shutil.copy2(path,source/path.name)
    for name,path in [('before',before),('after',after)]:shutil.copytree(path,folder/name)
    for name,path in [('a',before/'release/sharpest.dll'),('b',before/'release/sharpest.dll'),('after',after/'release/sharpest.dll'),('rust',before/'release/rust.dll')]:shutil.copy2(path,inputs/(name+'.dll'))
    rust=read(after/'tools.json')['rustc'];args=[rust,source/'compare_host.rs','--edition=2024','-C','opt-level=2','-C','target-cpu=x86-64','-C','target-feature='+C.FEATURES]
    C.command(folder,[*args,'--test','-o',folder/'host-tests.exe'],'host-tests-build');C.command(folder,[folder/'host-tests.exe'],'host-tests')
    C.command(folder,[*args,'-C','panic=abort','-C','codegen-units=1','-o',inputs/'host.exe'],'host-build')
    dumpbin=read(after/'tools.json')['dumpbin'];C.command(folder,[dumpbin,'/nologo','/disasm',inputs/'host.exe'],'host-disasm');C.command(folder,[dumpbin,'/nologo','/headers','/imports',inputs/'host.exe'],'host-pe')
    save(folder/'plan.json',dict(policy=policy(),prepared=checks,recorded_directory=str(folder),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    for index in range(7):invoke(folder,index,'check');parse_process(folder,index,True,folder)
    save(folder/'manifest.json',C.inventory(folder))

def verify_prepared(folder):
    C.frozen(folder);plan=read(folder/'plan.json');require(plan['policy']==policy(),'Fixed paired policy')
    for name in ['compare.py','compare_host.rs','test_compare.py']:require(sha(folder/'source'/name)==sha(HERE/name),'Exact active paired source '+name)
    for name in ['before','after']:require(C.verify_prepared(folder/name)==plan['prepared'][name],'Fresh full prepared side '+name)
    require((folder/'inputs/a.dll').read_bytes()==(folder/'inputs/b.dll').read_bytes()==(folder/'before/release/sharpest.dll').read_bytes(),'Complete identical parent A/A inputs')
    require((folder/'inputs/after.dll').read_bytes()==(folder/'after/release/sharpest.dll').read_bytes(),'Exact actual candidate input')
    require((folder/'inputs/rust.dll').read_bytes()==(folder/'before/release/rust.dll').read_bytes() and text_bytes(folder/'inputs/rust.dll')==text_bytes(folder/'after/release/rust.dll'),'Exact actual Rust input and identical control text')
    checks=[parse_process(folder,index,True,Path(plan['recorded_directory'])) for index in range(7)]
    require(len({r['meta']['pid'] for r in checks})==7 and all(datetime.datetime.fromisoformat(plan['frozen_utc'])<=datetime.datetime.fromisoformat(r['launch']['started_utc']) for r in checks),'Independent prepared checks follow frozen policy')
    require('3 passed; 0 failed' in (folder/'host-tests.log').read_text() and read(folder/'host-tests.command.json')['exit_code']==0,'Three paired native host tests')
    return dict(manifest_sha256=sha(folder/'manifest.json'),sides=plan['prepared'],check_calls=sum(r['calls'] for r in checks),check_windows=40320)

def run(prepared,folder):
    receipt=verify_prepared(prepared);folder.mkdir(parents=True,exist_ok=False);shutil.copytree(prepared,folder/'prepared');shutil.copytree(prepared/'inputs',folder/'inputs')
    C.NATIVE.snapshot(folder,'environment-before');save(folder/'plan.json',dict(policy=policy(),prepared=receipt,recorded_directory=str(folder),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    for index in range(7):invoke(folder,index,'time');print('Completed paired process',index,flush=True)
    C.NATIVE.snapshot(folder,'environment-after');save(folder/'manifest.json',C.inventory(folder))

def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(x) for x in logs),'Seven finite paired process log ratios')
    values=sorted((math.exp(sum(n*v for n,v in zip(parts,logs))/7),w) for parts,w in C.weights());count=7**7;rank=math.floor(.05/(2*183*3)*count)
    def quantile(at):
        total=0
        for value,weight in values:
            total+=weight
            if total>at:return value
        raise ValueError('Paired bootstrap rank')
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(rank),upper=quantile(count-rank-1),process_logs=logs)

def summarize(results):
    families={}
    for name,a,b in [('b/a',1,0),('after/a',2,0),('after/rust',2,3)]:
        rows=[]
        for ci,c in enumerate(C.cases()):
            logs=[statistics.median(statistics.mean(math.log(r['times'][ci,s,a]/r['times'][ci,s,b]) for s in [2*p,2*p+1]) for p in range(4)) for r in results]
            rows.append(dict(**c,**bounds(logs)))
        aggregates={n:bounds([statistics.mean(rows[i]['process_logs'][p] for i in indices) for p in range(7)]) for n,indices in [('all180',range(180)),('char90',range(90)),('byte90',range(90,180))]}
        families[name]=dict(cases=rows,aggregates=aggregates)
    return families

def decision(families,short):
    qualification=C.qualification(families['b/a'],short);failures=[]
    for row in families['after/a']['cases']+[dict(name=n,**r) for n,r in families['after/a']['aggregates'].items()]:
        if row['upper']>1.03:failures.append(dict(comparison='after/a',**row))
    for name,row in families['after/rust']['aggregates'].items():
        if row['upper']>1.10:failures.append(dict(comparison='after/rust',name=name,**row))
    return dict(qualified=qualification,protection_failures=failures,local_timing_conditions_met=qualification['qualified'] and not failures,
        scope='Other acceptance requirements remain mandatory even when local timing conditions are met.')

def verify(folder):
    C.frozen(folder);prepared=verify_prepared(folder/'prepared');plan=read(folder/'plan.json');require(plan['policy']==policy() and plan['prepared']==prepared,'Fixed measured paired plan')
    require(C.inventory(folder/'inputs')==C.inventory(folder/'prepared/inputs'),'Identical measured/prepared paired inputs')
    results=[parse_process(folder,index,False,Path(plan['recorded_directory'])) for index in range(7)];require(len({r['meta']['pid'] for r in results})==7,'Seven distinct paired timed processes')
    previous=datetime.datetime.fromisoformat(plan['frozen_utc'])
    for result in results:
        begin,end=(datetime.datetime.fromisoformat(result['launch'][k]) for k in ['started_utc','completed_utc']);require(previous<=begin<end,'Sequential paired timed processes');previous=end
    before,after=(read(folder/(name+'.log')) for name in ['environment-before','environment-after'])
    require(datetime.datetime.fromisoformat(before['utc'])<=datetime.datetime.fromisoformat(plan['frozen_utc']) and previous<=datetime.datetime.fromisoformat(after['utc']),'Environment brackets paired batch')
    for key in ['computer','memoryBytes','os','cpu','power','environment']:require(before[key]==after[key],'Stable paired environment '+key)
    families=summarize(results);short=[s for r in results for s in r['short']];durations=[d for r in results for d in r['durations']]
    return dict(policy=policy(),decision=decision(families,short),families=families,rust_individual_gaps=[r for r in families['after/rust']['cases'] if r['upper']>1.25],
        observed_calls=sum(r['calls'] for r in results),observed_windows=len(durations),window_ms=dict(min=min(durations),median=statistics.median(durations),max=max(durations)),
        prepared=prepared,process_metadata=[r['meta'] for r in results],environment=dict(before=before,after=after),manifest_sha256=sha(folder/'manifest.json'))

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','verify-prepared','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==3,'prepare <before-prepared> <after-prepared> <new-directory>');prepare(*paths)
    elif args.action=='run':require(len(paths)==2,'run <prepared> <new-directory>');run(*paths)
    else:require(len(paths)==1,'verify[-prepared] <directory>');print(json.dumps((verify_prepared if args.action=='verify-prepared' else verify)(paths[0]),indent=2))
