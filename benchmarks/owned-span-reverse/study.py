"""Build and replay owning-element Reverse against Rust slice::reverse; no timing claim.

prepare <cli.dll> <new-directory>; verify <directory>. No historical inputs needed.
"""
import argparse
import ctypes
from functools import cache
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


FILL=load('fill_resources',ROOT/'benchmarks/span-fill/study.py')
BASE=FILL.BASE
require,sha,read,save,command=FILL.require,FILL.sha,FILL.read,FILL.save,FILL.command
EXPORTS={'leaves':'Leaves','entries':'Entries'}


def policy():
    return dict(primary='Rust slice::reverse over Box owners and repr(C) inline owned Entry',timed=False,
        scope='Complete initialization of length+2 owners, middle-view reversal, full sentinel/payload fold and cleanup. Exact module heap requests including child owners; no elapsed-time, whole-process memory, GC or compile-time conclusion.')


def matrix():
    return [(n,s) for n in list(range(34))+[63,64,65,127,128,129,255,256,257,4096] for s in [-2147483648,-1,0,2147483647]]


def inputs():
    rows=matrix();return struct.pack('<i',len(rows))+b''.join(struct.pack('<ii',*c) for c in rows)


@cache
def expected(kernel,n,seed):
    result=n
    for i in range(n+2):
        j=n+1-i if 1<=i<=n else i
        fields=[BASE.i32(seed+j*31)]
        if kernel=='entries':fields.append(BASE.i32(seed+j*17))
        for item in fields:result=BASE.i32(result*31)^item
    return result


def element_size(kernel):return 16 if kernel=='entries' else 8


def prepare(cli,folder):
    require(not any(os.environ.get(n) for n in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']),'Default x86-64 O0/O2 required')
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for name in ['Kernels.sp','reference.rs']:shutil.copy2(Path(__file__).parent/name,source/name)
    shutil.copytree(cli.parent,folder/'compiler');cli=folder/'compiler'/cli.name
    save(folder/'plan.json',policy());save(folder/'compiler.json',dict(cli=str(cli),files={p.name:sha(p) for p in cli.parent.iterdir() if p.suffix in ['.dll','.json']}))
    save(folder/'versions.json',dict(rust=subprocess.check_output(['rustc','-vV'],text=True),dotnet=subprocess.check_output(['dotnet','--info'],text=True)))
    command(folder,['dotnet','restore','benchmarks/owned-span-reverse/Host.csproj','--locked-mode'],'host-restore.log')
    command(folder,['dotnet','build','benchmarks/owned-span-reverse/Host.csproj','-c','Release','--no-restore'],'host-build.log')
    shutil.copytree(ROOT/'benchmarks/owned-span-reverse/bin/Release/net10.0',folder/'host');(folder/'inputs.bin').write_bytes(inputs())
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))));dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    save(folder/'dumper.json',dict(path=str(dumpbin),sha256=sha(dumpbin)))
    for level,profile in [(0,'dev'),(2,'release')]:
        args=['dotnet',cli,'build-library',source/'Kernels.sp','--profile',profile,'-o',folder/f'sharpest-o{level}.dll']
        for name,method in EXPORTS.items():args+=['--export',name+'=Api.'+method]
        command(folder,args,f'sharpest-o{level}.log')
        command(folder,['rustc',source/'reference.rs','--edition=2024','--crate-type=cdylib','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','--emit=link,obj,llvm-ir,asm','--crate-name',f'rust_o{level}','--out-dir',folder],f'rust_o{level}.log')
        for name in [f'sharpest-o{level}',f'rust_o{level}']:
            command(folder,[dumpbin,'/nologo','/disasm','/symbols',folder/(name+('.obj' if name.startswith('sharpest') else '.o'))],name+'.object-disasm.txt')
            command(folder,[dumpbin,'/nologo','/disasm',folder/(name+'.dll')],name+'.disasm.txt')
            command(folder,[dumpbin,'/nologo','/headers','/exports','/imports','/pdata',folder/(name+'.dll')],name+'.pe.txt')
            command(folder,['dotnet',folder/'host/Host.dll',folder/(name+'.dll'),folder/'inputs.bin',folder/(name+'.outputs.bin')],name+'.json')
    save(folder/'prepared.json',{p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file()})


def verify(folder):
    require(read(folder/'plan.json')==policy(),'Fixed scope')
    for name,digest in read(folder/'prepared.json').items():require(sha(folder/name)==digest,'Frozen bytes '+name)
    for name in ['Kernels.sp','reference.rs']:require((folder/'source'/name).read_bytes()==(Path(__file__).parent/name).read_bytes(),'Actual benchmark source '+name)
    require((folder/'inputs.bin').read_bytes()==inputs(),'Independent complete inputs');reports=[]
    for name in ['sharpest-o0','rust_o0','sharpest-o2','rust_o2']:
        sharp=name.startswith('sharpest');report=read(folder/(name+'.json'));cases=matrix();names=list(EXPORTS)
        require(report['PrimaryBaseline']=='Rust' and report['Runtime']=='10.0.10','Observer runtime')
        require(report['LibrarySha256']==sha(folder/(name+'.dll')),'Observed library identity')
        wanted=[expected(k,*row) for row in cases for k in names]
        require((folder/(name+'.outputs.bin')).read_bytes()==struct.pack('<'+'i'*len(wanted),*wanted),'Complete recorded returns '+name)
        BASE.heap_check(report['Calibration'],0,1,17,17,{'17/0':1})
        require(report['Cases']==len(cases) and len(report['Rows'])==len(cases)*len(names),'Complete observation count')
        for row,(index,kernel) in zip(report['Rows'],[(i,k) for i in range(len(cases)) for k in names]):
            n,seed=cases[index];histogram=row['Heap']['AllocationHistogram'];amount=(n+2)*element_size(kernel);owners=n+2
            sizes={}
            for key,value in histogram.items():
                size,flags=map(int,key.split('/'));require(flags in [0,8],'Actual allocation flags');sizes[size]=sizes.get(size,0)+value
            require((row['Index'],row['Kernel'],row['Length'],row['Seed'])==(index,kernel,n,seed),'Observation identity')
            require(sizes=={amount:1,4:owners},'One exact buffer and one exact allocation per unique owner')
            BASE.heap_check(row['Heap'],expected(kernel,n,seed),1+owners,amount+4*owners,amount+4*owners,histogram)
        dll=ctypes.CDLL(str(folder/(name+'.dll')))
        for kernel in names:
            function=getattr(dll,kernel);function.argtypes=[ctypes.c_int,ctypes.c_int];function.restype=ctypes.c_int
            for n,seed in cases:require(function(n,seed)==expected(kernel,n,seed),'Fresh complete value '+name+'/'+kernel)
        functions=BASE.coff_functions(folder/(name+('.obj' if sharp else '.o')))
        reports.append(dict(name=name,recorded_values=len(wanted),fresh_values=len(wanted),heap_observations=1+len(report['Rows']),
            allocation_flags=sorted({int(k.split('/')[1]) for row in report['Rows'] for k in row['Heap']['AllocationHistogram']}),
            object_function_extents={k:len(functions[('sharpest_export_' if sharp else '')+k]) for k in names}))
    return dict(**policy(),cases=len(matrix()),reports=reports,codegen_scope='COFF export extents may include alignment or O0 thunks; actual worker disassembly is retained. Extents alone do not measure performance.')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==2,'prepare <cli.dll> <new-directory>');prepare(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),indent=2))
