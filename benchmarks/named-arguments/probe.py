"""Build and independently replay named/positional Sharpest and Rust scalar calls; no timing claim."""
import argparse
import ctypes
import datetime
import hashlib
import itertools
import json
import os
from pathlib import Path
import random
import shutil
import struct
import subprocess

HERE=Path(__file__).resolve().parent

def require(ok,message):
    if not ok:raise ValueError(message)

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()

def read(path):return json.loads(path.read_text(encoding='utf-8'))

def save(path,value):
    with path.open('x',encoding='utf-8') as stream:json.dump(value,stream,ensure_ascii=False,indent=2)

def command(folder,args,name,env=None):
    args=list(map(str,args));start=datetime.datetime.now(datetime.timezone.utc).isoformat()
    with (folder/name).open('xb') as log:
        result=subprocess.run(args,stdout=log,stderr=subprocess.STDOUT,env=env)
    save(folder/(name+'.json'),dict(command=args,exit_code=result.returncode,started=start))
    require(result.returncode==0,'Command failed; retained '+str(folder/name))

def inventory(folder):
    return {p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file() and p!=folder/'manifest.json'}

def i32(value):return (value+2**31)%2**32-2**31

def expected(a,b,c):
    return [i32((b*31+c*7+a)^((a*17+b)*17+c)),a if c!=0 else b,i32((b*31)^a^c)]

def matrix():
    edges=[-2**31,-2**31+1,-65536,-1,0,1,255,256,65535,65536,2**31-1]
    values=list(itertools.product(edges,repeat=3));rng=random.Random(227)
    return values+[tuple(rng.randrange(-2**31,2**31) for _ in range(3)) for _ in range(4096)]

def text_section(path):
    data=path.read_bytes();pe=struct.unpack_from('<I',data,0x3c)[0]
    count=struct.unpack_from('<H',data,pe+6)[0];at=pe+24+struct.unpack_from('<H',data,pe+20)[0]
    for index in range(count):
        section=at+index*40
        if data[section:section+8].rstrip(b'\0')==b'.text':
            size,offset=struct.unpack_from('<II',data,section+16);return data[offset:offset+size]
    raise ValueError('Missing .text '+str(path))

def correctness(folder):
    count=0;digest=hashlib.sha256();rows=matrix();reports=[]
    for profile in ['dev','release']:
        for side in ['named','positional','rust']:
            path=folder/profile/(side+'.dll');dll=ctypes.CDLL(str(path))
            functions=[getattr(dll,name) for name in ['order','generic','reference']]
            for function in functions:function.argtypes=[ctypes.c_int32]*3;function.restype=ctypes.c_int32
            for values in rows:
                for name,function,want in zip(['order','generic','reference'],functions,expected(*values)):
                    actual=function(*values)
                    require(actual==want,'Full return oracle '+str((profile,side,name,values,want,actual)))
                    digest.update(struct.pack('<i',actual));count+=1
            code=text_section(path)
            reports.append(dict(profile=profile,side=side,dll_sha256=sha(path),text_bytes=len(code),text_sha256=hashlib.sha256(code).hexdigest()))
    twin_equal=text_section(folder/'release/named.dll')==text_section(folder/'release/positional.dll')
    require(twin_equal,'Optimized named/positional actual .text differs; inspect before claiming no observed overhead')
    return dict(cases=len(rows),calls=count,output_sha256=digest.hexdigest(),reports=reports,optimized_twins_equal=twin_equal,
                scope='Full scalar returns and actual PE .text; excludes elapsed time and process memory')

def compiler_files(cli):
    return {p.name:sha(p) for p in sorted(cli.parent.iterdir()) if p.suffix in ['.dll','.json']}

def prepare(cli,folder):
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for name in ['Named.sp','Positional.sp','main.rs','probe.py']:shutil.copy2(HERE/name,source/name)
    compiler=compiler_files(cli);save(folder/'compiler.json',dict(cli=str(cli),files=compiler))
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
        for side in ['named','positional']:
            require(compiler_files(cli)==compiler,'Compiler changed before '+profile+' '+side)
            command(folder,['dotnet',cli,'build-library',source/(side.capitalize()+'.sp'),'--export','order=Api.Order','--export','generic=Api.Generic',
                '--export','reference=Api.Ref','--profile',profile,'-o',path/(side+'.dll')],profile+'-'+side+'.log',env)
            require(compiler_files(cli)==compiler,'Compiler changed during '+profile+' '+side)
        rust=path/'rust.dll'
        command(folder,[rustc,source/'main.rs','--edition=2024','--target=x86_64-pc-windows-msvc','--crate-type=cdylib','--crate-name=named_arguments',
            '-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+features,
            f'--emit=link={rust},obj={rust.with_suffix(".obj")},llvm-ir={rust.with_suffix(".ll")},asm={rust.with_suffix(".s")}'],profile+'-rust.log')
        for side in ['named','positional','rust']:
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
