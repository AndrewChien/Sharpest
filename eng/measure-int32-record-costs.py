"""Measure frozen caller-buffer DLLs in sequential independent .NET 10.0.10 hosts."""
import argparse
import gzip
import hashlib
import json
import os
from pathlib import Path
import runpy
import shutil
import subprocess
import tempfile

KINDS=('ascii','chinese','mixed','invalid-utf8','numeric-range','overflow')
COUNTS=(8,512,32768)


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def make_input(kind,count):
    parts=[]
    for i in range(count):
        label=b'sensorXYZ' if kind=='ascii' else '温度'.encode() if kind=='chinese' else (b'sensorXYZ','温度'.encode(),'😀'.encode(),'é'.encode())[i%4]
        value=(i*17+123)%1001-500
        number=(('+' if value>=0 else '-')+'000'+str(abs(value))).encode()
        if kind=='overflow': number=b'2147483647' if i==count-1 else b'1'
        if kind=='numeric-range' and i==count-1: number=b'2147483648'
        if kind=='invalid-utf8' and i==count-1: label=b'\xff'
        newline=b'\n' if kind=='ascii' or kind!='chinese' and i%2==0 else b'\r\n'
        if i==count-1: newline=b''
        parts.append(label+b'\t'+number+newline)
    return b''.join(parts)


