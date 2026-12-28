"""Pair frozen single-value probes with Rust: prepare before after new-output; measure/verify output.

The input directories come from probe.py prepare. No historical archive is required.
"""
import argparse
import datetime
import importlib.util
import json
import math
from pathlib import Path
import shutil
import statistics
import struct
import subprocess

HERE=Path(__file__).resolve().parent
spec=importlib.util.spec_from_file_location('single_probe',HERE/'probe.py')
PROBE=importlib.util.module_from_spec(spec);spec.loader.exec_module(PROBE)
require,read,save,sha=PROBE.require,PROBE.read,PROBE.save,PROBE.sha
LENGTHS=[0,1,7,8,9,15,16,17,31,32,33,64,257,4096,262144]
SHAPES=['miss','first','middle','last','both']

def policy():
    return dict(protocol='index-of-v1',primary='after/Rust SSE2',protection='after/before',
        widths=[2,1],lengths=LENGTHS,shapes=SHAPES,processes=7,samples=12,warmups=10,
        calls='clamp(524288/max(expected<0?length:expected+1,1),32,4096)',
        order='Rotate [after,Rust,before] by process+sample; rotate DLL load order by process',
        statistic='Seven process medians of 12 paired log ratios; exact 1716 weighted bootstrap compositions; each one-sided alpha=0.05/153, separately per comparison. No joint confidence claim across comparisons or both bounds.',
        criteria='after/before every case and aggregate upper<=1.03; after/Rust every aggregate upper<=1.10. Rust individual upper>1.25 remains listed.',
        scope='150 isolated searches plus all150/char75/byte75 aggregates; no A/A qualification; short windows include host call/check overhead. Full CSV, language and memory acceptance remain separate.')

def command(folder,args,name):
    args=list(map(str,args));start=datetime.datetime.now(datetime.timezone.utc).isoformat()
    with (folder/name).open('xb') as log:
        process=subprocess.Popen(args,stdout=log,stderr=subprocess.STDOUT);code=process.wait()
    save(folder/(name+'.json'),dict(command=args,pid=process.pid,exit_code=code,started=start))
    require(code==0,'Command failed; retained '+str(folder/name))

def text_bytes(path):
    data=path.read_bytes();pe=struct.unpack_from('<I',data,0x3c)[0]
    at=pe+24+struct.unpack_from('<H',data,pe+20)[0]
    for i in range(struct.unpack_from('<H',data,pe+6)[0]):
        row=at+i*40
        if data[row:row+8].split(b'\0')[0]==b'.text':
            size,offset=struct.unpack_from('<II',data,row+16);return data[offset:offset+size]
    raise ValueError('Missing .text')

def inventory(folder):
    return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file()}

def prepare(before,after,folder):
    for side in [before,after]:PROBE.verify(side)
    require(read(before/'tools.json')==read(after/'tools.json'),'Same target and toolchain')
    for name in ['Kernels.sp','main.rs']:
        require(sha(before/'source'/name)==sha(after/'source'/name),'Identical search input '+name)
    require(text_bytes(before/'release/rust.dll')==text_bytes(after/'release/rust.dll'),'Same Rust timed code')
    folder.mkdir(parents=True,exist_ok=False);(folder/'source').mkdir()
    for name in ['compare.py','probe.py','host.rs']:shutil.copy2(HERE/name,folder/'source'/name)
    for name,source in [('before',before),('after',after)]:shutil.copytree(source,folder/name)
    save(folder/'plan.json',policy())
    save(folder/'tools.json',dict(rustc=subprocess.check_output(['rustc','-vV'],text=True)))
    command(folder,['rustc',folder/'source/host.rs','--edition=2024','-C','opt-level=2',
        '-C','panic=abort','-C','target-cpu=x86-64','-o',folder/'host.exe'],'host.log')
    save(folder/'prepared.json',inventory(folder))

def prepared(folder,measured):
    require(read(folder/'plan.json')==policy(),'Fixed single-value policy')
    frozen=read(folder/'prepared.json');expected=set(frozen)|{'prepared.json'}
    if measured:expected|={'launches.json'}|{str(i)+suffix for i in range(7) for suffix in ['.json','.log','.log.json']}
    actual=inventory(folder);require(set(actual)==expected,'Exact study inventory')
    for name,digest in frozen.items():require(actual[name]==digest,'Prepared identity '+name)

def invocation(folder,index):
    return list(map(str,[folder/'host.exe',folder/'after/release/sharpest.dll',folder/'after/release/rust.dll',
        index,folder/(str(index)+'.json'),'index-of-v1',folder/'before/release/sharpest.dll']))

def measure(folder):
    prepared(folder,False)
    save(folder/'launches.json',dict(recorded_directory=str(folder),plan_sha256=sha(folder/'plan.json')))
    for index in range(7):command(folder,invocation(folder,index),str(index)+'.log')

