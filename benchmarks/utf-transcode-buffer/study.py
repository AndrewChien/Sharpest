"""Caller-buffer UTF conversion vs Rust: prepare <cli.dll> <new-directory>; verify <directory>.

Full values, capacity/failure sentinels, and calibrated module heap requests; no timing.
"""
import argparse,ctypes,importlib.util,json,os,shutil,struct,subprocess,sys
from functools import cache
from pathlib import Path
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('owned_utf_study',ROOT/'benchmarks/utf-transcode/study.py');BASE=importlib.util.module_from_spec(spec);spec.loader.exec_module(BASE)
require,sha,read,save,command=BASE.require,BASE.sha,BASE.read,BASE.save,BASE.command
EXPORTS={'decode':'Decode','encode':'Encode','owned_decode':'OwnedDecode','owned_encode':'OwnedEncode'}


def policy():
    return dict(primary='Rust',timed=False,validation='Complete strict validation before capacity; failure preserves all destination elements; success preserves tail and both guards.',
        scope='Complete in-DLL element/guard comparison statuses and actual module HeapAlloc/HeapFree requests. Into probes use caller stack storage; owned probes are explicit exact-output allocation controls, regardless of destination capacity.',
        stack='Sharpest probe dynamically allocates capacity+2 elements; Rust probe has a bounded fixed array of 65538 elements. Not stack-size or whole-process memory parity evidence.')


@cache
def cases():
    rows=[]
    for c in BASE.cases():
        count=len(c['output'])//(2 if c['kind']==0 else 1)
        for capacity in sorted({0,max(0,count-1),count,count+3}):
            require(capacity<=65536,'Bounded native comparison probe')
            rows.append(dict(c,capacity=capacity))
    return rows


def bundle():
    return struct.pack('<ii',0x00870002,len(cases()))+b''.join(struct.pack('<iiiii',c['kind'],c['error'],len(c['source'])//(1 if c['kind']==0 else 2),len(c['output'])//(2 if c['kind']==0 else 1),c['capacity'])+c['source']+c['output'] for c in cases())


def prepare(cli,folder):
    require(not any(os.environ.get(n) for n in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']),'Default x86-64 O0/O2 required')
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for n in ['Kernels.sp','reference.rs']:shutil.copy2(Path(__file__).parent/n,source/n)
    for n in ['Utf8.sp','UtfTranscoder.sp']:shutil.copy2(ROOT/'lib/Sharpest.Text'/n,source/n)
    shutil.copytree(cli.parent,folder/'compiler');cli=folder/'compiler'/cli.name
    save(folder/'plan.json',policy());save(folder/'versions.json',dict(rust=subprocess.check_output(['rustc','-vV'],text=True),dotnet=subprocess.check_output(['dotnet','--info'],text=True)))
    command(folder,['dotnet','restore','benchmarks/utf-transcode-buffer/Host.csproj','--locked-mode'],'host-restore.log')
    command(folder,['dotnet','build','benchmarks/utf-transcode-buffer/Host.csproj','-c','Release','--no-restore'],'host-build.log')
    shutil.copytree(ROOT/'benchmarks/utf-transcode-buffer/bin/Release/net10.0',folder/'host');(folder/'inputs.bin').write_bytes(bundle())
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip())
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))));dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe'
    save(folder/'dumper.json',dict(path=str(dumpbin),sha256=sha(dumpbin)))
    for level,profile in [(0,'dev'),(2,'release')]:
        exports=[arg for n,m in EXPORTS.items() for arg in ['--export',n+'=Api.'+m]]
        command(folder,['dotnet',cli,'build-library',*[source/n for n in ['Kernels.sp','Utf8.sp','UtfTranscoder.sp']],'--profile',profile,'-o',folder/f'sharpest-o{level}.dll',*exports],f'sharpest-o{level}.log')
        command(folder,['rustc',source/'reference.rs','--edition=2024','--crate-type=cdylib','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','--emit=link,obj,llvm-ir,asm','--crate-name',f'rust_o{level}','--out-dir',folder],f'rust_o{level}.log')
        for n in [f'sharpest-o{level}',f'rust_o{level}']:
            command(folder,[dumpbin,'/nologo','/disasm','/symbols',folder/(n+('.obj' if n.startswith('sharpest') else '.o'))],n+'.object-disasm.txt')
            command(folder,[dumpbin,'/nologo','/disasm',folder/(n+'.dll')],n+'.disasm.txt')
            command(folder,[dumpbin,'/nologo','/headers','/exports','/imports','/pdata',folder/(n+'.dll')],n+'.pe.txt')
            command(folder,['dotnet',folder/'host/Host.dll',folder/(n+'.dll'),folder/'inputs.bin',folder/(n+'.outputs.bin')],n+'.json')
    save(folder/'prepared.json',{p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob('*')) if p.is_file()})


