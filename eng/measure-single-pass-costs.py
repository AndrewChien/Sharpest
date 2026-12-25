"""Measure frozen once/legacy record exports against Rust, plus native process memory."""
import argparse
from datetime import datetime,timezone
import gzip
import hashlib
import json
import os
from pathlib import Path
import runpy
import shutil
import struct
import subprocess
import tempfile

ENG=Path(__file__).resolve().parent
GEN=runpy.run_path(str(ENG/'measure-int32-record-costs.py'))
ORACLE=runpy.run_path(str(ENG/'verify-int32-records.py'))['oracle']
SOURCES=['benchmarks/int32-records/paired-host/'+n for n in ('Program.cs','main.rs','Host.csproj','packages.lock.json')]+[
    'eng/'+n for n in ('measure-single-pass-costs.py','analyze-single-pass-costs.py','check-single-pass-costs.py',
    'analyze-record-pairs.py','analyze-variant-pattern-costs.py','measure-int32-record-costs.py',
    'verify-int32-records.py','verify-ref-local-codegen.py')]+['global.json','Directory.Build.props','eng/toolchain.json']


def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def collect(output,parent):
    repo=ENG.parent;output=output.resolve();parent=parent.resolve();output.mkdir(parents=True,exist_ok=False)
    commands=[]
    for name in SOURCES:
        dest=output/'sources'/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(repo/name,dest)
    def run(args,name,env=None,worker=None):
        start=datetime.now(timezone.utc).isoformat()
        process=subprocess.Popen([str(x) for x in args],cwd=repo,env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        data=process.communicate()[0];end=datetime.now(timezone.utc).isoformat()
        dest=output/name;dest.parent.mkdir(parents=True,exist_ok=True);dest.write_bytes(data)
        record=dict(Arguments=[str(x) for x in args],Log=name,ExitCode=process.returncode,PID=process.pid,StartedAt=start,EndedAt=end)
        if worker:record['Worker']=worker
        commands.append(record);(output/'commands.json').write_text(json.dumps(commands,indent=2),encoding='utf-8')
        if process.returncode:raise RuntimeError(name+': exit '+str(process.returncode))
        return data.decode('utf-8-sig',errors='replace')
    run(['py','-X','utf8',parent/'sources/eng/verify-copyout-records.py',parent,'--worktree'],'verification/parent.json')
    run(['dotnet','restore','benchmarks/int32-records/paired-host/Host.csproj','--locked-mode'],'tools/restore.txt')
    run(['dotnet','build','benchmarks/int32-records/paired-host/Host.csproj','-c','Release','--no-restore','-o',output/'dotnet'],'tools/dotnet-build.txt')
    (output/'native-host').mkdir();native=output/'native-host/paired.exe'
    run(['rustc','-vV'],'tools/rust-version.txt')
    run(['rustc','benchmarks/int32-records/paired-host/main.rs','--edition','2024','--target','x86_64-pc-windows-msvc',
        '-C','opt-level=2','-C','panic=abort','-C','target-cpu=x86-64',
        '--emit',f'link={native},llvm-ir={output}/native-host/paired.ll,asm={output}/native-host/paired.s'],'tools/native-build.txt')
    (output/'native').mkdir()
    for impl in ('sharpest','rust'):shutil.copyfile(parent/f'native/release/{impl}.dll',output/f'native/{impl}.dll')
    (output/'inputs').mkdir();manifest=[];bundle=bytearray(struct.pack('<i',19))
    cases=[(f'{kind}-{n}',kind,n,32768//n) for kind in GEN['KINDS'] for n in GEN['COUNTS']]+[('empty','empty',0,4096)]
    for name,kind,n,calls in cases+[('memory','mixed',1048576,1)]:
        data=b'' if kind=='empty' else GEN['make_input'](kind,n);expected=list(ORACLE(data))
        manifest.append(dict(Name=name,Records=n,Calls=calls,SHA256=hashlib.sha256(data).hexdigest().upper(),Expected=expected))
        (output/f'inputs/{name}.tsv.gz').write_bytes(gzip.compress(data,mtime=0))
        if name!='memory':bundle+=struct.pack('<ii4i',len(data),calls*2,*expected)+data
    (output/'inputs/manifest.json').write_text(json.dumps(manifest,indent=2),encoding='utf-8')
    (output/'inputs.bin.gz').write_bytes(gzip.compress(bundle,mtime=0))
    machine=json.loads(run(['pwsh','-NoProfile','-Command',
        '[ordered]@{OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);PowerScheme=@(powercfg /getactivescheme);ProcessCount=@(Get-Process).Count;BusyTools=@(Get-Process testhost,rustc -ErrorAction SilentlyContinue | Select-Object Id,ProcessName)} | ConvertTo-Json -Depth 5'],'tools/machine.txt'))
    if machine['BusyTools']:raise RuntimeError('Compiler/test process active before sampling')
    env=os.environ.copy();env.update(DOTNET_TieredCompilation='0',DOTNET_TieredPGO='0')
    machine['RuntimeOverrides']={k:v for k,v in env.items() if k.upper().startswith(('DOTNET_','COMPLUS_'))}
    (output/'machine.json').write_text(json.dumps(machine,indent=2),encoding='utf-8')
    (output/'workers').mkdir();(output/'memory').mkdir();order=[];memory_order=[]
    with tempfile.TemporaryDirectory(prefix='single pass costs ',dir=repo/'artifacts') as directory:
        temporary=Path(directory).resolve()
        if not temporary.is_relative_to((repo/'artifacts').resolve()):raise RuntimeError('temporary path outside artifacts')
        input_file=temporary/'inputs.bin';input_file.write_bytes(bundle);input_hash=sha(input_file)
        pairs=[('once','Native'),('once','DotNet'),('legacy','Native'),('legacy','DotNet')]
        for index in range(7):
            offset=index%4
            for interface,carrier in pairs[offset:]+pairs[:offset]:
                stem=f'{index}-{interface}-{carrier}';result=temporary/(stem+'.bin');worker='workers/'+stem+'.bin.gz'
                args=['dotnet',output/'dotnet/Host.dll'] if carrier=='DotNet' else [native]
                args+=[output/'native/sharpest.dll',output/'native/rust.dll',input_file,index,index%2,result]
                if interface=='once':args+=['--single-pass']
                run(args,'tools/'+stem+'.txt',env,worker)
                (output/worker).write_bytes(gzip.compress(result.read_bytes(),mtime=0))
                if sha(input_file)!=input_hash:raise RuntimeError('timing input changed')
                order.append(dict(ProcessIndex=index,Interface=interface,Carrier=carrier,LoadOrder=index%2))
                print('Completed timing '+stem,flush=True)
        memory_input=temporary/'memory.tsv';memory_input.write_bytes(gzip.decompress((output/'inputs/memory.tsv.gz').read_bytes()))
        memory_hash=sha(memory_input)
        for index in range(7):
            for step in range(3):
                impl=('Empty','Sharpest','Rust')[(index+step)%3];stem=f'{index}-{impl}'
                binary='-' if impl=='Empty' else output/f'native/{impl.lower()}.dll'
                result=output/f'memory/{stem}.json'
                run([native,'memory',binary,memory_input,index,result,*manifest[-1]['Expected']],f'tools/memory-{stem}.txt',worker=f'memory/{stem}.json')
                if sha(memory_input)!=memory_hash:raise RuntimeError('memory input changed')
                memory_order.append(dict(ProcessIndex=index,Implementation=impl))
            print(f'Completed memory triplet {index+1}/7',flush=True)
    (output/'order.json').write_text(json.dumps(order,indent=2),encoding='utf-8')
    (output/'memory/order.json').write_text(json.dumps(memory_order,indent=2),encoding='utf-8')
    hashes={p.relative_to(output).as_posix():sha(p) for folder in ('sources','native','dotnet','native-host','inputs') for p in (output/folder).rglob('*') if p.is_file()}
    origin=dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=False,FreshFullCompilerRegression=False,
        ParentCommit=subprocess.check_output(['git','rev-parse','HEAD'],cwd=repo,text=True).strip(),
        PrimaryArchive=os.path.relpath(parent,output).replace('\\','/'),ParentArchiveSHA256=sha(parent/'archive.json'),
        SHA256=hashes,Commands=commands,PrimaryMode='native',PrimaryInterface='once',Interfaces=['once','legacy'],Modes=['delegate','calli','native'],
        SamplesPerCase=12,ProcessesEachGroup=7,RustComparisonFamily=120,ProtocolComparisonFamily=120,CallsScale=2,
        Scope='Sharpest/Rust paired within each process and interface. Once/legacy protocol comparisons pair separate process indices on identical DLLs, not compiler revisions. Native process memory includes Rust host, retained input and loaded image; no heap hook or GC competitor timing.')
    (output/'provenance.json').write_text(json.dumps(origin,indent=2),encoding='utf-8')
    print('Collected '+str(output),flush=True)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('output',type=Path)
    parser.add_argument('--parent',type=Path,default=Path('benchmarks/results/2026-12-25-copyout-records-win-x64'))
    args=parser.parse_args();collect(args.output,args.parent)
