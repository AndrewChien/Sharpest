"""Inline outputs: prepare <cli.dll> <new-directory>; verify <directory>. No timing claim."""
import argparse
import ctypes
import importlib.util
import json
import os
from pathlib import Path
import shutil
import struct
import subprocess

ROOT=Path(__file__).resolve().parents[2]

def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module

BASE=load('output_oracle',ROOT/'benchmarks/instance-generic-methods/verify.py')
TOOLS=load('output_tools',ROOT/'benchmarks/index-of-any/study.py')
require,sha,read,save,command=TOOLS.require,TOOLS.sha,TOOLS.read,TOOLS.save,TOOLS.command
NAMES=['inferred','typed','discard','owned','owned_discard']
MEMBERS=['Inferred','Typed','Discard','Owned','OwnedDiscard']

def policy():
    return dict(primary='Rust',timed=False,scope='Full int32 returns, calibrated target-module heap requests, COFF code. Excludes process memory and allocator metadata.')

def inputs():
    values,_=BASE.matrix()
    return struct.pack('<i',len(values))+b''.join(struct.pack('<iii',*v) for v in values)

def expected(a,b,flag):
    chosen=a if flag else b
    return [chosen,BASE.i32(a*31)^b,a,chosen,b]

def alignment_tail(data):
    # Canonical x86 multi-byte NOPs, optionally extended by operand/CS prefixes.
    while data.startswith(b'\x66'):data=data[1:]
    if data.startswith(b'\x2e'):data=data[1:]
    return data in [b'\x90',bytes.fromhex('0f1f00'),bytes.fromhex('0f1f4000'),
        bytes.fromhex('0f1f440000'),bytes.fromhex('0f1f8000000000'),bytes.fromhex('0f1f840000000000')]

def same_instructions(a,b):
    if a==b:return True
    shorter,longer=sorted([a,b],key=len)
    return shorter.endswith(b'\xc3') and longer.startswith(shorter) and alignment_tail(longer[len(shorter):])

def relocations(path):
    data=path.read_bytes();_,count,_,table,total,_,_=struct.unpack_from('<HHIIIHH',data)
    strings=table+total*18;symbols={};functions=[];index=0
    while index<total:
        raw,offset,section,kind,_,aux=struct.unpack_from('<8sIhHBB',data,table+index*18)
        if raw[:4]==b'\0'*4:
            start=strings+struct.unpack_from('<I',raw,4)[0];name=data[start:data.index(b'\0',start)].decode()
        else:name=raw.rstrip(b'\0').decode()
        symbols[index]=name
        if section>0 and kind&0x20:functions.append((name,section,offset))
        index+=1+aux
    result={}
    for name,section,start in functions:
        at=20+(section-1)*40;size=struct.unpack_from('<I',data,at+16)[0]
        end=min([offset for _,sec,offset in functions if sec==section and offset>start] or [size])
        table=struct.unpack_from('<I',data,at+24)[0];count=struct.unpack_from('<H',data,at+32)[0];rows=[]
        for i in range(count):
            offset,target,kind=struct.unpack_from('<IIH',data,table+i*10)
            if start<=offset<end:rows.append((offset-start,kind,symbols[target]))
        result[name]=rows
    return result

def prepare(cli,folder):
    require(not any(os.environ.get(n) for n in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']),'Default backend configuration')
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for n in ['Kernels.sp','reference.rs']:shutil.copy2(Path(__file__).parent/n,source/n)
    save(folder/'plan.json',policy())
    save(folder/'compiler.json',dict(cli=str(cli),files={p.name:sha(p) for p in cli.parent.iterdir() if p.suffix in ['.dll','.json']}))
    save(folder/'versions.json',dict(rust=subprocess.check_output(['rustc','-vV'],text=True),dotnet=subprocess.check_output(['dotnet','--info'],text=True)))
    command(folder,['dotnet','restore','benchmarks/output-declarations/Host.csproj','--locked-mode'],'host-restore.log')
    command(folder,['dotnet','build','benchmarks/output-declarations/Host.csproj','-c','Release','--no-restore'],'host-build.log')
    shutil.copytree(ROOT/'benchmarks/output-declarations/bin/Release/net10.0',folder/'host')
    (folder/'inputs.bin').write_bytes(inputs())
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))));dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    save(folder/'dumper.json',dict(path=str(dumpbin),sha256=sha(dumpbin)))
    for level,profile in [(0,'dev'),(2,'release')]:
        args=['dotnet',cli,'build-library',source/'Kernels.sp','--profile',profile,'-o',folder/f'sharpest-o{level}.dll']
        for n,member in zip(NAMES,MEMBERS):
            args+=['--export',n+'=Api.'+member,'--export',n+'_control=Api.'+member+'Control']
        command(folder,args,f'sharpest-o{level}.log')
        command(folder,['rustc',source/'reference.rs','--edition=2024','--crate-type=cdylib','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','--emit=link,obj,llvm-ir,asm','--crate-name',f'rust_o{level}','--out-dir',folder],f'rust_o{level}.log')
        for n in [f'sharpest-o{level}',f'rust_o{level}']:
            command(folder,[dumpbin,'/nologo','/disasm',folder/(n+'.dll')],n+'.disasm.txt')
            command(folder,[dumpbin,'/nologo','/headers','/exports','/imports','/pdata',folder/(n+'.dll')],n+'.pe.txt')
            command(folder,['dotnet',folder/'host/Host.dll',folder/(n+'.dll'),folder/'inputs.bin',folder/(n+'.outputs.bin')],n+'.json')
    for n,d in read(folder/'compiler.json')['files'].items():require(sha(cli.parent/n)==d,'Compiler stayed fixed '+n)
    save(folder/'prepared.json',{p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file()})

