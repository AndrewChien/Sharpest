"""CSV adoption or compiler-only experiment; keeps the production reader unchanged.

prepare <parent-cli> <candidate-cli> <new-directory>; measure/verify <directory>.
Reuses the complete CsvRowScan oracle, native carrier, heap model and fixed policy.
"""
import argparse
import ctypes
import importlib.util
import json
import os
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

def cli_identity(cli):
    return dict(driver=sha(cli),compiler=sha(cli.parent/'Sharpest.Compiler.dll'),ownership=sha(cli.parent/'Sharpest.Ownership.dll'))

def datasets(long_fields=False):
    if not long_fields:return BASE.API.API['datasets']()+BASE.API.API['datasets'](memory=True)
    rows=[]
    contents=['a'*1024+'""tail',('a'*64+'""')*4,'""'*257,
        'a'*64+'~x'*20+'~"z','中\0😀\ud800\udfff'*40+'""x','a'*31+'""'+'b'*32+'""'+'c'*33]
    for kind,content in zip(['late','sparse','dense','unmatched','unicode','boundary'],contents):
        for count in [8,128]:
            text=''.join(str(i)+';"'+content+'";tail\r\n' for i in range(count))
            rows.append(dict(Name=f'{kind}-{count}',Input=BASE.API.API['units'](text),Delimiter=59,Quote=34,
                Escape=126 if kind=='unmatched' else 34,Skip=False,Comment=-1,Capacity=4,Group='main'))
    rows+=BASE.API.API['datasets']()[-2:]+BASE.API.API['datasets'](memory=True)
    return rows

def fresh_results(folder):
    cases=BASE.read(folder/'correctness-cases.json');outputs=[]
    for profile in ['dev','release']:
        for side in ['before','after','rust']:
            dll=ctypes.CDLL(str(folder/profile/(side+'.dll')));fn=dll.csv_scan
            fn.restype=ctypes.c_int;fn.argtypes=[ctypes.c_void_p]+[ctypes.c_int]*10
            for i,c in enumerate(cases):
                units=(ctypes.c_uint16*len(c['Input']))(*c['Input']);before=bytes(units)
                actual=fn(units,len(units),*c['Arguments'])
                require(actual==c['Expected'] and bytes(units)==before,'Fresh full CSV result/input oracle')
                outputs.append(dict(profile=profile,implementation=side,case=i,actual=actual))
    require(outputs==BASE.read(folder/'outputs.json'),'Fresh/recorded CSV results')
    return len(outputs)