def case(width,length,shape):
    expected=-1 if length==0 or shape=='miss' else 0 if shape in ['first','both'] else length//2 if shape=='middle' else length-1
    scanned=length if expected<0 else expected+1
    return width,length,shape,expected,max(32,min(4096,524288//max(1,scanned)))

def process_logs(worker,index,launch,recorded):
    require(launch['command']==invocation(recorded,index) and launch['exit_code']==0 and
        launch['pid']==worker['pid'] and worker['process']==index and worker['clr_absent'] is True and
        worker['protocol']=='index-of-v1','Actual invocation')
    require(worker['load_order']==[(index+step)%3 for step in range(3)],'Rotating load order')
    require(len(worker['rows'])==150,'Full single-value matrix')
    logs=[[],[]];outputs=0;shortest=None
    for row,oracle in zip(worker['rows'],(case(w,n,s) for w in [2,1] for n in LENGTHS for s in SHAPES)):
        require(tuple(row[k] for k in ['width','length','shape','expected','calls'])==oracle,'Case oracle')
        samples=row['samples_ns']
        require(len(samples)==12 and all(len(s)==3 and all(type(t) is int and t>0 for t in s) for s in samples),'Complete positive samples')
        for j in range(2):logs[j].append(statistics.median(math.log(s[0]/s[j+1]) for s in samples))
        outputs+=row['calls']*12*3
        minimum=min(t for sample in samples for t in sample);shortest=minimum if shortest is None else min(shortest,minimum)
    return logs,outputs,shortest

def weights():
    def parts(n,w):
        if w==1:yield(n,)
        else:
            for first in range(n+1):
                for tail in parts(n-first,w-1):yield(first,)+tail
    result=[(p,math.factorial(7)//math.prod(math.factorial(n) for n in p)) for p in parts(7,7)]
    require(len(result)==1716 and sum(w for _,w in result)==7**7,'Bootstrap enumeration')
    return result

def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(x) for x in logs),'Seven finite process logs')
    values=sorted((math.exp(sum(a*b for a,b in zip(parts,logs))/7),weight) for parts,weight in weights())
    count=7**7;rank=count//(20*153)
    def quantile(at):
        total=0
        for value,weight in values:
            total+=weight
            if total>at:return value
        raise ValueError('Bootstrap rank')
    return dict(Ratio=math.exp(statistics.mean(logs)),Lower=quantile(rank),Upper=quantile(count-rank-1))

def verify(folder):
    prepared(folder,True)
    correctness={name:PROBE.verify(folder/name) for name in ['before','after']}
    launch=read(folder/'launches.json');require(launch['plan_sha256']==sha(folder/'plan.json'),'Measured policy')
    workers=[read(folder/(str(i)+'.json')) for i in range(7)]
    require(len({w['pid'] for w in workers})==7,'Distinct native processes')
    results=[process_logs(worker,i,read(folder/(str(i)+'.log.json')),Path(launch['recorded_directory'])) for i,worker in enumerate(workers)]
    families={};failures=[];gaps=[]
    for column,name in [(0,'rust'),(1,'before')]:
        logs=[result[0][column] for result in results]
        rows=[dict(width=w,length=n,shape=s,**bounds([p[i] for p in logs]))
            for i,(w,n,s) in enumerate((w,n,s) for w in [2,1] for n in LENGTHS for s in SHAPES)]
        aggregates={n:bounds([statistics.mean(p[i] for i in ids) for p in logs]) for n,ids in
            [('all150',range(150)),('char75',range(75)),('byte75',range(75,150))]}
        families['after/'+name]=dict(cases=rows,aggregates=aggregates)
        checks=rows if name=='before' else [];limit=1.03 if name=='before' else 1.10
        for row in [*checks,*[dict(aggregate=n,**value) for n,value in aggregates.items()]]:
            if row['Upper']>limit:failures.append(dict(comparison='after/'+name,limit=limit,**row))
        if name=='rust':gaps=[r for r in rows if r['Upper']>1.25]
    return dict(policy=policy(),correctness=correctness,native_pids=[w['pid'] for w in workers],
        timed_outputs_checked=sum(r[1] for r in results),shortest_window_ns=min(r[2] for r in results),
        families=families,acceptance_failures=failures,rust_individual_gaps=gaps)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','measure','verify']);parser.add_argument('paths',nargs='+',type=Path)
    args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':
        require(len(paths)==3,'prepare <before-probe> <after-probe> <new-output>');prepare(*paths)
    else:
        require(len(paths)==1,'measure/verify <output>')
        if args.mode=='measure':measure(paths[0])
        else:print(json.dumps(verify(paths[0]),indent=2))
