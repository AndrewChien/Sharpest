"""Check in-place ordered deletion against Rust; allocator observations are separate from normal code."""
import argparse
import ctypes
from functools import lru_cache
import hashlib
import importlib.util
import itertools
import json
import os
from pathlib import Path
import random
import shutil
import struct
import subprocess

HERE=Path(__file__).resolve().parent
SHARED=HERE/'shared.py' if (HERE/'shared.py').is_file() else HERE.parent/'named-arguments/probe.py'
spec=importlib.util.spec_from_file_location('list_remove_range_shared',SHARED)
shared=importlib.util.module_from_spec(spec);spec.loader.exec_module(shared)
require=shared.require;sha=shared.sha;save=shared.save;read=shared.read
command=shared.command;inventory=shared.inventory;text_section=shared.text_section
SIDES=['sharpest','rust','rust-observed']
NAMES=['scalar','scalar_repeated','owned','owned_repeated']

def i32(value):return (value+2**31)%2**32-2**31

def width(n):return min(256,max(0,n))

def bounded(n,limit):return min(limit,max(0,n))

@lru_cache(maxsize=None)
def expected(n,index,count,seed):
    values=[(i*17+seed)&65535 for i in range(width(n))];index=bounded(index,len(values));count=bounded(count,len(values)-index)
    checksum=seed
    for value in values[index:index+count]:checksum=i32(checksum*31+value)
    del values[index:index+count];checksum=i32(checksum*31+len(values))
    for value in values:checksum=i32(checksum*31+value)
    return checksum

def matrix():
    counts=[-2**31,-1,0,1,2,3,7,12,31,64,256,257,2**31-1]
    limits=[-2**31,-1,0,1,2,7,12,256,2**31-1];rng=random.Random(257)
    return list(itertools.product(counts,limits,limits,[-2**31,-1,0,1,255,65536,2**31-1]))+[
        (rng.randrange(-5,129),rng.randrange(-2,140),rng.randrange(-2,140),rng.randrange(-2**31,2**31)) for _ in range(256)]

def rust_resources(n,index,count,method):
    n=width(n);index=bounded(index,n);count=bounded(count,n-index);owned=method.startswith('owned')
    allocations=(1 if n else 0)+(n if owned else 0);total=n*(12 if owned else 4);removed=count if owned else 0
    return [[allocations,0,0,total,0,total,total],[allocations,0,removed,total,0,total-4*removed,total],
        [allocations,0,allocations,total,0,0,total]]


def correctness(folder):
    rows=matrix();reports=[];digest=hashlib.sha256();calls=0;observations=[]
    for profile in ['dev','release']:
        for side in SIDES:
            path=folder/profile/(side+'.dll');dll=ctypes.CDLL(str(path))
            functions=[getattr(dll,name) for name in NAMES]
            for fn in functions:fn.argtypes=[ctypes.c_int32]*4;fn.restype=ctypes.c_int32
            for values in rows:
                want=expected(*values)
                for name,fn in zip(NAMES,functions):
                    actual=fn(*values);calls+=1
                    require(actual==want,'Complete return oracle '+str((profile,side,name,values,want,actual)))
                    digest.update(struct.pack('<i',actual))
            if side=='rust-observed':
                dll.observe_start.argtypes=[];dll.observe_start.restype=None
                dll.observe_stop.argtypes=[];dll.observe_stop.restype=None
                dll.observe_read.argtypes=[ctypes.c_uint32];dll.observe_read.restype=ctypes.c_uint64
                dll.observe_stage.argtypes=[ctypes.c_uint32];dll.observe_stage.restype=ctypes.c_uint64
                for n,index,count in itertools.product([0,1,12],repeat=3):
                    for name,fn in zip(NAMES,functions):
                        dll.observe_start();actual=fn(n,index,count,234);dll.observe_stop();calls+=1
                        counters=[[dll.observe_stage(stage*7+i) for i in range(7)] for stage in range(2)]+[[dll.observe_read(i) for i in range(7)]]
                        require(actual==expected(n,index,count,234),'Observed complete return')
                        require(counters==rust_resources(n,index,count,name),'Actual Rust request stages '+str((profile,n,index,count,name,counters)))
                        observations.append(dict(profile=profile,width=n,index=index,count=count,method=name,counters=counters))
            code=text_section(path)
            reports.append(dict(profile=profile,side=side,dll_sha256=sha(path),text_bytes=len(code),text_sha256=hashlib.sha256(code).hexdigest()))
    return dict(cases=len(rows),calls=calls,output_sha256=digest.hexdigest(),reports=reports,rust_observations=observations,
                counter_fields=['allocations','reallocations','drops','initial_bytes','reallocated_bytes','final_live_bytes','peak_payload_bytes'])

