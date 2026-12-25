"""Collect a fresh compiler gate and a declared branch-layout comparison."""
import argparse
import ctypes
from datetime import datetime, timezone
import gzip
import hashlib
import json
import os
from pathlib import Path
import runpy
import shutil
import struct
import subprocess
import sys

PARENT='benchmarks/results/2026-12-25-reusable-fastenshtein-costs-win-x64'
OWNED='benchmarks/results/2026-12-25-owned-reusable-fastenshtein-win-x64'
PREPARATION='artifacts/reusable-hotloop-preparation'
SOURCES=['eng/measure-reusable-branch-layout.py','eng/verify-reusable-branch-layout.py',
    'eng/analyze-reusable-fastenshtein-costs.py','eng/analyze-fastenshtein-costs.py',
    'eng/benchmark-tool-state.ps1','eng/verify.ps1','src/Sharpest.Compiler/NativeLlvm.cs',
    'eng/branch-layout-regression.py','benchmarks/steady-state/Kernels.sp','benchmarks/steady-state/main.rs',
    'benchmarks/arrays/Kernels.sp','benchmarks/arrays/main.rs',
    'benchmarks/fastenshtein/reusable/cost-host/main.rs','benchmarks/fastenshtein/reusable/kernel.rs',
    'benchmarks/fastenshtein/reusable/Api.sp','modules/Fastenshtein/ReusableLevenshtein.sp',
    'global.json','Directory.Build.props','AGENTS.md','.gitattributes']

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()

