"""Generic records versus Rust values/layouts/actual heap: prepare <cli> <new-dir>; verify <dir>.

No timing claim. Reuses the established instance-method input matrix and IAT observer.
"""
import argparse
import ctypes
import importlib.util
import json
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess

ROOT=Path(__file__).resolve().parents[2]
def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
BASE=load('record_oracle',ROOT/'benchmarks/instance-generic-methods/verify.py')
TOOLS=load('record_tools',ROOT/'benchmarks/index-of-any/study.py')
require,sha,read,save,command=TOOLS.require,TOOLS.sha,TOOLS.read,TOOLS.save,TOOLS.command
NAMES=['choose','swapped','pack','owned','buffer','direct','equal','hash']

def policy():
    return dict(primary='Rust',timed=False,scope='Complete int32 values; actual module HeapAlloc/HeapFree requests; repr(C) layout controls. Excludes whole-process memory and allocator metadata.')

def prepare(cli,folder):
    require(not any(os.environ.get(n) for n in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']),'Default x86-64 O0/O2 required')
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for n in ['Kernels.sp','Layout.sp','reference.rs']:shutil.copy2(Path(__file__).parent/n,source/n)
    save(folder/'plan.json',policy());save(folder/'compiler.json',dict(cli=str(cli),files={p.name:sha(p) for p in cli.parent.iterdir() if p.suffix in ['.dll','.json']}))
    save(folder/'versions.json',dict(rust=subprocess.check_output(['rustc','-vV'],text=True),dotnet=subprocess.check_output(['dotnet','--info'],text=True)))
    command(folder,['dotnet','restore','benchmarks/instance-generic-methods/Host.csproj','--locked-mode'],'host-restore.log')
    command(folder,['dotnet','build','benchmarks/instance-generic-methods/Host.csproj','-c','Release','--no-restore'],'host-build.log')
    shutil.copytree(ROOT/'benchmarks/instance-generic-methods/bin/Release/net10.0',folder/'host')
    (folder/'inputs.bin').write_bytes(BASE.inputs_bytes())
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))));dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    save(folder/'dumper.json',dict(path=str(dumpbin),sha256=sha(dumpbin)))
    command(folder,['dotnet',cli,'layout',source/'Kernels.sp',source/'Layout.sp'],'sharpest-layout.txt')
    for level,profile in [(0,'dev'),(2,'release')]:
        args=['dotnet',cli,'build-library',source/'Kernels.sp','--profile',profile,'-o',folder/f'sharpest-o{level}.dll']
        for n in NAMES:args+=['--export',n+'=Api.'+n.title()]
        command(folder,args,f'sharpest-o{level}.log')
        command(folder,['rustc',source/'reference.rs','--edition=2024','--crate-type=cdylib','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','--emit=link,obj,llvm-ir,asm','--crate-name',f'rust_o{level}','--out-dir',folder],f'rust_o{level}.log')
        for n in [f'sharpest-o{level}',f'rust_o{level}']:
            command(folder,[dumpbin,'/nologo','/disasm',folder/(n+'.dll')],n+'.disasm.txt')
            command(folder,[dumpbin,'/nologo','/headers','/exports','/imports','/pdata',folder/(n+'.dll')],n+'.pe.txt')
            command(folder,['dotnet',folder/'host/Host.dll',folder/(n+'.dll'),folder/'inputs.bin',folder/(n+'.outputs.bin')],n+'.json')
    command(folder,['rustc',source/'reference.rs','--edition=2024','--cfg','layout_probe','-C','opt-level=2','-C','panic=abort','-o',folder/'layout.exe'],'rust-layout-build.log')
    command(folder,[folder/'layout.exe'],'rust-layout.txt')
    for n,d in read(folder/'compiler.json')['files'].items():require(sha(cli.parent/n)==d,'Actual compiler stayed fixed '+n)
    save(folder/'prepared.json',{p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file()})

