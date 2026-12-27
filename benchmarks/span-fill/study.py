"""Span Fill/Clear vs scalar controls and Rust: prepare <cli.dll> <new-dir>; verify <dir>.

Records actual O0/O2 values, calibrated module heap and COFF/disassembly.
No elapsed-time claim; no historical dependencies.
"""
import argparse
import ctypes
from functools import cache
import importlib.util
import json
import os
from pathlib import Path
import random
import shutil
import struct
import subprocess

ROOT=Path(__file__).resolve().parents[2]
def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module
BASE=load('copy_oracle',ROOT/'benchmarks/instance-generic-methods/verify.py')
TOOLS=load('copy_tools',ROOT/'benchmarks/index-of-any/study.py')
require,sha,read,save,command=TOOLS.require,TOOLS.sha,TOOLS.read,TOOLS.save,TOOLS.command
EXPORTS={'ints': 'Int', 'ints_loop': 'IntLoop', 'bytes': 'Byte', 'bytes_loop': 'ByteLoop', 'chars': 'Char', 'chars_loop': 'CharLoop', 'pairs': 'Pair', 'pairs_loop': 'PairLoop', 'clear': 'Clear', 'clear_loop': 'ClearLoop', 'nullable': 'Nullable', 'nullable_loop': 'NullableLoop', 'tiny':'Tiny','tiny_loop':'TinyLoop','padded':'Padded','padded_loop':'PaddedLoop','nested':'Nested','nested_loop':'NestedLoop','wide':'Wide','wide_loop':'WideLoop'}
RUST=list(EXPORTS)

def policy():
    return dict(primary='Rust',rust_initializers=['zeroed-then-loop','iterator-collect'],timed=False,scope='Complete int32 returns; actual module HeapAlloc/HeapFree requests and flags. Excludes whole-process memory, allocator metadata and elapsed performance.')

def matrix():
    lengths=list(range(34))+[63,64,65,127,128,129,255,256,257,4096,4097,65536]
    cases=[(n,s) for n in lengths for s in [-2**31,-1,0,7,65535,2**31-1]]
    rng=random.Random(189)
    return cases+[(rng.randrange(8193),rng.randrange(-2**31,2**31)) for _ in range(64)]

def inputs():
    cases=matrix();return struct.pack('<i',len(cases))+b''.join(struct.pack('<ii',*c) for c in cases)

@cache
def expected(kernel,n,seed):
    kind=kernel.removesuffix('_loop');result=n
    value=BASE.i32(seed*13+7)
    for i in range(n+2):
        edge=i==0 or i==n+1
        original=BASE.i32(seed+i*31)
        if kind=='tiny':fields=[(seed+i)&1,((seed>>1)+i)&1] if edge else [seed&1,(seed>>1)&1]
        elif kind=='padded':fields=[BASE.i32(seed+i*17),original&255] if edge else [seed^1515870810,value&255]
        elif kind in ['nested','wide']:
            fields=[original&255,(seed+i)&1,BASE.i32(seed+i*17)] if edge else [value&255,seed&1,seed^1515870810]
            if kind=='wide':fields+= [(seed+i*13)&255,((seed+i)>>1)&1,BASE.i32(seed+i*29)] if edge else [(value+3)&255,(seed>>1)&1,seed^858993459]
        elif kind=='pairs':
            fields=[original&255,(seed+i)&1,BASE.i32(seed+i*17)] if edge else [value&255,seed&1,seed^1515870810]
        elif kind=='nullable':fields=[(seed+i)&1 if edge else 2]
        else:
            item=original if edge else 0 if kind=='clear' else value
            fields=[item&255 if kind=='bytes' else item&65535 if kind=='chars' else item]
        for item in fields:result=BASE.i32(result*31)^item
    return result

def element_size(kernel):return 16 if kernel.startswith('wide') else 8 if kernel.startswith(('pairs','padded','nested')) else 4 if kernel.startswith(('ints','clear')) else 2 if kernel.startswith(('chars','tiny')) else 1

