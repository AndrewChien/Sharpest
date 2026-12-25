"""Collect actual caller-buffer parsing DLLs and whole-input correctness records."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def collect(output):
    root=Path(__file__).resolve().parent.parent
    output=output.resolve();output.mkdir(parents=True,exist_ok=False)
    commands=[]

    def run(args,name,expected=0):
        result=subprocess.run([str(x) for x in args],cwd=root,capture_output=True,encoding='utf-8',errors='replace')
        dest=output/name;dest.parent.mkdir(parents=True,exist_ok=True)
        dest.write_text(result.stdout+result.stderr,encoding='utf-8')
        commands.append(dict(Arguments=[str(x) for x in args],Log=name,ExitCode=result.returncode,ExpectedExitCode=expected))
        if result.returncode!=expected: raise RuntimeError(f'{name}: exit {result.returncode}')
        return result.stdout

    version=run(['rustc','-vV'],'tools/rust.txt')
    if 'release: 1.98.1\n' not in version or 'LLVM version: 22.1.8\n' not in version: raise ValueError('Rust toolchain differs')
    run(['dotnet','--info'],'tools/dotnet.txt')
    paths=['lib/Sharpest.Text/Utf8.sp','lib/Sharpest.Text/Utf8Parser.sp','lib/Sharpest.Text/Int32Records.sp',
        'examples/int32-records/Api.sp','examples/int32-records/Program.sp','examples/int32-records/sample.tsv',
        'examples/int32-records/host/Host.csproj','examples/int32-records/host/Program.cs',
        'benchmarks/int32-records/main.rs','benchmarks/int32-records/Probe.cs',
        'benchmarks/int32-records/host/Host.csproj','benchmarks/int32-records/host/Program.cs',
        'benchmarks/int32-records/host/GuardProbe.cs',
        'eng/int32-records.py','eng/inspect-codegen.ps1','eng/toolchain.json','global.json','Directory.Build.props']
    paths.extend(p.relative_to(root).as_posix() for p in (root/'src/Sharpest.Compiler').glob('*.cs'))
    hashes={name:sha(root/name) for name in paths}
    for name in hashes:
        dest=output/'sources'/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(root/name,dest)
    compiler={p.relative_to(root).as_posix():sha(p) for p in (root/'src/Sharpest.Cli/bin/Release/net10.0').glob('Sharpest*.dll')}
    (output/'compiler').mkdir()
    for name in compiler: shutil.copyfile(root/name,output/'compiler'/Path(name).name)
    for project,name in (('benchmarks/int32-records/host/Host.csproj','host'),('examples/int32-records/host/Host.csproj','example-host')):
        run(['dotnet','build',project,'-c','Release','-o',output/name],f'tools/{name}-build.txt')
    (output/'records').mkdir()
    run(['dotnet',output/'host/Host.dll','csharp','CSharp',output/'records/CSharp.gz'],'records/CSharp.json')
    files={'sample':'examples/int32-records/sample.tsv'}
    for name,data in (('empty',b''),('invalid',b'a\t1\nb\t2147483648\n'),('overflow',b'a\t2147483647\nb\t1\n')):
        dest=output/'files'/f'{name}.tsv';dest.parent.mkdir(parents=True,exist_ok=True);dest.write_bytes(data);files[name]=str(dest)
    for profile,level in (('dev',0),('release',2)):
        native=output/'native'/profile;native.mkdir(parents=True)
        run(['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library',
             'examples/int32-records/Api.sp','lib/Sharpest.Text/Int32Records.sp','lib/Sharpest.Text/Utf8Parser.sp','lib/Sharpest.Text/Utf8.sp',
             '--export','summarize=Sharpest.Records.Api.Summarize','--profile',profile,'-o',native/'sharpest.dll'],f'tools/sharpest-{profile}.txt')
        run(['rustc','benchmarks/int32-records/main.rs','--crate-name','rust','--crate-type','cdylib','--edition','2024',
             '--target','x86_64-pc-windows-msvc','-C',f'opt-level={level}','-C','panic=abort','-C','target-cpu=x86-64',
             '--emit=link,llvm-ir,asm','--out-dir',native],f'tools/rust-{profile}.txt')
        run(['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',native],f'tools/disasm-{profile}.txt')
        for implementation in ('sharpest','rust'):
            label=f'{implementation}-{profile}';dll=native/f'{implementation}.dll'
            run(['dotnet',output/'host/Host.dll',dll,label,output/f'records/{label}.gz'],f'records/{label}.json')
            run(['dotnet',output/'host/Host.dll','guard',dll],f'guard/{label}.json')
            for name,path in files.items():
                run(['dotnet',output/'example-host/Host.dll',dll,path],f'file-runs/{label}-{name}.json',0 if name in ('sample','empty') else 1)
    for name,value in hashes.items():
        if sha(root/name)!=value: raise ValueError('Source changed: '+name)
    for name,value in compiler.items():
        if sha(root/name)!=value: raise ValueError('Compiler changed: '+name)
    origin=dict(PrimaryBaseline='Rust',FullAcceptance=False,TimingMeasured=False,ProcessMemoryMeasured=False,
        Target='x86_64-pc-windows-msvc',CPU='x86-64',SharpestLLVM='20.1.2',RustVersion=version.splitlines(),
        Profiles={'dev':0,'release':2},LTO=False,PGO=False,SourceSHA256=hashes,CompilerSHA256=compiler,Commands=commands,
        Scope='synchronous shared caller-owned byte buffers; explicit pinning in .NET host; no ownership transfer')
    (output/'provenance.json').write_text(json.dumps(origin,indent=2),encoding='utf-8')
    print(json.dumps(dict(Output=str(output),Implementations=5,FileRuns=16)))


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('output',type=Path)
    collect(parser.parse_args().output)
