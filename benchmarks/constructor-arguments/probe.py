"""Replay constructor arguments/explicit Sharpest calls against Rust; no timing or memory claim."""
import argparse
import ctypes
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
# Keep the existing PE/command/inventory helpers unchanged and freeze a copy with each run.
SHARED=HERE/'shared.py' if (HERE/'shared.py').is_file() else HERE.parent/'named-arguments/probe.py'
spec=importlib.util.spec_from_file_location('sharpest_probe_shared',SHARED)
shared=importlib.util.module_from_spec(spec);spec.loader.exec_module(shared)
require=shared.require
sha=shared.sha
save=shared.save
read=shared.read
command=shared.command
inventory=shared.inventory
text_section=shared.text_section
NAMES=['order','generic','view','defaults']

def i32(value):return (value+2**31)%2**32-2**31

def expected(a,b,c):
    return [i32((b*31+49+a)^i32(a*17+b)^c),i32((a if c!=0 else 0)^b),
            i32(b^7^c),i32(i32(b*3)^i32(a+c))]

def matrix():
    edges=[-2**31,-2**31+1,-65536,-1,0,1,255,256,65535,65536,2**31-1]
    rng=random.Random(232)
    return list(itertools.product(edges,repeat=3))+[tuple(rng.randrange(-2**31,2**31) for _ in range(3)) for _ in range(4096)]

def correctness(folder):
    count=0;digest=hashlib.sha256();rows=matrix();reports=[]
    for profile in ['dev','release']:
        for side in ['arguments','explicit','rust']:
            path=folder/profile/(side+'.dll');dll=ctypes.CDLL(str(path))
            functions=[getattr(dll,name) for name in NAMES]
            for function in functions:function.argtypes=[ctypes.c_int32]*3;function.restype=ctypes.c_int32
            for values in rows:
                for name,function,want in zip(NAMES,functions,expected(*values)):
                    actual=function(*values)
                    require(actual==want,'Full return oracle '+str((profile,side,name,values,want,actual)))
                    digest.update(struct.pack('<i',actual));count+=1
            code=text_section(path)
            reports.append(dict(profile=profile,side=side,dll_sha256=sha(path),text_bytes=len(code),text_sha256=hashlib.sha256(code).hexdigest()))
    equal=text_section(folder/'release/arguments.dll')==text_section(folder/'release/explicit.dll')
    require(equal,'Optimized arguments/explicit actual .text differs')
    return dict(cases=len(rows),calls=count,output_sha256=digest.hexdigest(),reports=reports,optimized_twins_equal=equal,
                scope='Full scalar returns and actual PE .text; excludes elapsed time and process memory')

def prepare(cli,folder):
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for name in ['Arguments.sp','Explicit.sp','main.rs','probe.py']:shutil.copy2(HERE/name,source/name)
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
        for side in ['arguments','explicit']:
            require(shared.compiler_files(cli)==compiler,'Compiler changed before '+profile+' '+side)
            exports=[value for name,method in zip(NAMES,['Order','Generic','View','Defaults']) for value in ['--export',name+'=Api.'+method]]
            command(folder,['dotnet',cli,'build-library',source/(side.capitalize()+'.sp'),*exports,'--profile',profile,'-o',path/(side+'.dll')],profile+'-'+side+'.log',env)
            require(shared.compiler_files(cli)==compiler,'Compiler changed during '+profile+' '+side)
        rust=path/'rust.dll'
        command(folder,[rustc,source/'main.rs','--edition=2024','--target=x86_64-pc-windows-msvc','--crate-type=cdylib','--crate-name=constructor_arguments',
            '-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+features,
            '--remap-path-prefix='+str(source)+'=/sharpest-constructor',
            f'--emit=link={rust},obj={rust.with_suffix(".obj")},llvm-ir={rust.with_suffix(".ll")},asm={rust.with_suffix(".s")}'],profile+'-rust.log')
        for side in ['arguments','explicit','rust']:
            command(folder,[dumpbin,'/nologo','/disasm',path/(side+'.dll')],profile+'-'+side+'-disasm.txt')
            command(folder,[dumpbin,'/nologo','/headers','/exports','/imports','/pdata',path/(side+'.dll')],profile+'-'+side+'-pe.txt')
    save(folder/'correctness.json',correctness(folder));save(folder/'manifest.json',inventory(folder))

def verify(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact frozen inventory')
    report=correctness(folder);require(report==read(folder/'correctness.json'),'Fresh full-value replay')
    return dict(primary_baseline='Rust',correctness=report,manifest_sha256=sha(folder/'manifest.json'),timed=False)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args()
    paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':
        require(len(paths)==2,'prepare <cli.dll> <new-directory>');prepare(*paths)
    else:
        require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),indent=2))
