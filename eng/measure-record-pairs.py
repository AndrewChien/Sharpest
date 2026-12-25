"""Collect paired native/delegate/calli measurements on the frozen record DLLs."""
import argparse
from datetime import datetime,timezone
import gzip
import hashlib
import json
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def collect(output,parent):
    repo=Path(__file__).resolve().parent.parent;output=output.resolve();parent=parent.resolve()
    output.mkdir(parents=True,exist_ok=False);commands=[]
    def run(args,name,env=None,worker=None):
        started=datetime.now(timezone.utc).isoformat()
        process=subprocess.Popen([str(x) for x in args],cwd=repo,env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        raw=process.communicate()[0];ended=datetime.now(timezone.utc).isoformat()
        dest=output/name;dest.parent.mkdir(parents=True,exist_ok=True);dest.write_bytes(raw)
        item=dict(Arguments=[str(x) for x in args],Log=name,ExitCode=process.returncode,PID=process.pid,StartedAt=started,EndedAt=ended)
        if worker: item['Worker']=worker
        commands.append(item)
        if process.returncode:raise RuntimeError(name+': exit '+str(process.returncode))
        return raw.decode('utf-8-sig',errors='replace')
    run(['py','-X','utf8',parent/'sources/eng/check-int32-record-costs.py',parent,'--worktree'],'verification/parent.json')
    run(['dotnet','restore','benchmarks/int32-records/paired-host/Host.csproj','--locked-mode'],'tools/restore.txt')
    run(['dotnet','build','benchmarks/int32-records/paired-host/Host.csproj','-c','Release','--no-restore','-o',output/'dotnet'],'tools/dotnet-build.txt')
    (output/'native-host').mkdir()
    run(['rustc','-vV'],'tools/rust-version.txt')
    native=output/'native-host/paired.exe'
    run(['rustc','benchmarks/int32-records/paired-host/main.rs','--edition','2024','--target','x86_64-pc-windows-msvc',
        '-C','opt-level=2','-C','panic=abort','-C','target-cpu=x86-64',
        '--emit',f'link={native},llvm-ir={output}/native-host/paired.ll,asm={output}/native-host/paired.s'], 'tools/native-build.txt')
    (output/'native').mkdir()
    for impl in ('sharpest','rust'):shutil.copyfile(parent/f'native/release/{impl}.dll',output/f'native/{impl}.dll')
    names=['benchmarks/int32-records/paired-host/'+name for name in ('Program.cs','main.rs','Host.csproj','packages.lock.json')]
    names+=['eng/'+name for name in ('measure-record-pairs.py','analyze-record-pairs.py','check-record-pairs.py','analyze-variant-pattern-costs.py')]
    names+=['global.json','Directory.Build.props','eng/toolchain.json']
    for name in names:
        dest=output/'sources'/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(repo/name,dest)
    manifest=[row for row in json.loads((parent/'inputs/manifest.json').read_text()) if row['Name']!='memory']
    bundle=bytearray(struct.pack('<i',len(manifest)))
    for row in manifest:
        data=gzip.decompress((parent/f"inputs/{row['Name']}.tsv.gz").read_bytes())
        bundle+=struct.pack('<ii4i',len(data),row['Calls']*2,*row['Expected'])+data
    (output/'inputs.bin.gz').write_bytes(gzip.compress(bundle,mtime=0))
    (output/'cases.json').write_text(json.dumps(manifest,indent=2),encoding='utf-8')
    machine=json.loads(run(['pwsh','-NoProfile','-Command',
        '[ordered]@{OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);PowerScheme=@(powercfg /getactivescheme);ProcessCount=@(Get-Process).Count;BusyTools=@(Get-Process testhost,rustc -ErrorAction SilentlyContinue | Select-Object Id,ProcessName)} | ConvertTo-Json -Depth 5'],'tools/machine.txt'))
    if machine['BusyTools']:raise RuntimeError('Wait for compiler/test processes before sampling')
    env=os.environ.copy();env.update(DOTNET_TieredCompilation='0',DOTNET_TieredPGO='0')
    machine['RuntimeOverrides']={k:v for k,v in env.items() if k.upper().startswith(('DOTNET_','COMPLUS_'))}
    (output/'machine.json').write_text(json.dumps(machine,indent=2),encoding='utf-8')
    (output/'workers').mkdir();order=[]
    with tempfile.TemporaryDirectory(prefix='record paired inputs ',dir=repo/'artifacts') as temporary:
        temporary=Path(temporary).resolve()
        if not temporary.is_relative_to((repo/'artifacts').resolve()):raise RuntimeError('Temporary path outside artifacts')
        input_file=temporary/'inputs.bin';input_file.write_bytes(bundle);input_hash=sha(input_file)
        for index in range(7):
            for carrier in (('DotNet','Native') if index%2==0 else ('Native','DotNet')):
                result=temporary/f'{index}-{carrier}.bin';worker=f'workers/{index}-{carrier}.bin.gz'
                args=['dotnet',output/'dotnet/Host.dll'] if carrier=='DotNet' else [native]
                args+=[output/'native/sharpest.dll',output/'native/rust.dll',input_file,index,index%2,result]
                run(args,f'tools/worker-{index}-{carrier}.txt',env,worker)
                (output/worker).write_bytes(gzip.compress(result.read_bytes(),mtime=0))
                if sha(input_file)!=input_hash:raise RuntimeError('Worker changed input bundle')
                order.append(dict(ProcessIndex=index,Carrier=carrier,LoadOrder=index%2))
                print(f'Completed {index+1}/7 {carrier}',flush=True)
    (output/'order.json').write_text(json.dumps(order,indent=2),encoding='utf-8')
    hashes={p.relative_to(output).as_posix():sha(p) for folder in ('sources','native','dotnet','native-host') for p in (output/folder).rglob('*') if p.is_file()}
    origin=dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=False,FreshFullCompilerRegression=False,
        ParentCommit=subprocess.check_output(['git','rev-parse','HEAD'],cwd=repo,text=True).strip(),
        PrimaryArchive=os.path.relpath(parent,output).replace('\\','/'),ParentArchiveSHA256=sha(parent/'archive.json'),
        SHA256=hashes,Commands=commands,PrimaryMode='native',Modes=['delegate','calli','native'],
        SamplesPerCase=12,ProcessesEachCarrier=7,ComparisonFamily=60,CallsScale=2,
        Scope='Same-process randomized Sharpest/Rust pairs in each mode; four C ABI calls per complete summary. CPU counters include measurement boundary overhead and may be quantized. No compiler or parser change.')
    (output/'provenance.json').write_text(json.dumps(origin,indent=2),encoding='utf-8')
    print('Collected '+str(output),flush=True)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('output',type=Path)
    parser.add_argument('--parent',type=Path,default=Path('benchmarks/results/2026-12-25-int32-record-costs-win-x64'))
    args=parser.parse_args();collect(args.output,args.parent)
