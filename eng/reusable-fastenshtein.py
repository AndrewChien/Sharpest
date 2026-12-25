"""Freeze instance-method/module correctness against Rust and a fresh full gate; no timing claim."""
import argparse
import ctypes
import gzip
import hashlib
import json
from pathlib import Path
import shutil
import struct
import subprocess
import sys


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def collect(output):
    repo=Path(__file__).resolve().parent.parent
    output=output.resolve()
    output.mkdir(parents=True,exist_ok=False)
    commands=[]
    def save(name,value):
        path=output/name
        path.parent.mkdir(parents=True,exist_ok=True)
        path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    def run(args,name):
        path=output/name
        path.parent.mkdir(parents=True,exist_ok=True)
        args=[str(x) for x in args]
        with path.open('xb') as log:
            process=subprocess.Popen(args,cwd=repo,stdout=log,stderr=subprocess.STDOUT)
            code=process.wait()
        commands.append(dict(Arguments=args,Log=name,ExitCode=code,PID=process.pid))
        save('commands.json',commands)
        print(f'{name}: exit {code}',flush=True)
        if code: raise RuntimeError(f'{name}: exit {code}; failed batch preserved')
    unavailable=[]
    for source,name in [('artifacts/receiver-focused.log','first.log'),('artifacts/receiver-second.log','second.log'),
        ('artifacts/receiver-final.log','final.log'),('artifacts/receiver-third.log','third.log'),
        ('artifacts/receiver-resources.trx','resources.trx'),
        ('tests/Sharpest.Compiler.Tests/TestResults/receivers-prep.trx','first.trx'),
        ('tests/Sharpest.Compiler.Tests/TestResults/receivers-second.trx','second.trx'),
        ('tests/Sharpest.Compiler.Tests/TestResults/receivers-final.trx','final.trx')]:
        target=output/'preparation'/name
        target.parent.mkdir(exist_ok=True)
        if (repo/source).is_file(): shutil.copyfile(repo/source,target)
        else: unavailable.append(source)
    save('preparation/unavailable.json',unavailable)
    run(['dotnet','--info'],'tools/dotnet.txt')
    run(['rustc','-vV'],'tools/rust.txt')
    host='benchmarks/fastenshtein/reusable/host'
    run(['dotnet','restore',host,'--locked-mode'],'tools/host-restore.txt')
    run(['dotnet','build',host,'-c','Release','--no-restore','-o',output/'host'],'tools/host-build.txt')
    paths=[]
    for folder in ('src','tests','eng','lib','examples','modules','third_party','benchmarks'):
        for path in (repo/folder).rglob('*'):
            if path.is_file() and not {'bin','obj','TestResults','results','__pycache__'}.intersection(path.relative_to(repo).parts) and path.suffix in (
                '.cs','.sp','.csproj','.json','.props','.ps1','.py','.ll','.rs','.txt','.tsv','.md'):
                paths.append(path.relative_to(repo).as_posix())
    paths+=['global.json','Directory.Build.props','Sharpest.sln','.gitattributes','AGENTS.md','third_party/fastenshtein/LICENSE']
    sources={name:sha(repo/name) for name in sorted(set(paths))}
    for name in sources:
        target=output/'sources'/name
        target.parent.mkdir(parents=True,exist_ok=True)
        shutil.copyfile(repo/name,target)
    for name in ('Sharpest.Compiler.dll','Sharpest.Ownership.dll','sharpest.dll','sharpest.deps.json','sharpest.runtimeconfig.json'):
        target=output/'compiler'/name
        target.parent.mkdir(exist_ok=True)
        shutil.copyfile(repo/'src/Sharpest.Cli/bin/Release/net10.0'/name,target)
    (output/'records').mkdir()
    run(['dotnet',output/'host/Host.dll',output/'records/csharp.bin'],'tools/csharp.txt')
    kernels=[]
    for profile,level in (('dev',0),('release',2)):
        native=output/'native'/profile
        native.mkdir(parents=True)
        run(['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library',
            'modules/Fastenshtein/ReusableLevenshtein.sp','benchmarks/fastenshtein/reusable/Api.sp',
            '--export','check=ReusableApi.Check','--profile',profile,'-o',native/'sharpest.dll'],f'tools/sharpest-{profile}.txt')
        run(['rustc','benchmarks/fastenshtein/reusable/kernel.rs','--crate-name','rust','--crate-type','cdylib','--edition','2021',
            '--target','x86_64-pc-windows-msvc','-C',f'opt-level={level}','-C','panic=abort','-C','target-cpu=x86-64',
            '--emit=link,llvm-ir,asm','--out-dir',native],f'tools/rust-{profile}.txt')
        run(['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',native],f'tools/disasm-{profile}.txt')
        for impl in ('sharpest','rust'):
            library=ctypes.CDLL(str(native/(impl+'.dll')))
            kernel=library.check
            kernel.argtypes=[ctypes.c_void_p,ctypes.c_int,ctypes.c_void_p,ctypes.c_int,ctypes.c_int,ctypes.c_int]
            kernel.restype=ctypes.c_int
            kernels.append((library,kernel))
    data=(output/'records/csharp.bin').read_bytes()
    offset=count=0
    with gzip.open(output/'records/native-status.bin.gz','wb') as stream:
        while offset<len(data):
            n=struct.unpack_from('<i',data,offset)[0]; offset+=4
            a=(ctypes.c_uint16*n).from_buffer_copy(data[offset:offset+2*n]); offset+=2*n
            m=struct.unpack_from('<i',data,offset)[0]; offset+=4
            b=(ctypes.c_uint16*m).from_buffer_copy(data[offset:offset+2*m]); offset+=2*m
            values=struct.unpack_from('<10i',data,offset); offset+=40
            statuses=[kernel(a if n else None,n,b if m else None,m,values[1],3) for _,kernel in kernels]
            stream.write(struct.pack('<4i',*statuses))
            if statuses!=[0]*4: raise ValueError(f'native checker failed at {count}: {statuses}')
            count+=1
    calibration=[kernel(None,0,None,0,1,1) for _,kernel in kernels]
    if calibration!=[2]*4: raise ValueError('wrong-expected calibration did not fail')
    save('calibration.json',dict(WrongExpected=calibration,Inputs=count,Configurations=['sharpest-dev','rust-dev','sharpest-release','rust-release'],Rounds=3))
    (output/'records/csharp.bin.gz').write_bytes(gzip.compress(data,mtime=0))
    (output/'records/csharp.bin').unlink()
    before={name:value for name,value in sources.items() if not name.endswith('.md')}
    for folder in ('src/Sharpest.Cli/bin/Release/net10.0','tests/Sharpest.Compiler.Tests/bin/Release/net10.0'):
        for name in ('Sharpest.Compiler.dll','Sharpest.Ownership.dll','sharpest.dll','Sharpest.Compiler.Tests.dll'):
            path=repo/folder/name
            if path.is_file(): before[path.relative_to(repo).as_posix()]=sha(path)
    save('verification/inputs-before.json',before)
    run(['pwsh','-NoProfile','-File','eng/verify.ps1'],'verification/verify.log')
    after={name:sha(repo/name) for name in before}
    save('verification/inputs.json',dict(Before=before,After=after))
    if before!=after: raise ValueError('gate inputs or binaries changed')
    for name in ('sharpest.trx','receivers-final.trx'):
        shutil.copyfile(repo/'tests/Sharpest.Compiler.Tests/TestResults'/name,output/'verification'/name)
    shutil.copyfile(repo/'tests/Sharpest.Compiler.Tests/bin/Release/net10.0/Sharpest.Compiler.Tests.dll',output/'verification/Sharpest.Compiler.Tests.dll')
    shutil.copytree(repo/'artifacts/verify',output/'verification/examples')
    prior=repo/'benchmarks/results/2026-12-25-char-utf16-fastenshtein-win-x64/verification/sharpest.trx'
    shutil.copyfile(prior,output/'verification/prior.trx')
    save('provenance.json',dict(PrimaryBaseline='Rust',FullAcceptance=False,TimingMeasured=False,ProcessMemoryMeasured=False,
        FreshFullCompilerRegression=True,SourceSHA256=sources,PriorTrxSHA256=sha(prior),
        Images={p.relative_to(output).as_posix():sha(p) for folder in ('compiler','native','host') for p in (output/folder).rglob('*') if p.is_file()}))
    run([sys.executable,'-X','utf8',output/'sources/eng/verify-reusable-fastenshtein.py',output,'--worktree'],'verification/replay.json')
    print('Correctness and fresh gate collected; no timing or memory-parity claim.',flush=True)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output',type=Path)
    collect(parser.parse_args().output)