def verify(folder):
    require(read(folder/'plan.json')==policy(),'Fixed scope')
    for n,d in read(folder/'prepared.json').items():require(sha(folder/n)==d,'Frozen bytes '+n)
    require((folder/'inputs.bin').read_bytes()==BASE.inputs_bytes(),'Exact independent inputs')
    values,buffers=BASE.matrix();sampled=[i for i in range(len(values)) if i<16 or i%4096==0]
    expected=[v for row in values for v in BASE.scalar_expected(*row)]+[v for row in buffers for v in [BASE.buffer_expected(*row)]*2]
    expected_bytes=struct.pack('<'+'i'*len(expected),*expected);reports=[]
    for n in ['sharpest-o0','rust_o0','sharpest-o2','rust_o2']:
        sharp=n.startswith('sharpest');report=read(folder/(n+'.json'))
        require(report['PrimaryBaseline']=='Rust' and report['Runtime']=='10.0.10','Observer runtime')
        require(report['LibrarySha256']==sha(folder/(n+'.dll')),'Observed library identity')
        require((folder/(n+'.outputs.bin')).read_bytes()==expected_bytes,'Every recorded return '+n)
        require((report['ScalarCases'],report['BufferCases'])==(len(values),len(buffers)),'Complete recorded matrix')
        BASE.heap_check(report['Calibration'],0,1,17,17,{'17/0':1})
        rows=[(i,k) for i in sampled for k in ['choose','swapped','pack','owned']]
        require(len(report['Observations'])==len(rows),'All scalar heap observations')
        for row,(i,k) in zip(report['Observations'],rows):
            require((row['Index'],row['Kernel'])==(i,k),'Heap observation identity')
            owned=k=='owned';output=BASE.scalar_expected(*values[i])[['choose','swapped','pack','owned'].index(k)]
            BASE.heap_check(row['Heap'],output,2 if owned else 0,8 if owned else 0,8 if owned else 0,{('4/8' if sharp else '4/0'):2} if owned else {})
        rows=[(i,k) for i in range(len(buffers)) for k in ['buffer','direct']]
        require(len(report['Buffers'])==len(rows),'All buffer heap observations')
        for row,(i,k) in zip(report['Buffers'],rows):
            length,seed=buffers[i];require((row['Index'],row['Kernel'],row['Length'],row['Seed'])==(i,k,length,seed),'Buffer identity')
            BASE.heap_check(row['Heap'],BASE.buffer_expected(length,seed),2 if length else 0,length*4,length*4,{str(length*2)+('/0' if sharp else '/8'):2} if length else {})
        dll=ctypes.CDLL(str(folder/(n+'.dll')));functions=[getattr(dll,k) for k in NAMES]
        for f in functions[:4]+functions[6:]:f.argtypes=[ctypes.c_int]*3;f.restype=ctypes.c_int
        for f in functions[4:6]:f.argtypes=[ctypes.c_int]*2;f.restype=ctypes.c_int
        for a,b,flag in values:
            wanted=BASE.scalar_expected(a,b,flag)+[int(a==b),BASE.i32(a*-1521134295+b)]
            require([f(a,b,flag) for f in functions[:4]+functions[6:]]==wanted,'Fresh full scalar value '+n)
        for length,seed in buffers:require([f(length,seed) for f in functions[4:6]]==[BASE.buffer_expected(length,seed)]*2,'Fresh buffer value '+n)
        objects=BASE.coff_functions(folder/(n+('.obj' if sharp else '.o')))
        extents={k:len(objects[('sharpest_export_' if sharp else '')+k]) for k in NAMES}
        reports.append(dict(name=n,recorded_values=len(expected),fresh_values=len(values)*6+len(buffers)*2,heap_observations=1+len(report['Observations'])+len(report['Buffers']),object_function_bytes=extents))
    layouts={};active=None
    for line in (folder/'sharpest-layout.txt').read_text(encoding='utf-8-sig').splitlines():
        m=re.fullmatch(r'struct ((?:Packet<.*>|Pair<int>)): size=(\d+), align=(\d+),.*',line)
        if m:active=m[1];layouts[active]=[int(m[2]),int(m[3]),[]]
        elif line.startswith('  +') and active:layouts[active][2].append(int(line.split()[0][1:]))
        else:active=None
    rust={}
    for line in (folder/'rust-layout.txt').read_text(encoding='utf-8-sig').splitlines():
        m=re.fullmatch(r'(.+): size=(\d+), align=(\d+), offsets=(\d+),(\d+)',line);require(m is not None,'Rust layout row')
        rust[m[1]]=[int(m[2]),int(m[3]),[int(m[4]),int(m[5])]]
    require(layouts==rust and len(layouts)==8,'All eight actual Rust repr(C) layouts')
    sharp=BASE.coff_functions(folder/'sharpest-o2.obj');rust=BASE.coff_functions(folder/'rust_o2.o')
    matches={k:dict(sharpest_extent=len(sharp['sharpest_export_'+k]),rust_extent=len(rust[k]),
        rust_prefix_identical=sharp['sharpest_export_'+k][:len(rust[k])]==rust[k]) for k in ['choose','swapped','pack','equal','hash']}
    return dict(**policy(),reports=reports,layouts=layouts,codegen=matches,
        generic_direct_buffer_objects_equal=sharp['sharpest_export_buffer']==sharp['sharpest_export_direct'],
        codegen_scope='COFF export symbol extents include trailing alignment; dev exports can be thunks. Prefix checks compare actual O2 bytes; inspect retained disassembly before interpreting padding or cost.')

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':require(len(paths)==2,'prepare <cli> <new-dir>');prepare(*paths)
    else:require(len(paths)==1,'verify <dir>');print(json.dumps(verify(paths[0]),indent=2))