def verify(folder):
    require(read(folder/'plan.json')==policy(),'Fixed caller-buffer comparison scope')
    inventory=read(folder/'prepared.json')
    require(set(inventory)=={p.relative_to(folder).as_posix() for p in folder.rglob('*') if p.is_file() and p!=folder/'prepared.json'},'Exact prepared inventory')
    for n,d in inventory.items():require(sha(folder/n)==d,'Actual frozen bytes '+n)
    for n in ['Kernels.sp','reference.rs']:require((folder/'source'/n).read_bytes()==(Path(__file__).parent/n).read_bytes(),'Actual native comparator '+n)
    for n in ['Utf8.sp','UtfTranscoder.sp']:require((folder/'source'/n).read_bytes()==(ROOT/'lib/Sharpest.Text'/n).read_bytes(),'Actual production library '+n)
    require((folder/'inputs.bin').read_bytes()==bundle(),'Complete independent strict inputs, outputs and capacities')
    reports=[]
    for name in ['sharpest-o0','rust_o0','sharpest-o2','rust_o2']:
        report=read(folder/(name+'.json'));require(report['PrimaryBaseline']=='Rust' and report['Runtime']=='10.0.10' and report['LibrarySha256']==sha(folder/(name+'.dll')),'Actual observer and library identity')
        BASE.FILL.BASE.heap_check(report['Calibration'],0,1,17,17,{'17/0':1})
        require(report['Cases']==len(cases()) and len(report['Rows'])==2*len(cases()) and (folder/(name+'.outputs.bin')).read_bytes()==bytes(8*len(cases())),'All full-output and sentinel comparison statuses')
        flags=set()
        for index,c in enumerate(cases()):
            n=len(c['source'])//(1 if c['kind']==0 else 2);m=len(c['output'])//(2 if c['kind']==0 else 1)
            for position,kernel in enumerate([c['kind'],c['kind']+2]):
                row=report['Rows'][2*index+position];hist=row['Heap']['AllocationHistogram'];sizes={};size=len(c['output']) if kernel>=2 else 0
                require((row['Index'],row['Kernel'],row['Kind'],row['Length'],row['ExpectedLength'],row['Capacity'],row['Error'])==(index,kernel,c['kind'],n,m,c['capacity'],c['error']),'Complete observed case and API identity')
                for key,count in hist.items():
                    amount,flag=map(int,key.split('/'));require(flag in [0,8],'Actual allocation flags');flags.add(flag);sizes[amount]=sizes.get(amount,0)+count
                require(sizes==({size:1} if size else {}),'Into allocates nothing; owned control has one exact nonempty output request')
                BASE.FILL.BASE.heap_check(row['Heap'],0,int(size>0),size,size,hist)
        dll=ctypes.CDLL(str(folder/(name+'.dll')));functions=[getattr(dll,n) for n in EXPORTS]
        for f in functions:f.argtypes=[ctypes.c_void_p,ctypes.c_int,ctypes.c_void_p,ctypes.c_int,ctypes.c_int,ctypes.c_int];f.restype=ctypes.c_int
        controls=0
        try:
            for c in cases():
                n=len(c['source'])//(1 if c['kind']==0 else 2);m=len(c['output'])//(2 if c['kind']==0 else 1)
                a=ctypes.create_string_buffer(c['source']);b=ctypes.create_string_buffer(c['output'])
                for kernel in [c['kind'],c['kind']+2]:require(functions[kernel](a,n,b,m,c['capacity'],c['error'])==0,'Fresh complete conversion, failure-preservation and sentinel comparison '+name)
                require(a.raw[:len(c['source'])]==c['source'] and b.raw[:len(c['output'])]==c['output'],'Borrowed source and oracle input remain unchanged')
            for kind in [0,1]:
                c=next(c for c in cases() if c['kind']==kind and len(c['output'])>=8);n=len(c['source'])//(1 if kind==0 else 2);m=len(c['output'])//(2 if kind==0 else 1);a=ctypes.create_string_buffer(c['source'])
                bad=next(c for c in cases() if c['kind']==kind and c['error']>=0)
                for kernel in [kind,kind+2]:
                    for position in [0,len(c['output'])//2,len(c['output'])-1]:
                        wrong=bytearray(c['output']);wrong[position]^=1;b=ctypes.create_string_buffer(bytes(wrong));require(functions[kernel](a,n,b,m,m+1,-1)==2,'Native comparator rejects wrong first/middle/last output');controls+=1
                    b=ctypes.create_string_buffer(c['output']+b'\0\0')
                    require(functions[kernel](a,n,b,m+1,m+1,-1)==1 and functions[kernel](a,n,b,m,m+1,0)==1,'Native comparator checks output length and success state');controls+=2
                    data=ctypes.create_string_buffer(bad['source']);length=len(bad['source'])//(1 if kind==0 else 2)
                    require(functions[kernel](data,length,None,0,3,bad['error']+1)==1,'Native comparator checks original failure offset');controls+=1
        finally:
            require(ctypes.windll.kernel32.FreeLibrary(ctypes.c_void_p(dll._handle))!=0,'Release fresh native replay library')
        reports.append(dict(name=name,cases=len(cases()),recorded_statuses=2*len(cases()),fresh_full_output_comparisons=2*len(cases()),heap_observations=1+2*len(cases()),zero_heap_into_cases=len(cases()),native_comparison_controls=controls,owned_allocation_flags=sorted(flags)))
    return dict(**policy(),reports=reports)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==2,'prepare <cli.dll> <new-directory>');prepare(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),indent=2))