def prepare(cli,folder):
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for name in ['Kernels.sp','main.rs','probe.py','test_probe.py','README.md']:shutil.copy2(HERE/name,source/name)
    shutil.copy2(SHARED,source/'shared.py')
    compiler=shared.compiler_files(cli);save(folder/'compiler.json',dict(cli=str(cli),files=compiler))
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))));dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    rustc=Path(subprocess.check_output(['rustup','which','rustc'],text=True).strip())
    features='-sse3,-ssse3,-sse4.1,-sse4.2,-avx,-avx2,-bmi,-bmi2'
    save(folder/'tools.json',dict(rustc=subprocess.check_output([rustc,'-vV'],text=True),rustc_path=str(rustc),rustc_sha256=sha(rustc),
        dotnet=subprocess.check_output(['dotnet','--info'],text=True),target='x86_64-pc-windows-msvc',cpu='x86-64',features=features,dumpbin=str(dumpbin),dumpbin_sha256=sha(dumpbin)))
    env=os.environ.copy();env.update(SHARPEST_TARGET_CPU='x86-64',SHARPEST_TARGET_FEATURES=features);env.pop('SHARPEST_LLVM_PASSES',None)
    for profile,level in [('dev',0),('release',2)]:
        path=folder/profile;path.mkdir()
        require(shared.compiler_files(cli)==compiler,'Compiler changed before '+profile)
        command(folder,['dotnet',cli,'build-library',source/'Kernels.sp','--export','scalar=Api.Scalar','--export','scalar_repeated=Api.ScalarRepeated','--export','owned=Api.Owned','--export','owned_repeated=Api.OwnedRepeated','--profile',profile,'-o',path/'sharpest.dll'],profile+'-sharpest.log',env)
        require(shared.compiler_files(cli)==compiler,'Compiler changed during '+profile)
        for side in ['rust','rust-observed']:
            rust=path/(side+'.dll');observed=['--cfg','observed'] if side=='rust-observed' else []
            command(folder,[rustc,source/'main.rs','--edition=2024','--target=x86_64-pc-windows-msvc','--crate-type=cdylib','--crate-name=list_remove_range',*observed,
                '-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+features,
                '--remap-path-prefix='+str(source)+'=/sharpest-list-remove-range',
                f'--emit=link={rust},obj={rust.with_suffix(".obj")},llvm-ir={rust.with_suffix(".ll")},asm={rust.with_suffix(".s")}'],profile+'-'+side+'.log')
        for side in SIDES:
            command(folder,[dumpbin,'/nologo','/disasm',path/(side+'.dll')],profile+'-'+side+'-disasm.txt')
            command(folder,[dumpbin,'/nologo','/headers','/exports','/imports','/pdata',path/(side+'.dll')],profile+'-'+side+'-pe.txt')
    save(folder/'correctness.json',correctness(folder));save(folder/'manifest.json',inventory(folder))

def verify(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact frozen inventory')
    for p in folder.glob('*.json'):
        receipt=read(p)
        if 'command' in receipt:require(receipt['exit_code']==0,'Successful actual build/tool command '+p.name)
    report=correctness(folder);require(report==read(folder/'correctness.json'),'Fresh complete native replay')
    return dict(primary_baseline='Rust',correctness=report,manifest_sha256=sha(folder/'manifest.json'),timed=False,
                memory_scope='Rust observed allocator request payload only; Sharpest resource traces are separately tested. Includes before/after deletion and final request stages; excludes allocator internals, process RSS and stack.')

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args()
    paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':require(len(paths)==2,'prepare <cli.dll> <new-directory>');prepare(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),indent=2))
