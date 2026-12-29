"""Replay declaration initializers against Rust Box; code/layout and observed requests, no timing claim."""
import argparse
import ctypes
import hashlib
import importlib.util
import itertools
import os
from pathlib import Path
import random
import re
import shutil
import struct
import subprocess
import json

HERE=Path(__file__).resolve().parent
SHARED=HERE/'shared.py' if (HERE/'shared.py').is_file() else HERE.parent/'named-arguments/probe.py'
spec=importlib.util.spec_from_file_location('member_initializer_shared',SHARED)
shared=importlib.util.module_from_spec(spec);spec.loader.exec_module(shared)
require=shared.require;sha=shared.sha;save=shared.save;read=shared.read
command=shared.command;inventory=shared.inventory;text_section=shared.text_section
SIDES=['properties','fields','rust','rust-observed']
NAMES=['scalar','owned','generic','defaults']


def i32(value):return (value+2**31)%2**32-2**31


def expected(a,b,c):
    return [i32((b*31+49+c*7+a)^i32(a*17+b)^c),i32(c*31+b),i32(a*b+c),i32((21+b*3)^i32(a+c))]


def matrix():
    edges=[-2**31,-2**31+1,-65536,-1,0,1,255,256,65535,65536,2**31-1]
    rng=random.Random(255)
    return list(itertools.product(edges,repeat=3))+[tuple(rng.randrange(-2**31,2**31) for _ in range(3)) for _ in range(4096)]


def exported_code(folder,side):
    """The four release kernels are linear; validate displayed bytes against the PE."""
    data=(folder/'release'/(side+'.dll')).read_bytes();pe=struct.unpack_from('<I',data,0x3c)[0]
    require(struct.unpack_from('<H',data,pe+24)[0]==0x20b,'PE32+ image')
    base=struct.unpack_from('<Q',data,pe+48)[0]
    count=struct.unpack_from('<H',data,pe+6)[0];at=pe+24+struct.unpack_from('<H',data,pe+20)[0]
    sections=[struct.unpack_from('<IIII',data,at+i*40+8) for i in range(count)]
    def offset(rva):
        for size,start,raw,position in sections:
            if start<=rva<start+size:
                require(rva-start<raw,'RVA in initialized bytes');return position+rva-start
        raise ValueError('Missing RVA '+str(rva))
    exports=(folder/('release-'+side+'-pe.txt')).read_text()
    disasm=(folder/('release-'+side+'-disasm.txt')).read_text().splitlines();result={}
    for rva,name in re.findall(r'^\s+\d+\s+[0-9A-F]+\s+([0-9A-F]{8})\s+(scalar|owned|generic|defaults)(?:\s+=.*)?$',exports,re.M):
        start=int(rva,16);index=next(i for i,line in enumerate(disasm) if line.startswith('  '+format(base+start,'016X')+':'))
        code=bytearray();instructions=[]
        for line in disasm[index:]:
            continuation=re.fullmatch(r' {20}((?:[0-9A-F]{2} ?)+)',line)
            if continuation:
                require(bool(instructions),'Continuation follows an instruction')
                encoded=bytes.fromhex(continuation.group(1));position=offset(start+len(code))
                require(data[position:position+len(encoded)]==encoded,'Continuation matches actual DLL')
                code.extend(encoded);continue
            match=re.fullmatch(r'  ([0-9A-F]{16}): ((?:[0-9A-F]{2} )+)\s+(\S.*)',line)
            require(match is not None,'Complete instruction '+line)
            address,encoded,instruction=match.groups();encoded=bytes.fromhex(encoded)
            require(int(address,16)==base+start+len(code),'Contiguous kernel bytes')
            require(data[offset(int(address,16)-base):offset(int(address,16)-base)+len(encoded)]==encoded,'Disassembly matches actual DLL')
            mnemonic=instruction.split()[0];require(not mnemonic.startswith('j'),'Linear kernel scope')
            code.extend(encoded);instructions.append(' '.join(instruction.split()))
            if mnemonic=='ret':break
        require(instructions[-1]=='ret','Complete kernel return')
        result[name]=dict(rva=start,bytes=len(code),sha256=hashlib.sha256(code).hexdigest(),hex=code.hex(),
                          instructions=instructions,calls=sum(i.startswith('call ') for i in instructions))
    require(set(result)==set(NAMES),'Every actual exported kernel')
    return result