def collect(output):
    repo=Path.cwd();output=output.resolve();output.mkdir(parents=True,exist_ok=False)
    if any(os.environ.get(n) for n in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']):raise ValueError('default target/passes required')
    commands=[]
    def save(name,value):
        path=output/name;path.parent.mkdir(parents=True,exist_ok=True)
        path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    def run(args,name):
        path=output/name;path.parent.mkdir(parents=True,exist_ok=True);args=list(map(str,args))
        start=datetime.now(timezone.utc).isoformat()
        with path.open('xb') as log:
            p=subprocess.Popen(args,stdout=log,stderr=subprocess.STDOUT);code=p.wait()
        commands.append(dict(Arguments=args,Log=name,PID=p.pid,ExitCode=code,StartedAt=start,CompletedAt=datetime.now(timezone.utc).isoformat()))
        save('commands.json',commands);print(name,code,flush=True)
        if code:raise RuntimeError('failed command retained: '+name)
    parent=repo/PARENT;owned=repo/OWNED
    for name in SOURCES:
        path=output/'sources'/name;path.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(repo/name,path)
    shutil.copytree(repo/PREPARATION,output/'preparation')
    run(['dotnet','--info'],'tools/dotnet.txt')
    run(['rustc','-vV'],'tools/rust.txt')
    run(['pwsh','-NoProfile','-Command','Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors | ConvertTo-Json'],'tools/cpu.json')
    run(['powercfg','/getactivescheme'],'tools/power.txt')
    llvm=repo/'src/Sharpest.Cli/bin/Release/net10.0/runtimes/win-x64/native/libLLVM.dll'
    save('tools/llvm.json',dict(Path=str(llvm),SHA256=sha(llvm),Version='20.1.2'))
    prior=json.loads((owned/'provenance.json').read_text(encoding='utf-8-sig'))
    inherited={n:v for n,v in prior['SourceSHA256'].items() if not n.endswith('.md')}
    expected=dict(inherited);expected['src/Sharpest.Compiler/NativeLlvm.cs']=sha(repo/'src/Sharpest.Compiler/NativeLlvm.cs')
    if any(sha(repo/n)!=v for n,v in expected.items()):raise ValueError('unexpected inherited source change')
    before={n:sha(repo/n) for n in expected}
    for n in SOURCES:before[n]=sha(repo/n)
    for directory in ['src/Sharpest.Cli/bin/Release/net10.0','tests/Sharpest.Compiler.Tests/bin/Release/net10.0']:
        for path in (repo/directory).glob('*.dll'):
            if path.name.startswith(('Sharpest.','sharpest.')):before[path.relative_to(repo).as_posix()]=sha(path)
    save('verification/inputs-before.json',before)
    run(['pwsh','-NoProfile','-File','eng/verify.ps1'],'verification/full.log')
    after={n:sha(repo/n) for n in before};save('verification/inputs.json',dict(Before=before,After=after))
    if before!=after:raise ValueError('gate inputs changed')
    for name in ['sharpest.trx','branch-layout-focused.trx']:
        shutil.copyfile(repo/'tests/Sharpest.Compiler.Tests/TestResults'/name,output/'verification'/name)
    shutil.copyfile(repo/'tests/Sharpest.Compiler.Tests/bin/Release/net10.0/Sharpest.Compiler.Tests.dll',output/'verification/Sharpest.Compiler.Tests.dll')
    for name in ['Sharpest.Compiler.dll','Sharpest.Ownership.dll','sharpest.dll']:
        target=output/'compiler'/name;target.parent.mkdir(exist_ok=True);shutil.copyfile(repo/'src/Sharpest.Cli/bin/Release/net10.0'/name,target)
    shutil.copytree(repo/'artifacts/verify',output/'verification/examples')
    for profile in ['dev','release']:
        run(['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library',
            'modules/Fastenshtein/ReusableLevenshtein.sp','benchmarks/fastenshtein/reusable/Api.sp',
            '--export','check=ReusableApi.Check','--profile',profile,'-o',output/f'native/{profile}/sharpest.dll'],f'tools/build-{profile}.log')
        target=output/f'native/{profile}/rust.dll';shutil.copyfile(owned/f'native/{profile}/rust.dll',target)
        run(['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',output/f'native/{profile}'],f'tools/disasm-{profile}.log')
    shutil.copyfile(parent/'native/sharpest.dll',output/'native/prior.dll')
    shutil.copytree(repo/PREPARATION/'rust-boundary',output/'native/rust-aligned')
    run([sys.executable,'-X','utf8','eng/branch-layout-regression.py',output/'regression','--prepare'],'tools/regression-prepare.log')
    shutil.copytree(parent/'host',output/'host');shutil.copytree(parent/'heap-host',output/'heap-host')
    for name in ['inputs.bin','heap-inputs.bin','inputs.json']:shutil.copyfile(parent/name,output/name)
    # Retain every new O0/O2 checker result for the full inherited input corpus.
    data=gzip.decompress((owned/'records/csharp.bin.gz').read_bytes());at=count=0;kernels=[]
    for profile in ['dev','release']:
        dll=ctypes.CDLL(str(output/f'native/{profile}/sharpest.dll'));fn=dll.check
        fn.argtypes=[ctypes.c_void_p,ctypes.c_int,ctypes.c_void_p,ctypes.c_int,ctypes.c_int,ctypes.c_int];fn.restype=ctypes.c_int;kernels.append((dll,fn))
    results=bytearray()
    while at<len(data):
        n=struct.unpack_from('<i',data,at)[0];at+=4;a=(ctypes.c_uint16*n).from_buffer_copy(data[at:at+2*n]);at+=2*n
        m=struct.unpack_from('<i',data,at)[0];at+=4;b=(ctypes.c_uint16*m).from_buffer_copy(data[at:at+2*m]);at+=2*m
        expected=struct.unpack_from('<10i',data,at)[1];at+=40
        values=[fn(a if n else None,n,b if m else None,m,expected,3) for _,fn in kernels]
        if values!=[0,0]:raise ValueError('native corpus failure '+str(count))
        results+=struct.pack('<2i',*values);count+=1
    calibration=[fn(None,0,None,0,1,1) for _,fn in kernels]
    if count!=262864 or calibration!=[2,2]:raise ValueError('native corpus/control incomplete')
    (output/'verification/native-status.bin.gz').write_bytes(gzip.compress(results,mtime=0))
    save('verification/native.json',dict(Inputs=count,Configurations=['dev','release'],WrongExpected=calibration,Rounds=3))
    save('plan.json',dict(PrimaryBaseline='RustDefault',FullAcceptance=False,FreshFullCompilerRegression=True,
        ProcessesPerGroup=7,Samples=12,Warmups=10,Cases=40,FamilySize=42,
        Groups={'default':['release/sharpest.dll','release/rust.dll','prior.dll'],
                'aligned':['release/sharpest.dll','rust-aligned/rust.dll','prior.dll']},
        Nonempty=list(range(30))+list(range(36,40)),PrimaryOverall=list(range(40)),
        Statistic='median paired sample log ratio per process; equal-weight mean over cases',
        Bounds='separate one-sided 95% Bonferroni bounds for 42 endpoints in each of four comparison families',
        Bootstrap='all 7^7 ordered process resamples',ExploratoryUpperLimit=1.10,
        SupplementalRegression='8 scalar/Copy-struct/array cases; 7 CPython ctypes workers; 12 paired samples; separate conservative 42-endpoint correction',
        TimingIncludes='create/copy; three checked queries per round; drop; C ABI and output store',
        ToolPolicy='only existing nodemode tools; unchanged identity and CPU counters across both groups required',
        ProcessMemoryMeasured=False,BuildCostsMeasured=False,GCComparisonMeasured=False))
    run(['pwsh','-NoProfile','-File','eng/benchmark-tool-state.ps1'],'tools/before.json')
    if any(not p['NodeFlag'] for p in json.loads((output/'tools/before.json').read_text(encoding='utf-8-sig'))):raise ValueError('active tool at preflight')
    save('ready.json',dict(At=datetime.now(timezone.utc).isoformat(),PlanSHA256=sha(output/'plan.json'),
        InputsSHA256=sha(output/'inputs.bin'),Images={p.relative_to(output).as_posix():sha(p) for d in ['native','host'] for p in (output/d).rglob('*') if p.is_file()},
        SupplementalImages={n:sha(output/'regression'/n) for n in ['sharpest.dll','rust.dll','prior.dll']}))
    plan=json.loads((output/'plan.json').read_text(encoding='utf-8'))
    for group,paths in plan['Groups'].items():
        for i in range(7):
            path=output/f'timing/{group}/{i}.bin'
            run([output/'host/paired-host.exe',*(output/'native'/p for p in paths),output/'inputs.bin',i,i%6,path],f'timing/{group}/{i}.log')
            path.with_suffix('.bin.gz').write_bytes(gzip.compress(path.read_bytes(),mtime=0));path.unlink()
    for i in range(7):
        run([sys.executable,'-X','utf8','eng/branch-layout-regression.py',output/'regression','--worker',i],f'regression/worker-{i}.log')
    run(['pwsh','-NoProfile','-File','eng/benchmark-tool-state.ps1'],'tools/after.json')
    for name,path in [('sharpest','release/sharpest.dll'),('rust','release/rust.dll'),('rust-aligned','rust-aligned/rust.dll'),('prior','prior.dll')]:
        run(['dotnet',output/'heap-host/Host.dll',output/'native'/path,output/'heap-inputs.bin'],f'heap/{name}.json')
    if any(sha(repo/n)!=v for n,v in after.items()):raise ValueError('sources/binaries changed after gate')
    save('provenance.json',dict(RecordedDirectory=str(output),PrimaryBaseline='RustDefault',FullAcceptance=False,
        FreshFullCompilerRegression=True,Parent=PARENT,ParentSHA256=sha(parent/'archive.json'),
        OwnedParent=OWNED,OwnedParentSHA256=sha(owned/'archive.json'),
        SourceSHA256={n:sha(output/'sources'/n) for n in SOURCES},GateInputs=before,Commands=commands))

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    collect(parser.parse_args().directory)
