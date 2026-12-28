"""Build and replay dual-value search; native timing is exploratory, Rust SSE2 is primary.

prepare <cli.dll> <new-output>; measure/verify <output>. No historical artifact dependency.
"""
import argparse
import ctypes
import datetime
import hashlib
import json
import math
from pathlib import Path
import shutil
import statistics
import subprocess

ROOT=Path(__file__).resolve().parents[2]
NAMES=['chars','bytes','scalar_chars','scalar_bytes']
LENGTHS=[0,1,7,8,9,15,16,17,31,32,33,64,257,4096,262144]
SHAPES=['miss','first','middle','last','both','equal']

def require(ok,message):
    if not ok:raise ValueError(message)

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def save(path,value):
    with path.open('x',encoding='utf-8') as out:json.dump(value,out,ensure_ascii=False,indent=2)

def command(folder,args,name):
    start=datetime.datetime.now(datetime.timezone.utc).isoformat()
    with (folder/name).open('xb') as log:
        process=subprocess.Popen(list(map(str,args)),stdout=log,stderr=subprocess.STDOUT,cwd=ROOT)
        code=process.wait()
    row=dict(command=list(map(str,args)),pid=process.pid,exit_code=code,start=start,
        end=datetime.datetime.now(datetime.timezone.utc).isoformat())
    save(folder/(name+'.json'),row)
    require(code==0,'Command failed; retained '+str(folder/name))
    print(name,'completed',flush=True)
    return row

def policy():
    return dict(primary='Sharpest intrinsic / Rust SSE2',controls=['Sharpest scalar','Rust iterator'],
        widths=[2,1],lengths=LENGTHS,shapes=SHAPES,processes=7,samples=12,warmups=10,
        version=2,calls='clamp(524288/max(expected<0?length:expected+1,1),32,4096)',order='Rotate four implementations by process+sample',
        statistic='Median paired log ratios in each process; geometric mean across seven processes. Range of seven process ratios is descriptive, not a confidence interval.',
        scope='Exploratory isolated search; no whole-program/CSV acceptance or automatic adoption threshold')

def correctness(folder):
    results=[]
    for profile in ['dev','release']:
        for side in ['sharpest','rust']:
            dll=ctypes.CDLL(str(folder/profile/(side+'.dll')))
            for width,names in [(2,['chars','scalar_chars']),(1,['bytes','scalar_bytes'])]:
                fs=[getattr(dll,n) for n in names]
                for f in fs:f.argtypes=[ctypes.c_void_p,ctypes.c_int,ctypes.c_int,ctypes.c_int];f.restype=ctypes.c_int
                for length in range(68):
                    for offset in range(4):
                        units=(ctypes.c_uint16 if width==2 else ctypes.c_uint8)*(length+offset+1)
                        source=units(*([0x8181 if width==2 else 0x81]*(length+offset+1)))
                        pointer=ctypes.addressof(source)+offset*width
                        a,b=(0xd800,0xffff) if width==2 else (0,255)
                        for index in [-1,*range(length)]:
                            for needle in [a,b]:
                                if index>=0:source[index+offset]=needle
                                before=bytes(source)
                                actual=[f(pointer,length,a,b) for f in fs]
                                require(actual==[index,index] and bytes(source)==before,'Independent oracle/input changed')
                                results.append([profile,side,width,length,offset,index,needle,*actual])
                                if index>=0:source[index+offset]=0x8181 if width==2 else 0x81
                require(all(f(None,0,0,1)==-1 for f in fs),'Empty null')
    return dict(cases=len(results),scalar_results=len(results)*2,
        output_sha256=hashlib.sha256(json.dumps(results,separators=(',',':')).encode()).hexdigest())

