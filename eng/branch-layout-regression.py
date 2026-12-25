"""Supporting scalar/Copy-struct/array comparison for a global code-layout change."""
import argparse
import ctypes as C
from datetime import datetime, timezone
from functools import cache
import hashlib
import json
import math
from pathlib import Path
import random
import shutil
import statistics
import subprocess
import sys
import time

OWNED='benchmarks/results/2026-12-25-owned-reusable-fastenshtein-win-x64'

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()

@cache
def cases():
    result=[]
    for name in ['integer','structs','integers','points']:
        for scale in [0,1]:
            count=([100000,5000000] if name in ['integer','structs'] else [1024,65536])[scale]
            calls=1 if name in ['integer','structs'] else [1024,16][scale]
            seed=1234567
            if name=='integer':
                value=(seed&1023)+1;expected=0
                for i in range(count):value=(value*17+i%31)%1009;expected=(expected+value)%65521
            elif name=='structs':
                first=[seed&65535,(seed>>8)&65535,3,5,7,True];second=first.copy();second[2]=11;expected=0
                for i in range(count):
                    for point,step in [(first,i),(second,i+1)]:
                        point[0]=(point[0]+point[2]+(step&7))&65535;point[1]=(point[1]+point[3]-(step&3))&65535
                        point[4]=(point[4]+1)&31
                        if step&31==0:point[5]=not point[5]
                    if first[5]:expected=(expected+first[0]*first[4])&1073741823
                    if second[5]:expected=(expected^second[1])&1073741823
                expected=expected^first[1]^second[0]
            else:
                expected=sum(((seed+i*17)&65535) if name=='integers' else ((seed+i*17)&65535)^((seed-i*3)&65535) for i in range(count))&65535
            result.append(dict(Export=name,Count=count,Seed=seed,Calls=calls,Expected=expected))
    return result