def prepare(before,after,folder,revision,same_reader=False,row_length=False,long_fields=False):
    require(not long_fields or row_length,'Long-field corpus is specific to the row-length candidate')
    require(not row_length or same_reader,'Row-length candidate requires the same production reader')
    folder.mkdir(parents=True,exist_ok=False)
    modules=['lib/Sharpest.Text/Utf16String.sp',*['modules/TinyCsvParser/'+n+'.sp' for n in
        ['CsvMappingError','CsvFieldRange','CsvOptions','CsvTokenizer','CsvBufferReader','CsvRow']],'benchmarks/csv-row-scan/Kernels.sp']
    head=subprocess.check_output(['git','rev-parse','--verify',revision+'^{commit}'],cwd=ROOT,text=True).strip()
    if row_length:
        prior=subprocess.check_output(['git','show',head+':modules/TinyCsvParser/CsvRow.sp'],cwd=ROOT)
        candidate=(ROOT/'benchmarks/index-of/CsvRowLengthCandidate.sp').read_bytes()
        start=b'    private int UnescapedLength(';end=b'    private void UnescapeInto('
        require(prior!=candidate and prior[:prior.index(start)]==candidate[:candidate.index(start)] and
            prior[prior.index(end):]==candidate[candidate.index(end):],'Only the length method differs from the explicit parent')
    sources={}
    for side in ['before','after']:
        for name in modules:
            data=subprocess.check_output(['git','show',head+':'+name],cwd=ROOT)
            if row_length and side=='after' and name.endswith('/CsvRow.sp'):
                data=(ROOT/'benchmarks/index-of/CsvRowLengthCandidate.sp').read_bytes()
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
    if row_length:
        single=(ROOT/'benchmarks/index-of/main.rs').read_bytes().split(b'#[unsafe(no_mangle)]\npub unsafe extern "C" fn bytes')[0]
        single=single.replace(b'#[unsafe(no_mangle)]',b'').replace(b'use std::{arch::x86_64::*,slice};',b'use std::arch::x86_64::*;')
        rust=b'mod single_search {\n'+single+b'\n}\n'+rust
        helper=b'''    fn decoded_length(&self,content:&[u16])->usize {
        let(mut src,mut dst)=(0,0);
        while content.len()-src>=32 {
            let found=unsafe {single_search::chars(content.as_ptr().add(src),(content.len()-src) as i32,self.options.escape as i32)};
            if found<0 {return dst+content.len()-src;}
            if found<16 {break;}
            src+=found as usize;dst+=found as usize;
            if src+1<content.len() && (content[src+1]==self.options.quote||content[src+1]==self.options.escape) {src+=1;}
            src+=1;dst+=1;
        }
        dst+self.decode(&content[src..],|_,_|{})
    }
'''
        rust=patched(rust,b'    fn decode(&self,content:&[u16],mut write:impl FnMut(usize,u16))->usize {',helper+b'    fn decode(&self,content:&[u16],mut write:impl FnMut(usize,u16))->usize {')
        old=b'let length=self.decode(content,|_,_|{});';require(rust.count(old)==2,'Two Rust row length calls')
        rust=rust.replace(old,b'let length=self.decoded_length(content);')
    rust_path=folder/'source/rust.rs';rust_path.write_bytes(rust);sources['source/rust.rs']=sha(rust_path)
    identity=dict(parent=head,sources=sources,
        row_length_candidate=row_length,long_fields=long_fields,
        experiment=('Only CsvRow.UnescapedLength changes; Rust uses bounded single-value SSE2 for the same length task.' if row_length else
            'Same adopted reader and Rust SSE2 reference; only the Sharpest compiler changes.' if same_reader else
            'Only physical-line CR/LF scan changes in Sharpest and Rust; complete-call workflow unchanged.'))
    if row_length:
        features='-sse3,-ssse3,-sse4.1,-sse4.2,-avx,-avx2,-bmi,-bmi2'
        os.environ['SHARPEST_TARGET_CPU']='x86-64';os.environ['SHARPEST_TARGET_FEATURES']=features;os.environ.pop('SHARPEST_LLVM_PASSES',None)
    save(folder/'datasets.json',datasets(long_fields))
    command(folder,['dotnet','run','--project','benchmarks/csv-row-scan/oracle-host/OracleHost.csproj','-c','Release','-p:RestoreLockedMode=true','--',folder/'datasets.json',folder/'original.json'],'oracle.log')
    original,cases,correct=BASE.matrices(folder,datasets(long_fields))
    save(folder/'cases.json',cases);save(folder/'correctness-cases.json',correct)
    (folder/'inputs.bin').write_bytes(BASE.API.encode(cases));save(folder/'plan.json',BASE.policy())
    command(folder,['rustc','benchmarks/csv-scan/host/main.rs','--edition=2024','-C','opt-level=2','-C','panic=abort','-C','target-cpu=x86-64','--emit=link,obj,llvm-ir,asm','-o',folder/'host.exe'],'host.log')
    command(folder,['dotnet','build','benchmarks/csv-scan/heap-host/Host.csproj','-c','Release','-p:RestoreLockedMode=true','-o',folder/'heap-host'],'heap-host.log')
    # Oracle/host project references can rebuild the supplied CLI dependencies.
    identities={n:cli_identity(p) for n,p in [('before',before),('after',after)]}
    identity.update(compiler={n:v['compiler'] for n,v in identities.items()},cli=identities)
    save(folder/'source-identity.json',identity)
    if row_length:
        save(folder/'tools.json',dict(rustc=subprocess.check_output(['rustc','-vV'],text=True),dotnet=subprocess.check_output(['dotnet','--info'],text=True),
            cpu='x86-64',features=features,compiler=identities['after']['compiler']))
    outputs=[]
    for profile,level in [('dev',0),('release',2)]:
        (folder/profile).mkdir()
        for side,cli in [('before',before),('after',after),('rust',None)]:
            path=folder/profile/(side+'.dll')
            if cli:
                require(cli_identity(cli)==identities[side],'Stable CLI before native build')
                args=['dotnet',cli,'build-library',*[folder/'source'/side/n for n in modules],
                    '--profile',profile,'--export','csv_scan=CsvRowScan.Scan','-o',path]
            else:
                args=['rustc',rust_path,'--edition=2024','--crate-type=cdylib','--crate-name=rust','-C',f'opt-level={level}',
                    '-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64',f'--emit=link={path},llvm-ir={path.with_suffix(".ll")},asm={path.with_suffix(".s")}']
                if row_length:args+=['-C','target-feature='+features]
            command(folder,args,f'{profile}/{side}.log')
            if cli:require(cli_identity(cli)==identities[side],'Stable CLI after native build')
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
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','measure','verify','verify-prepared']);parser.add_argument('paths',nargs='+',type=Path)
    parser.add_argument('--before-revision',default='HEAD',help='Git revision supplying modules (scalar reader required without --same-reader)')
    parser.add_argument('--same-reader',action='store_true',help='Compare compilers on identical modules with Rust SSE2 as primary')
    parser.add_argument('--row-length-scan',action='store_true',help='Use the explicit CsvRowLengthCandidate and equivalent Rust SSE2 length counting')
    parser.add_argument('--long-fields',action='store_true',help='Use six long-field shapes; default keeps the complete original corpus');args=parser.parse_args()
    paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':
        require(len(paths)==3,'prepare <parent-cli> <candidate-cli> <new-directory>');prepare(*paths,args.before_revision,args.same_reader,args.row_length_scan,args.long_fields)
    else:
        require(len(paths)==1,'measure/verify/verify-prepared <directory>')
        if args.mode=='measure':BASE.measure(paths[0])
        else:
            expected=datasets(BASE.read(paths[0]/'source-identity.json').get('long_fields',False))
            if args.mode=='verify-prepared':
                outputs,heap,cases=BASE.verify_prepared(paths[0],expected)
                result=dict(native_results=len(outputs),heap_records=len(heap),cases=len(cases),timed=False)
            else:result=BASE.verify(paths[0],expected)
            if BASE.read(paths[0]/'source-identity.json').get('row_length_candidate',False):result['fresh_native_results']=fresh_results(paths[0])
            print(json.dumps(result,ensure_ascii=False,indent=2))
