"""CSV adoption or compiler-only experiment; keeps the production reader unchanged.

prepare <parent-cli> <candidate-cli> <new-directory>; measure/verify <directory>.
Reuses the complete CsvRowScan oracle, native carrier, heap model and fixed policy.
"""
import argparse
import ctypes
import importlib.util
import json
from pathlib import Path
import subprocess

ROOT=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('csv_row_recheck',ROOT/'benchmarks/csv-row-scan/recheck.py')
BASE=importlib.util.module_from_spec(spec);spec.loader.exec_module(BASE)
save,sha,command,require=BASE.save,BASE.sha,BASE.command,BASE.require

def patched(data,old,new):
    if data.count(old)!=1:
        old=old.replace(b'\r\n',b'\n');new=new.replace(b'\r\n',b'\n')
    require(data.count(old)==1,'Exactly one newline search to change')
    return data.replace(old,new)

def prepare(before,after,folder,revision,same_reader=False):
    folder.mkdir(parents=True,exist_ok=False)
    modules=['lib/Sharpest.Text/Utf16String.sp',*['modules/TinyCsvParser/'+n+'.sp' for n in
        ['CsvMappingError','CsvFieldRange','CsvOptions','CsvTokenizer','CsvBufferReader','CsvRow']],'benchmarks/csv-row-scan/Kernels.sp']
    head=subprocess.check_output(['git','rev-parse','--verify',revision+'^{commit}'],cwd=ROOT,text=True).strip()
    sources={}
    for side in ['before','after']:
        for name in modules:
            data=subprocess.check_output(['git','show',head+':'+name],cwd=ROOT)
            if not same_reader and side=='after' and name.endswith('/CsvBufferReader.sp'):
                data=patched(data,b"            int end=lineStart;\r\n            while (end<_input.Length&&_input[end]!='\\r'&&_input[end]!='\\n') end++;",
                    b"            ReadOnlySpan<char> remaining=_input.AsSpan(lineStart);\r\n            int found=remaining.IndexOfAny('\\r','\\n');\r\n            int end=found<0?_input.Length:lineStart+found;")
            path=folder/'source'/side/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(data)
            sources[path.relative_to(folder).as_posix()]=sha(path)
    rust=subprocess.check_output(['git','show',head+':benchmarks/csv-row-scan/main.rs'],cwd=ROOT)
    search=(ROOT/'benchmarks/index-of-any/main.rs').read_bytes().split(b'#[unsafe(no_mangle)]\npub unsafe extern "C" fn bytes')[0]
    search=search.replace(b'#[unsafe(no_mangle)]',b'').replace(b'use std::{arch::x86_64::*,slice};',b'use std::arch::x86_64::*;')
    rust=patched(rust,b'                let mut end=line_start;\r\n                while end<self.input.len() && self.input[end]!=10 && self.input[end]!=13 { end+=1; }',
        b'                let found=unsafe { newline_search::chars(self.input.as_ptr().add(line_start),(self.input.len()-line_start) as i32,13,10) };\r\n                let end=if found<0 {self.input.len()} else {line_start+found as usize};')
    rust=b'mod newline_search {\n'+search+b'\n}\n'+rust
    rust_path=folder/'source/rust.rs';rust_path.write_bytes(rust);sources['source/rust.rs']=sha(rust_path)
    save(folder/'source-identity.json',dict(parent=head,sources=sources,
        compiler={n:sha(p.parent/'Sharpest.Compiler.dll') for n,p in [('before',before),('after',after)]},
        experiment=('Same adopted reader and Rust SSE2 reference; only the Sharpest compiler changes.' if same_reader else
            'Only physical-line CR/LF scan changes in Sharpest and Rust; complete-call workflow unchanged.')))
    save(folder/'datasets.json',BASE.API.API['datasets']()+BASE.API.API['datasets'](memory=True))
    command(folder,['dotnet','run','--project','benchmarks/csv-row-scan/oracle-host/OracleHost.csproj','-c','Release','-p:RestoreLockedMode=true','--',folder/'datasets.json',folder/'original.json'],'oracle.log')
    original,cases,correct=BASE.matrices(folder)
    save(folder/'cases.json',cases);save(folder/'correctness-cases.json',correct)
    (folder/'inputs.bin').write_bytes(BASE.API.encode(cases));save(folder/'plan.json',BASE.policy())
    command(folder,['rustc','benchmarks/csv-scan/host/main.rs','--edition=2024','-C','opt-level=2','-C','panic=abort','-C','target-cpu=x86-64','--emit=link,obj,llvm-ir,asm','-o',folder/'host.exe'],'host.log')
    command(folder,['dotnet','build','benchmarks/csv-scan/heap-host/Host.csproj','-c','Release','-p:RestoreLockedMode=true','-o',folder/'heap-host'],'heap-host.log')
    outputs=[]
    for profile,level in [('dev',0),('release',2)]:
        (folder/profile).mkdir()
        for side,cli in [('before',before),('after',after),('rust',None)]:
            path=folder/profile/(side+'.dll')
            if cli:
                args=['dotnet',cli,'build-library',*[folder/'source'/side/n for n in modules],
                    '--profile',profile,'--export','csv_scan=CsvRowScan.Scan','-o',path]
            else:
                args=['rustc',rust_path,'--edition=2024','--crate-type=cdylib','--crate-name=rust','-C',f'opt-level={level}',
                    '-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64',f'--emit=link={path},llvm-ir={path.with_suffix(".ll")},asm={path.with_suffix(".s")}']
            command(folder,args,f'{profile}/{side}.log')
            dll=ctypes.CDLL(str(path));fn=dll.csv_scan;fn.restype=ctypes.c_int;fn.argtypes=[ctypes.c_void_p]+[ctypes.c_int]*10
            for i,c in enumerate(correct):
                units=(ctypes.c_uint16*len(c['Input']))(*c['Input']);prior=bytes(units);actual=fn(units,len(units),*c['Arguments'])
                require(actual==c['Expected'] and bytes(units)==prior,'Complete-call oracle and read-only foreign input')
                outputs.append(dict(profile=profile,implementation=side,case=i,actual=actual))
            command(folder,['dotnet',folder/'heap-host/Host.dll',path,folder/'inputs.bin'],f'heap/{profile}-{side}.json')
    save(folder/'outputs.json',outputs)
    paths=[folder/'host.exe',folder/'inputs.bin',*[folder/p/(n+'.dll') for p in ['dev','release'] for n in ['before','after','rust']],*[folder/n for n in sources]]
    save(folder/'prepared.json',dict(source_sha256=sha(folder/'source-identity.json'),plan_sha256=sha(folder/'plan.json'),
        artifacts={p.relative_to(folder).as_posix():sha(p) for p in paths}))

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','measure','verify']);parser.add_argument('paths',nargs='+',type=Path)
    parser.add_argument('--before-revision',default='HEAD',help='Git revision supplying modules (scalar reader required without --same-reader)')
    parser.add_argument('--same-reader',action='store_true',help='Compare compilers on identical modules with Rust SSE2 as primary');args=parser.parse_args()
    paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':
        require(len(paths)==3,'prepare <parent-cli> <candidate-cli> <new-directory>');prepare(*paths,args.before_revision,args.same_reader)
    else:
        require(len(paths)==1,'measure/verify <directory>')
        if args.mode=='measure':BASE.measure(paths[0])
        else:print(json.dumps(BASE.verify(paths[0]),ensure_ascii=False,indent=2))