def prepare(root,prior_archive):
    root.mkdir(exist_ok=False);repo=Path.cwd();cli=repo/'src/Sharpest.Cli/bin/Release/net10.0'
    # Keep the temporary dependency copy outside the evidence; parent assemblies are fingerprinted.
    prior=repo/'artifacts/branch-layout-prior-cli'/root.parent.name
    shutil.copytree(cli,prior,ignore=shutil.ignore_patterns('*.pdb'))
    for name in ['sharpest.dll','Sharpest.Compiler.dll','Sharpest.Ownership.dll']:
        shutil.copyfile(prior_archive/'compiler'/name,prior/name)
    commands=[]
    def run(args,name):
        p=subprocess.run(list(map(str,args)),stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        (root/name).write_bytes(p.stdout);commands.append(dict(Arguments=list(map(str,args)),ExitCode=p.returncode,Log=name))
        if p.returncode:raise ValueError(p.stdout.decode(errors='replace'))
    sources=['benchmarks/steady-state/Kernels.sp','benchmarks/arrays/Kernels.sp']
    exports=['integer=Sharpest.Benchmarks.Kernels.Integer','structs=Sharpest.Benchmarks.Kernels.Struct',
        'integers=Sharpest.Arrays.Kernels.Integers','points=Sharpest.Arrays.Kernels.Points']
    for label,compiler in [('prior',prior/'sharpest.dll'),('sharpest',cli/'sharpest.dll')]:
        args=['dotnet',compiler,'build-library',*sources,'--profile','release','-o',root/f'{label}.dll']
        for export in exports:args+=['--export',export]
        run(args,label+'-build.log')
    rust='#[path="'+(repo/'benchmarks/steady-state/main.rs').as_posix()+'"] mod scalar;\n#[path="'+(repo/'benchmarks/arrays/main.rs').as_posix()+'"] mod arrays;\n'
    (root/'suite.rs').write_text(rust,encoding='utf-8')
    run(['rustc',root/'suite.rs','--crate-name','rust','--crate-type','cdylib','--edition','2024','--target','x86_64-pc-windows-msvc',
        '-C','opt-level=2','-C','panic=abort','-C','target-cpu=x86-64','--emit=link,llvm-ir,asm','--out-dir',root],'rust-build.log')
    (root/'inputs.json').write_text(json.dumps(cases(),indent=2),encoding='utf-8')
    (root/'prepare.json').write_text(json.dumps(dict(Commands=commands,PriorCompilerSHA256=sha(prior/'Sharpest.Compiler.dll'),
        SourceSHA256={n:sha(repo/n) for n in sources+['benchmarks/steady-state/main.rs','benchmarks/arrays/main.rs']},
        PriorArchive=str(prior_archive),Images={n:sha(root/n) for n in ['sharpest.dll','prior.dll','rust.dll']}),indent=2),encoding='utf-8')

def worker(root,index):
    # The independent oracle runs before loading/timing; every scalar output is retained.
    inputs=json.loads((root/'inputs.json').read_text(encoding='utf-8'))
    if inputs!=cases():raise ValueError('oracle differs')
    modules={n:C.CDLL(str((root/(n+'.dll')).resolve())) for n in ['sharpest','rust','prior']}
    functions={}
    for side,module in modules.items():
        for case in inputs:
            fn=getattr(module,case['Export']);fn.argtypes=[C.c_int,C.c_int];fn.restype=C.c_int;functions[side,case['Export']]=fn
    handles=C.windll.kernel32.GetModuleHandleW;handles.argtypes=[C.c_wchar_p];handles.restype=C.c_void_p
    clr=[handles(n) or 0 for n in ['coreclr.dll','clr.dll','mscoree.dll']]
    if any(clr):raise ValueError('unexpected CLR carrier')
    getpath=C.windll.kernel32.GetModuleFileNameW;getpath.argtypes=[C.c_void_p,C.c_wchar_p,C.c_uint];getpath.restype=C.c_uint
    observed={}
    for side,module in modules.items():
        path=C.create_unicode_buffer(32768)
        if not getpath(module._handle,path,32768):raise ValueError('module path unavailable')
        observed[side]=dict(Base=module._handle,Path=path.value,Exports={n:C.cast(fn,C.c_void_p).value for (s,n),fn in functions.items() if s==side})
    for case in inputs:
        for side in modules:
            for _ in range(10):
                if functions[side,case['Export']](case['Count'],case['Seed'])!=case['Expected']:raise ValueError('warmup output differs')
    rng=random.Random(0x5EED345+index);rows=[];started=datetime.now(timezone.utc).isoformat()
    for sample in range(12):
        order=list(range(8));rng.shuffle(order)
        for c in order:
            sides=list(modules);rng.shuffle(sides);case=inputs[c]
            for side in sides:
                values=[-2147483648]*case['Calls'];fn=functions[side,case['Export']];a,b=case['Count'],case['Seed']
                cpu=time.process_time_ns();thread=time.thread_time_ns();t0=time.perf_counter_ns()
                for j in range(len(values)):values[j]=fn(a,b)
                t1=time.perf_counter_ns();thread=time.thread_time_ns()-thread;cpu=time.process_time_ns()-cpu
                if values!=[case['Expected']]*case['Calls']:raise ValueError('timed output differs')
                rows.append(dict(Case=c,Sample=sample,Side=side,Start=t0,End=t1,CPU=cpu,ThreadCPU=thread,Values=values))
    value=dict(PrimaryBaseline='Rust',FullAcceptance=False,Carrier='CPython ctypes; interpreter/call/output overhead included',Index=index,PID=__import__('os').getpid(),StartedAt=started,
        Images={n:sha(root/(n+'.dll')) for n in modules},Modules=observed,ClrModules=clr,Rows=rows)
    with (root/f'worker-{index}.json').open('x',encoding='utf-8') as file:json.dump(value,file)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path);parser.add_argument('--prepare',action='store_true');parser.add_argument('--worker',type=int)
    parser.add_argument('--prior',type=Path,default=Path(OWNED))
    args=parser.parse_args()
    if args.prepare:prepare(args.directory.resolve(),args.prior.resolve())
    else:worker(args.directory.resolve(),args.worker)
