"""Build/replay single-value search and retain actual Sharpest/Rust code; no timing claim."""
import argparse
import ctypes
import datetime
import hashlib
import json
import os
from pathlib import Path
import shutil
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

def correctness(folder):
    count=0;digest=hashlib.sha256()
    for profile in ['dev','release']:
        for side in ['sharpest','rust']:
            dll=ctypes.CDLL(str(folder/profile/(side+'.dll')))
            for width,name in [(1,'bytes'),(2,'chars')]:
                names=[name] if side=='sharpest' else [name,'iter_'+name]
                functions=[getattr(dll,n) for n in names]
                for f in functions:f.argtypes=[ctypes.c_void_p,ctypes.c_int,ctypes.c_int];f.restype=ctypes.c_int
                for length in range(68):
                    for offset in range(4):
                        fill=0x8181 if width==2 else 0x81
                        source=((ctypes.c_uint16 if width==2 else ctypes.c_uint8)*(length+offset+1))(*([fill]*(length+offset+1)))
                        pointer=ctypes.addressof(source)+offset*width
                        for value in ([0,0x81,0xd800,0xffff,0x10000,-1] if width==2 else [0,0x80,0xff,0x100,-1]):
                            needle=value&((1<<(width*8))-1)
                            for index in [-1,*range(length)]:
                                if index>=0:source[offset+index]=needle;source[offset+length-1]=needle
                                before=bytes(source)
                                for name,f in zip(names,functions):
                                    actual=f(pointer,length,value)
                                    require(actual==index and bytes(source)==before,'Full return/input oracle '+str((profile,side,name,length,offset,value,index,actual)))
                                    digest.update(json.dumps([profile,side,name,length,offset,value,index,actual],separators=(',',':')).encode());count+=1
                                if index>=0:source[offset+index]=fill;source[offset+length-1]=fill
                for f in functions:require(f(None,0,0)==-1,'Empty null')
    return dict(calls=count,output_sha256=digest.hexdigest(),scope='Full returns and source bytes; separate compiler tests cover protected pages and resource traces')

def prepare(cli,folder):
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for name in ['Kernels.sp','main.rs','probe.py']:shutil.copy2(HERE/name,source/name)
    save(folder/'compiler.json',dict(cli=str(cli),files={p.name:sha(p) for p in sorted(cli.parent.iterdir()) if p.suffix in ['.dll','.json']}))
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))));dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    save(folder/'tools.json',dict(rustc=subprocess.check_output(['rustc','-vV'],text=True),dotnet=subprocess.check_output(['dotnet','--info'],text=True),
        target='x86_64-pc-windows-msvc',cpu='x86-64',features='-sse3,-ssse3,-sse4.1,-sse4.2,-avx,-avx2,-bmi,-bmi2',dumpbin=str(dumpbin),dumpbin_sha256=sha(dumpbin)))
    features=read(folder/'tools.json')['features'];env=os.environ.copy();env.update(SHARPEST_TARGET_CPU='x86-64',SHARPEST_TARGET_FEATURES=features)
    env.pop('SHARPEST_LLVM_PASSES',None)
    for profile,level in [('dev',0),('release',2)]:
        path=folder/profile;path.mkdir()
        command(folder,['dotnet',cli,'build-library',source/'Kernels.sp','--export','chars=Search.Chars','--export','bytes=Search.Bytes','--profile',profile,'-o',path/'sharpest.dll'],profile+'-sharpest.log',env)
        rust=path/'rust.dll'
        command(folder,['rustc',source/'main.rs','--edition=2024','--target=x86_64-pc-windows-msvc','--crate-type=cdylib','--crate-name=search',
            '-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+features,
            f'--emit=link={rust},obj={rust.with_suffix(".obj")},llvm-ir={rust.with_suffix(".ll")},asm={rust.with_suffix(".s")}'],profile+'-rust.log')
        for side in ['sharpest','rust']:
            command(folder,[dumpbin,'/nologo','/disasm',path/(side+'.dll')],profile+'-'+side+'-disasm.txt')
            command(folder,[dumpbin,'/nologo','/headers','/exports','/imports','/pdata',path/(side+'.dll')],profile+'-'+side+'-pe.txt')
    save(folder/'correctness.json',correctness(folder));save(folder/'manifest.json',inventory(folder))

def verify(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact frozen inventory')
    report=correctness(folder);require(report==read(folder/'correctness.json'),'Fresh full-value replay')
    return dict(correctness=report,manifest_sha256=sha(folder/'manifest.json'),timed=False)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args()
    paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':
        require(len(paths)==2,'prepare <cli.dll> <new-directory>');prepare(*paths)
    else:
        require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),indent=2))