def correctness(folder):
    rows=matrix();reports=[];digest=hashlib.sha256();calls=0;observations=[];layouts=[]
    counters=[[1,0,1,12,0,0,12],[4,0,4,28,0,0,24],[1,0,1,4,0,0,4],[2,0,2,8,0,0,8]]
    for profile in ['dev','release']:
        for side in SIDES:
            path=folder/profile/(side+'.dll');dll=ctypes.CDLL(str(path))
            functions=[getattr(dll,name) for name in NAMES]
            for fn in functions:fn.argtypes=[ctypes.c_int32]*3;fn.restype=ctypes.c_int32
            for values in rows:
                for name,fn,want in zip(NAMES,functions,expected(*values)):
                    actual=fn(*values);calls+=1
                    require(actual==want,'Complete return oracle '+str((profile,side,name,values,want,actual)))
                    digest.update(struct.pack('<i',actual))
            if side.startswith('rust'):
                dll.layout.argtypes=[ctypes.c_int32];dll.layout.restype=ctypes.c_int32
                layout=[dll.layout(i) for i in range(8)]
                require(layout==[8,12,4,16,8,0,8,4],'Actual Rust Box/payload layout '+str(layout))
                layouts.append(dict(profile=profile,side=side,values=layout))
            if side=='rust-observed':
                dll.observe_start.argtypes=[];dll.observe_start.restype=None
                dll.observe_stop.argtypes=[];dll.observe_stop.restype=None
                dll.observe_read.argtypes=[ctypes.c_uint32];dll.observe_read.restype=ctypes.c_uint64
                for index,(name,fn) in enumerate(zip(NAMES,functions)):
                    dll.observe_start();actual=fn(7,3,11);dll.observe_stop();calls+=1
                    measured=[dll.observe_read(i) for i in range(7)]
                    require(actual==expected(7,3,11)[index],'Observed return '+name)
                    require(measured==counters[index],'Observed Rust requests '+str((profile,name,measured)))
                    observations.append(dict(profile=profile,method=name,counters=measured))
            code=text_section(path)
            reports.append(dict(profile=profile,side=side,dll_sha256=sha(path),text_bytes=len(code),text_sha256=hashlib.sha256(code).hexdigest()))
    layout_text=(folder/'sharpest-layout.txt').read_text(encoding='utf-8-sig')
    require(layout_text==(folder/'fields-layout.txt').read_text(encoding='utf-8-sig'),'Declaration initializers and explicit constructors have identical actual layouts')
    require(text_section(folder/'release/properties.dll')==text_section(folder/'release/fields.dll'),'Declaration initializers preserve the complete optimized explicit-constructor code')
    for required in ['class Entry handle: size=8, align=8','class payload Triple: size=12, align=4',
                     'class payload Leaf: size=4, align=4','class payload Entry: size=16, align=8',
                     '+0 Leaf Item','+8 int Tag','class payload Box<int>: size=4, align=4']:
        require(required in layout_text,'Sharpest layout '+required)
    return dict(cases=len(rows),calls=calls,output_sha256=digest.hexdigest(),reports=reports,rust_layouts=layouts,
                rust_observations=observations,counter_fields=['allocations','reallocations','drops','initial_bytes','reallocated_bytes','final_live_bytes','peak_payload_bytes'],
                optimized_twins_equal=text_section(folder/'release/properties.dll')==text_section(folder/'release/fields.dll'),
                exported_release_code={side:exported_code(folder,side) for side in ['properties','fields','rust']})