def prepare(cli,folder):
    folder.mkdir(parents=True,exist_ok=False)
    source=folder/'source';source.mkdir()
    for name in ['Kernels.sp','main.rs','host.rs','study.py']:
        shutil.copy2(ROOT/'benchmarks/index-of-any'/name,source/name)
    save(folder/'plan.json',policy())
    compiler={p.name:sha(p) for p in cli.parent.iterdir() if p.suffix in ['.dll','.json']}
    save(folder/'compiler.json',dict(cli=str(cli),files=compiler))
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))))
    dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    save(folder/'tools.json',dict(dumpbin=str(dumpbin),dumpbin_sha256=sha(dumpbin),
        rustc=subprocess.check_output(['rustc','-vV'],text=True),dotnet=subprocess.check_output(['dotnet','--info'],text=True)))
    for profile,level in [('dev',0),('release',2)]:
        (folder/profile).mkdir()
        args=['dotnet',cli,'build-library',source/'Kernels.sp','--profile',profile]
        for name,method in zip(NAMES,['Chars','Bytes','ScalarChars','ScalarBytes']):args+=['--export',name+'=Search.'+method]
        command(folder,[*args,'-o',folder/profile/'sharpest.dll'],profile+'-sharpest.log')
        path=folder/profile/'rust.dll'
        command(folder,['rustc',source/'main.rs','--edition=2024','--remap-path-prefix='+str(source)+'=/sharpest-search','--crate-type=cdylib','--crate-name=search',
            '-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64',
            f'--emit=link={path},obj={path.with_suffix(".obj")},llvm-ir={path.with_suffix(".ll")},asm={path.with_suffix(".s")}'],profile+'-rust.log')
        for side in ['sharpest','rust']:
            command(folder,[dumpbin,'/nologo','/disasm',folder/profile/(side+'.dll')],profile+'-'+side+'-disasm.txt')
            command(folder,[dumpbin,'/nologo','/headers','/exports','/imports','/pdata',folder/profile/(side+'.dll')],profile+'-'+side+'-pe.txt')
    command(folder,['rustc',source/'host.rs','--edition=2024','--remap-path-prefix='+str(source)+'=/sharpest-search','-C','opt-level=2','-C','panic=abort','-C','target-cpu=x86-64','-o',folder/'host.exe'],'host.log')
    save(folder/'correctness.json',correctness(folder))
    save(folder/'prepared.json',{p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file()})

def prepared(folder):
    require(read(folder/'plan.json')==policy(),'Fixed policy')
    for name,digest in read(folder/'prepared.json').items():require(sha(folder/name)==digest,'Prepared identity '+name)

def measure(folder):
    prepared(folder)
    for index in range(7):
        command(folder,[folder/'host.exe',folder/'release/sharpest.dll',folder/'release/rust.dll',index,
            folder/(str(index)+'.json'),'index-of-any-v2'],str(index)+'.log')

def verify(folder):
    prepared(folder)
    require(correctness(folder)==read(folder/'correctness.json'),'Fresh full-value replay')
    workers=[read(folder/(str(i)+'.json')) for i in range(7)]
    require(len({w['pid'] for w in workers})==7,'Distinct process ids')
    rows=[];outputs=0
    for ci,(width,length,shape) in enumerate((w,n,s) for w in [2,1] for n in LENGTHS for s in SHAPES):
        expected=-1 if length==0 or shape=='miss' else 0 if shape in ['first','both'] else length//2 if shape=='middle' else length-1
        logs=[[] for _ in range(3)]
        for i,worker in enumerate(workers):
            launch=read(folder/(str(i)+'.log.json'))
            require(launch['exit_code']==0 and launch['pid']==worker['pid'] and worker['process']==i and worker['clr_absent'],'Worker identity')
            require(len(worker['rows'])==180,'Full matrix')
            r=worker['rows'][ci];scanned=length if expected<0 else expected+1;calls=max(32,min(4096,524288//max(1,scanned)))
            require((r['width'],r['length'],r['shape'],r['expected'],r['calls'])==(width,length,shape,expected,calls),'Native case oracle')
            require(len(r['samples_ns'])==12 and all(len(s)==4 and all(isinstance(t,int) and t>0 for t in s) for s in r['samples_ns']),'Complete samples')
            for j in range(3):logs[j].append(statistics.median(math.log(s[0]/s[j+1]) for s in r['samples_ns']))
            outputs+=calls*12*4
        def describe(values):return dict(ratio=math.exp(statistics.mean(values)),process_min=math.exp(min(values)),process_max=math.exp(max(values)))
        rows.append(dict(width=width,length=length,shape=shape,comparisons=[describe(v) for v in logs]))
    return dict(primary='Rust SSE2',timed_outputs_checked=outputs,correctness=read(folder/'correctness.json'),
        native_pids=[w['pid'] for w in workers],scope=policy()['scope'],rows=rows)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','measure','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args()
    paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':
        require(len(paths)==2,'prepare <cli.dll> <new-output>');prepare(*paths)
    else:
        require(len(paths)==1,'measure/verify <output>')
        if args.mode=='measure':measure(paths[0])
        else:print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