def prepare(cli,folder):
    require(not any(os.environ.get(n) for n in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']),'Default x86-64 O0/O2 required')
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for name in ['Kernels.sp','reference.rs','reference-from-iter.rs']:shutil.copy2(Path(__file__).parent/name,source/name)
    shutil.copytree(cli.parent,folder/'compiler')
    cli=folder/'compiler'/cli.name
    save(folder/'plan.json',policy());save(folder/'compiler.json',dict(cli=str(cli),files={p.name:sha(p) for p in cli.parent.iterdir() if p.suffix in ['.dll','.json']}))
    save(folder/'versions.json',dict(rust=subprocess.check_output(['rustc','-vV'],text=True),dotnet=subprocess.check_output(['dotnet','--info'],text=True)))
    command(folder,['dotnet','restore','benchmarks/span-fill/Host.csproj','--locked-mode'],'host-restore.log')
    command(folder,['dotnet','build','benchmarks/span-fill/Host.csproj','-c','Release','--no-restore'],'host-build.log')
    shutil.copytree(ROOT/'benchmarks/span-fill/bin/Release/net10.0',folder/'host')
    (folder/'inputs.bin').write_bytes(inputs())
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))));dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    save(folder/'dumper.json',dict(path=str(dumpbin),sha256=sha(dumpbin)))
    for level,profile in [(0,'dev'),(2,'release')]:
        args=['dotnet',cli,'build-library',source/'Kernels.sp','--profile',profile,'-o',folder/f'sharpest-o{level}.dll']
        for name,method in EXPORTS.items():args+=['--export',name+'=Api.'+method]
        command(folder,args,f'sharpest-o{level}.log')
        for stem,rust_source in [('rust','reference.rs'),('rust_from_iter','reference-from-iter.rs')]:
            command(folder,['rustc',source/rust_source,'--edition=2024','--crate-type=cdylib','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','--emit=link,obj,llvm-ir,asm','--crate-name',f'{stem}_o{level}','--out-dir',folder],f'{stem}_o{level}.log')
        for name in [f'sharpest-o{level}',f'rust_o{level}',f'rust_from_iter_o{level}']:
            command(folder,[dumpbin,'/nologo','/disasm','/symbols',folder/(name+('.obj' if name.startswith('sharpest') else '.o'))],name+'.object-disasm.txt')
            command(folder,[dumpbin,'/nologo','/disasm',folder/(name+'.dll')],name+'.disasm.txt')
            command(folder,[dumpbin,'/nologo','/headers','/exports','/imports','/pdata',folder/(name+'.dll')],name+'.pe.txt')
            command(folder,['dotnet',folder/'host/Host.dll',folder/(name+'.dll'),folder/'inputs.bin',folder/(name+'.outputs.bin')],name+'.json')
    save(folder/'prepared.json',{p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file()})

def verify(folder):
    require(read(folder/'plan.json')==policy(),'Fixed scope')
    for name,digest in read(folder/'prepared.json').items():require(sha(folder/name)==digest,'Frozen bytes '+name)
    require((folder/'inputs.bin').read_bytes()==inputs(),'Independent complete inputs')
    reports=[]
    for name in ['Kernels.sp','reference.rs','reference-from-iter.rs']:
        require((folder/'source'/name).read_bytes()==(Path(__file__).parent/name).read_bytes(),'Actual benchmark source '+name)
    for name in ['sharpest-o0','rust_o0','rust_from_iter_o0','sharpest-o2','rust_o2','rust_from_iter_o2']:
        sharp=name.startswith('sharpest');names=list(EXPORTS) if sharp else RUST
        report=read(folder/(name+'.json'));cases=matrix()
        require(report['PrimaryBaseline']=='Rust' and report['Runtime']=='10.0.10','Observer runtime')
        require(report['LibrarySha256']==sha(folder/(name+'.dll')),'Observed library identity')
        wanted=[expected(k,*row) for row in cases for k in names]
        require((folder/(name+'.outputs.bin')).read_bytes()==struct.pack('<'+'i'*len(wanted),*wanted),'Complete recorded returns '+name)
        BASE.heap_check(report['Calibration'],0,1,17,17,{'17/0':1})
        require(report['Cases']==len(cases) and len(report['Rows'])==len(cases)*len(names),'Complete observation count')
        for row,(index,kernel) in zip(report['Rows'],[(i,k) for i in range(len(cases)) for k in names]):
            n,seed=cases[index]
            require((row['Index'],row['Kernel'],row['Length'],row['Seed'])==(index,kernel,n,seed),'Observation identity')
            amount=(n+2)*element_size(kernel);histogram=row['Heap']['AllocationHistogram']
            require(histogram and all(int(k.split('/')[1]) in [0,8] for k in histogram),'Actual allowed allocation flags')
            require(sum(histogram.values())==1 and all(int(k.split('/')[0])==amount for k in histogram),'Exact requested buffer')
            BASE.heap_check(row['Heap'],expected(kernel,n,seed),1,amount,amount,histogram)
        dll=ctypes.CDLL(str(folder/(name+'.dll')))
        for kernel in names:
            function=getattr(dll,kernel);function.argtypes=[ctypes.c_int,ctypes.c_int];function.restype=ctypes.c_int
            for n,seed in cases:require(function(n,seed)==expected(kernel,n,seed),'Fresh complete value '+name+'/'+kernel)
        functions=BASE.coff_functions(folder/(name+('.obj' if sharp else '.o')))
        reports.append(dict(name=name,recorded_values=len(wanted),fresh_values=len(wanted),heap_observations=1+len(report['Rows']),
            allocation_flags=sorted({int(k.split('/')[1]) for row in report['Rows'] for k in row['Heap']['AllocationHistogram']}),
            object_function_extents={k:len(functions[('sharpest_export_' if sharp else '')+k]) for k in names}))
    return dict(**policy(),cases=len(matrix()),reports=reports,
        codegen_scope='COFF export extents may include alignment or O0 thunks; actual Rust and Sharpest disassembly retained. Extents alone do not measure performance.')

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':require(len(paths)==2,'prepare <cli> <new-dir>');prepare(*paths)
    else:require(len(paths)==1,'verify <dir>');print(json.dumps(verify(paths[0]),indent=2))