def collect(output,parent):
    repo=Path(__file__).resolve().parent.parent;output=output.resolve();parent=parent.resolve()
    output.mkdir(parents=True,exist_ok=False)
    commands=[]
    def run(args,log,env=None):
        result=subprocess.run([str(x) for x in args],cwd=repo,env=env,capture_output=True,encoding='utf-8',errors='replace')
        dest=output/log;dest.parent.mkdir(parents=True,exist_ok=True);dest.write_text(result.stdout+result.stderr,encoding='utf-8')
        commands.append(dict(Arguments=[str(x) for x in args],Log=log,ExitCode=result.returncode))
        if result.returncode: raise RuntimeError(f'{log}: exit {result.returncode}')
        return result.stdout
    run(['py','-X','utf8',parent/'sources/eng/verify-int32-records.py',parent,'--worktree'],'verification/parent.json')
    run(['dotnet','restore','benchmarks/int32-records/cost-host/Host.csproj','--locked-mode'],'tools/restore.txt')
    run(['dotnet','build','benchmarks/int32-records/cost-host/Host.csproj','-c','Release','--no-restore','-o',output/'host'],'tools/build.txt')
    shutil.copytree(parent/'native',output/'native')
    sources=['benchmarks/int32-records/cost-host/'+name for name in ('Host.csproj','packages.lock.json','Program.cs','HeapRecords.cs')]
    sources+=['benchmarks/retained-objects/host/HeapObservation.cs','eng/measure-int32-record-costs.py',
              'eng/analyze-int32-record-costs.py','eng/check-int32-record-costs.py','eng/analyze-variant-pattern-costs.py',
              'eng/verify-int32-records.py','eng/verify-ref-local-codegen.py','Directory.Build.props','global.json','eng/toolchain.json']
    for name in sources:
        dest=output/'sources'/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(repo/name,dest)
    env=os.environ.copy();env.update(DOTNET_TieredCompilation='0',DOTNET_TieredPGO='0')
    overrides={k:v for k,v in env.items() if k.upper().startswith(('DOTNET_','COMPLUS_'))}
    machine=json.loads(run(['pwsh','-NoProfile','-Command',
        '[ordered]@{OS=[Runtime.InteropServices.RuntimeInformation]::OSDescription;CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors);PowerScheme=@(powercfg /getactivescheme);ProcessCount=@(Get-Process).Count;BusyTools=@(Get-Process testhost,rustc -ErrorAction SilentlyContinue | Select-Object Id,ProcessName)} | ConvertTo-Json -Depth 5'],
        'tools/machine.txt'))
    if machine['BusyTools']: raise RuntimeError('Wait for compiler/test processes before sampling')
    machine['RuntimeOverrides']=overrides
    (output/'machine.json').write_text(json.dumps(machine,indent=2),encoding='utf-8')
    oracle=runpy.run_path(str(parent/'sources/eng/verify-int32-records.py'))['oracle']
    with tempfile.TemporaryDirectory(prefix='record cost inputs ',dir=repo/'artifacts') as temporary:
        inputs=Path(temporary);manifest=[];(output/'inputs').mkdir()
        cases=[(f'{kind}-{count}',kind,count,32768//count) for kind in KINDS for count in COUNTS]
        cases+=[('empty','empty',0,4096),('memory','mixed',1048576,1)]
        for name,kind,count,calls in cases:
            data=b'' if kind=='empty' else make_input(kind,count)
            (inputs/(name+'.tsv')).write_bytes(data)
            (output/'inputs'/(name+'.tsv.gz')).write_bytes(gzip.compress(data,mtime=0))
            manifest.append(dict(Name=name,Records=count,Calls=calls,SHA256=hashlib.sha256(data).hexdigest().upper(),Expected=list(oracle(data))))
        encoded=json.dumps(manifest,indent=2)
        (inputs/'manifest.json').write_text(encoded,encoding='utf-8');(output/'inputs/manifest.json').write_text(encoded,encoding='utf-8')
        host=output/'host/Host.dll'
        for directory in ('process-sampling','heap','memory'): (output/directory).mkdir()
        order=[]
        for index in range(7):
            for impl in (('Sharpest','Rust') if index%2==0 else ('Rust','Sharpest')):
                order.append(dict(ProcessIndex=index,Implementation=impl))
                run(['dotnet',host,'costs',output/f'native/release/{impl.lower()}.dll',impl,index,inputs,output/f'process-sampling/{index}-{impl}.json.gz'],
                    f'tools/costs-{index}-{impl}.txt',env)
            print(f'Timing pairs: {index+1}/7',flush=True)
        (output/'process-sampling/order.json').write_text(json.dumps(order,indent=2),encoding='utf-8')
        for profile in ('dev','release'):
            for impl in ('Sharpest','Rust'):
                run(['dotnet',host,'heap',output/f'native/{profile}/{impl.lower()}.dll',impl,0,inputs,output/f'heap/{profile}-{impl}.json.gz'],
                    f'tools/heap-{profile}-{impl}.txt',env)
        order=[]
        for index in range(7):
            for step in range(3):
                impl=('Empty','Sharpest','Rust')[(index+step)%3]
                order.append(dict(ProcessIndex=index,Implementation=impl))
                binary='-' if impl=='Empty' else output/f'native/release/{impl.lower()}.dll'
                run(['dotnet',host,'memory',binary,impl,index,inputs,output/f'memory/{index}-{impl}.json.gz'],f'tools/memory-{index}-{impl}.txt',env)
            print(f'Memory triplets: {index+1}/7',flush=True)
        (output/'memory/order.json').write_text(json.dumps(order,indent=2),encoding='utf-8')
    hashes={p.relative_to(output).as_posix():sha(p) for folder in ('sources','native','host','inputs') for p in (output/folder).rglob('*') if p.is_file()}
    origin=dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=False,FreshFullCompilerRegression=False,
        ParentCommit=subprocess.check_output(['git','rev-parse','HEAD'],cwd=repo,text=True).strip(),
        PrimaryArchive=os.path.relpath(parent,output).replace('\\','/'),ParentArchiveSHA256=sha(parent/'archive.json'),
        TimingProfiles={'dev':0,'release':2},TimingProfile='release',PrimaryNonemptyCases=18,ComparisonFamily=20,
        SamplesPerCase=12,ProcessesEach=7,WarmupsPerCase=10,SHA256=hashes,Commands=commands,
        Scope='Four scalar C ABI calls per complete summary, all rescans included; caller input read/pin/load/oracle/encoding excluded from timing. Independent process memory includes .NET host and pinned input.')
    (output/'provenance.json').write_text(json.dumps(origin,indent=2),encoding='utf-8')
    run(['py','-X','utf8',repo/'eng/analyze-int32-record-costs.py',output,'--save'],'verification/analysis.log')
    print('Collected '+str(output),flush=True)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('output',type=Path)
    parser.add_argument('--parent',type=Path,default=Path('benchmarks/results/2026-12-25-readonly-buffer-records-win-x64'))
    args=parser.parse_args();collect(args.output,args.parent)