def verify(folder):
    require(read(folder/'plan.json')==policy(),'Fixed policy')
    prepared=read(folder/'prepared.json')
    require({p.relative_to(folder).as_posix() for p in folder.rglob('*') if p.is_file()}==set(prepared)|{'prepared.json'},'Complete prepared inventory')
    for n,d in prepared.items():require(sha(folder/n)==d,'Frozen bytes '+n)
    require((folder/'inputs.bin').read_bytes()==inputs(),'Independent full inputs')
    values,_=BASE.matrix();sampled=[i for i in range(len(values)) if i<16 or i%4096==0];reports=[]
    for name in ['sharpest-o0','rust_o0','sharpest-o2','rust_o2']:
        sharp=name.startswith('sharpest');names=NAMES+[n+'_control' for n in NAMES] if sharp else NAMES
        wanted=[v for row in values for v in expected(*row)*(2 if sharp else 1)]
        report=read(folder/(name+'.json'))
        require(report['PrimaryBaseline']=='Rust' and report['Runtime']=='10.0.10','Observer scope/runtime')
        require(report['LibrarySha256']==sha(folder/(name+'.dll')),'Actual DLL identity')
        require(report['Names']==names and report['Count']==len(values),'Complete kernel/input inventory')
        require((folder/(name+'.outputs.bin')).read_bytes()==struct.pack('<'+'i'*len(wanted),*wanted),'Every recorded return '+name)
        BASE.heap_check(report['Calibration'],0,1,17,17,{'17/0':1})
        rows=[(i,k) for i in sampled for k in names]
        require(len(rows)==len(report['Observations']),'Complete heap inventory')
        for observed,(i,k) in zip(report['Observations'],rows):
            require((observed['Index'],observed['Kernel'])==(i,k),'Heap identity')
            base=k.removesuffix('_control');own=base.startswith('owned');value=expected(*values[i])[NAMES.index(base)]
            BASE.heap_check(observed['Heap'],value,int(own),4 if own else 0,4 if own else 0,{('4/8' if sharp else '4/0'):1} if own else {})
        library=ctypes.CDLL(str(folder/(name+'.dll')));functions=[getattr(library,k) for k in names]
        for f in functions:f.argtypes=[ctypes.c_int]*3;f.restype=ctypes.c_int
        for row in values:require([f(*row) for f in functions]==expected(*row)*(2 if sharp else 1),'Fresh full return '+name)
        reports.append(dict(name=name,recorded_values=len(wanted),fresh_values=len(wanted),heap_observations=1+len(rows)))
    sharp=BASE.coff_functions(folder/'sharpest-o2.obj');rust=BASE.coff_functions(folder/'rust_o2.o')
    calls=relocations(folder/'sharpest-o2.obj')
    controls={n:dict(object_extent_identical=sharp['sharpest_export_'+n]==sharp['sharpest_export_'+n+'_control'],
        instructions_identical=same_instructions(sharp['sharpest_export_'+n],sharp['sharpest_export_'+n+'_control']),
        relocations_identical=calls['sharpest_export_'+n]==calls['sharpest_export_'+n+'_control']) for n in NAMES}
    require(all(c['instructions_identical'] and c['relocations_identical'] for c in controls.values()),'Inline and explicit-local O2 instructions/targets')
    codegen={n:dict(sharpest_extent=len(sharp['sharpest_export_'+n]),rust_extent=len(rust[n]),
        rust_prefix_identical=sharp['sharpest_export_'+n][:len(rust[n])]==rust[n]) for n in NAMES}
    return dict(**policy(),reports=reports,explicit_local_controls=controls,codegen=codegen,
        codegen_scope='COFF extents include alignment and unresolved relocations; inspect retained disassembly. Equality is a scoped codegen check, not timing evidence.')

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':require(len(paths)==2,'prepare <cli> <new-directory>');prepare(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),indent=2))
