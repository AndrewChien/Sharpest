"""Paired parent/candidate/Rust SSE2 search; prepare before after output; measure/verify output.

All 180 shapes remain exploratory. CSV adoption has its separate acceptance policy.
"""
import argparse
import importlib.util
import json
import math
import runpy
from pathlib import Path
import statistics

spec=importlib.util.spec_from_file_location('search_study',Path(__file__).with_name('study.py'))
BASE=importlib.util.module_from_spec(spec);spec.loader.exec_module(BASE)
require,read,save,sha=BASE.require,BASE.read,BASE.save,BASE.sha


def policy():
    return dict(version=4,primary='after/Rust SSE2',protection='after/before',
        widths=[2,1],lengths=BASE.LENGTHS,shapes=BASE.SHAPES,processes=7,samples=12,warmups=10,
        calls=BASE.policy()['calls'],order='Rotate [after,Rust,before] by process+sample; rotate DLL load order by process',
        statistic=BASE.policy()['statistic'],scope=BASE.policy()['scope'])


def prepare(before,after,folder):
    folder.mkdir(parents=True,exist_ok=False)
    save(folder/'plan.json',policy())
    for name,cli in [('before',before),('after',after)]:BASE.prepare(cli,folder/name)
    # Each compiler sees identical input. Rust PE timestamps and O0 source paths may differ.
    for name in ['source/Kernels.sp','source/main.rs','source/host.rs']:
        require(sha(folder/'before'/name)==sha(folder/'after'/name),'Identical source '+name)
    pe=runpy.run_path(str(BASE.ROOT/'eng/verify-stack-probes.py'))['PE']
    def code(path):
        image=pe(path);section=next(s for s in image.sections if s[0]=='.text')
        return image.data[section[4]:section[4]+section[3]]
    for name in ['host.exe','release/rust.dll']:
        require(code(folder/'before'/name)==code(folder/'after'/name),'Identical timed control code '+name)
    save(folder/'prepared.json',dict(plan_sha256=sha(folder/'plan.json'),
        sides={name:sha(folder/name/'prepared.json') for name in ['before','after']}))


def prepared(folder):
    require(read(folder/'plan.json')==policy(),'Fixed paired policy')
    frozen=read(folder/'prepared.json')
    require(frozen['plan_sha256']==sha(folder/'plan.json'),'Prepared policy')
    for name,digest in frozen['sides'].items():
        require(sha(folder/name/'prepared.json')==digest,'Side preparation '+name)
        BASE.prepared(folder/name)


def measure(folder):
    prepared(folder)
    save(folder/'launches.json',dict(recorded_directory=str(folder),plan_sha256=sha(folder/'plan.json')))
    for index in range(7):
        BASE.command(folder,[folder/'after/host.exe',folder/'after/release/sharpest.dll',
            folder/'after/release/rust.dll',index,folder/(str(index)+'.json'),'index-of-any-v4',
            folder/'before/release/sharpest.dll'],str(index)+'.log')


def verify(folder):
    prepared(folder)
    correctness={}
    for name in ['before','after']:
        correctness[name]=BASE.correctness(folder/name)
        require(correctness[name]==read(folder/name/'correctness.json'),'Fresh replay '+name)
    launch_plan=read(folder/'launches.json')
    require(launch_plan['plan_sha256']==sha(folder/'plan.json'),'Measured policy')
    recorded=Path(launch_plan['recorded_directory'])
    workers=[read(folder/(str(i)+'.json')) for i in range(7)]
    require(len({w['pid'] for w in workers})==7,'Distinct process ids')
    rows=[];outputs=0
    for ci,(width,length,shape) in enumerate((w,n,s) for w in [2,1] for n in BASE.LENGTHS for s in BASE.SHAPES):
        expected=-1 if length==0 or shape=='miss' else 0 if shape in ['first','both'] else length//2 if shape=='middle' else length-1
        scanned=length if expected<0 else expected+1;calls=max(32,min(4096,524288//max(1,scanned)))
        logs=[[],[]]
        for index,worker in enumerate(workers):
            launch=read(folder/(str(index)+'.log.json'))
            expected_args=list(map(str,[recorded/'after/host.exe',recorded/'after/release/sharpest.dll',
                recorded/'after/release/rust.dll',index,recorded/(str(index)+'.json'),'index-of-any-v4',
                recorded/'before/release/sharpest.dll']))
            require(launch['command']==expected_args and launch['exit_code']==0 and
                launch['pid']==worker['pid'] and worker['process']==index and worker['clr_absent'],'Actual invocation')
            require(worker['load_order']==[(index+step)%3 for step in range(3)],'Rotating actual load order')
            require(len(worker['rows'])==180,'Full matrix')
            row=worker['rows'][ci]
            require((row['width'],row['length'],row['shape'],row['expected'],row['calls'])==
                (width,length,shape,expected,calls),'Case oracle')
            samples=row['samples_ns']
            require(len(samples)==12 and all(len(s)==3 and all(isinstance(t,int) and t>0 for t in s)
                for s in samples),'Complete positive samples')
            for j in range(2):logs[j].append(statistics.median(math.log(s[0]/s[j+1]) for s in samples))
            outputs+=calls*12*3
        def describe(values):
            return dict(ratio=math.exp(statistics.mean(values)),process_min=math.exp(min(values)),process_max=math.exp(max(values)))
        rows.append(dict(width=width,length=length,shape=shape,rust=describe(logs[0]),before=describe(logs[1])))
    return dict(primary=policy()['primary'],scope=policy()['scope'],correctness=correctness,
        native_pids=[w['pid'] for w in workers],timed_outputs_checked=outputs,rows=rows)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode',choices=['prepare','measure','verify']);parser.add_argument('paths',nargs='+',type=Path)
    args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':
        require(len(paths)==3,'prepare <before-cli> <after-cli> <new-output>');prepare(*paths)
    else:
        require(len(paths)==1,'measure/verify <output>')
        if args.mode=='measure':measure(paths[0])
        else:print(json.dumps(verify(paths[0]),indent=2))