def prepare(cli,folder):
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for name in ['Properties.sp','Fields.sp','main.rs','probe.py']:shutil.copy2(HERE/name,source/name)
    shutil.copy2(SHARED,source/'shared.py')
    # Freeze the existing observer source and its exact module, rather than silently
    # depending on a later edit to an external benchmark during replay.
    observer=HERE.parent/'list-remove-at/main.rs'
    shutil.copy2(observer,source/'observer-source.rs')
    observer_text=observer.read_text(encoding='utf-8');marker='#[cfg(observed)]\nmod observation{'
    require(observer_text.count(marker)==1,'Existing allocator observer module')
    (source/'observer.rs').write_text(observer_text[observer_text.index(marker):],encoding='utf-8',newline='\n')
    compiler=shared.compiler_files(cli);save(folder/'compiler.json',dict(cli=str(cli),files=compiler))
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))));dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    rustc=Path(subprocess.check_output(['rustup','which','rustc'],text=True).strip())
    features='-sse3,-ssse3,-sse4.1,-sse4.2,-avx,-avx2,-bmi,-bmi2'
    save(folder/'tools.json',dict(rustc=subprocess.check_output([rustc,'-vV'],text=True),rustc_path=str(rustc),rustc_sha256=sha(rustc),
        dotnet=subprocess.check_output(['dotnet','--info'],text=True),target='x86_64-pc-windows-msvc',cpu='x86-64',features=features,dumpbin=str(dumpbin),dumpbin_sha256=sha(dumpbin)))
    env=os.environ.copy();env.update(SHARPEST_TARGET_CPU='x86-64',SHARPEST_TARGET_FEATURES=features);env.pop('SHARPEST_LLVM_PASSES',None)
    command(folder,['dotnet',cli,'layout',source/'Properties.sp'],'sharpest-layout.txt',env)
    command(folder,['dotnet',cli,'layout',source/'Fields.sp'],'fields-layout.txt',env)
    for profile,level in [('dev',0),('release',2)]:
        path=folder/profile;path.mkdir()
        for side in ['properties','fields']:
            require(shared.compiler_files(cli)==compiler,'Compiler changed before '+profile+' '+side)
            exports=[part for name in NAMES for part in ['--export',name+'=Api.'+name.capitalize()]]
            command(folder,['dotnet',cli,'build-library',source/(side.capitalize()+'.sp'),*exports,'--profile',profile,'-o',path/(side+'.dll')],profile+'-'+side+'.log',env)
            require(shared.compiler_files(cli)==compiler,'Compiler changed during '+profile+' '+side)
        for side in ['rust','rust-observed']:
            rust=path/(side+'.dll');observed=['--cfg','observed'] if side=='rust-observed' else []
            command(folder,[rustc,source/'main.rs','--edition=2024','--target=x86_64-pc-windows-msvc','--crate-type=cdylib','--crate-name=member_initializers',*observed,
                '-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-C','target-feature='+features,
                '--remap-path-prefix='+str(source)+'=/sharpest-member-initializers',
                f'--emit=link={rust},obj={rust.with_suffix(".obj")},llvm-ir={rust.with_suffix(".ll")},asm={rust.with_suffix(".s")}'],profile+'-'+side+'.log')
        for side in SIDES:
            command(folder,[dumpbin,'/nologo','/disasm',path/(side+'.dll')],profile+'-'+side+'-disasm.txt')
            command(folder,[dumpbin,'/nologo','/headers','/exports','/imports','/pdata',path/(side+'.dll')],profile+'-'+side+'-pe.txt')
    save(folder/'correctness.json',correctness(folder));save(folder/'manifest.json',inventory(folder))


def verify(folder):
    require(inventory(folder)==read(folder/'manifest.json'),'Exact frozen inventory')
    report=correctness(folder);require(report==read(folder/'correctness.json'),'Fresh complete native replay')
    return dict(primary_baseline='Rust',correctness=report,manifest_sha256=sha(folder/'manifest.json'),timed=False,
                memory_scope='Observed Rust allocation requests; Sharpest resource traces separately tested. Excludes normal optimized allocation counts, allocator internals, RSS and stack.')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args()
    paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':require(len(paths)==2,'prepare <cli.dll> <new-directory>');prepare(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),indent=2))
