"""Collect single-call record results, copy-out aliases and actual Rust/Sharpest DLLs."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess


def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def collect(output):
    repo=Path(__file__).resolve().parent.parent;output=output.resolve();output.mkdir(parents=True,exist_ok=False);commands=[]
    def run(args,name,expected=0):
        result=subprocess.run([str(x) for x in args],cwd=repo,capture_output=True)
        dest=output/name;dest.parent.mkdir(parents=True,exist_ok=True);dest.write_bytes(result.stdout+result.stderr)
        commands.append(dict(Arguments=[str(x) for x in args],Log=name,ExitCode=result.returncode,ExpectedExitCode=expected))
        if result.returncode!=expected:raise RuntimeError(name+': exit '+str(result.returncode))
        return result.stdout.decode('utf-8-sig',errors='replace')
    rust=run(['rustc','-vV'],'tools/rust.txt')
    if 'release: 1.98.1' not in rust or 'LLVM version: 22.1.8' not in rust:raise ValueError('Rust compiler differs')
    paths=['examples/int32-records/'+p for p in ('Api.sp','sample.tsv','host/Host.csproj','host/Program.cs','host/packages.lock.json')]
    paths+=['lib/Sharpest.Text/'+p for p in ('Utf8.sp','Utf8Parser.sp','Int32Records.sp')]
    paths+=['benchmarks/int32-records/'+p for p in ('main.rs','single-pass.rs','Probe.cs','SinglePassProbe.cs',
        'single-pass-host/Host.csproj','single-pass-host/Program.cs','single-pass-host/packages.lock.json')]
    paths+=['eng/'+p for p in ('copyout-records.py','verify-copyout-records.py','verify-int32-records.py','verify-ref-local-codegen.py','inspect-codegen.ps1','toolchain.json')]
    paths+=['global.json','Directory.Build.props']
    paths+=[p.relative_to(repo).as_posix() for p in (repo/'src/Sharpest.Compiler').glob('*.cs')]
    hashes={name:sha(repo/name) for name in paths}
    for name in paths:
        dest=output/'sources'/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(repo/name,dest)
    compiler={p.relative_to(repo).as_posix():sha(p) for p in (repo/'src/Sharpest.Cli/bin/Release/net10.0').glob('Sharpest*.dll')}
    (output/'compiler').mkdir()
    for name in compiler:shutil.copyfile(repo/name,output/'compiler'/Path(name).name)
    for project,name in (('benchmarks/int32-records/single-pass-host/Host.csproj','host'),('examples/int32-records/host/Host.csproj','example-host')):
        run(['dotnet','restore',project,'--locked-mode'],f'tools/{name}-restore.txt')
        run(['dotnet','build',project,'-c','Release','--no-restore','-o',output/name],f'tools/{name}-build.txt')
    (output/'records').mkdir()
    run(['dotnet',output/'host/Host.dll','csharp','CSharp',output/'records/CSharp.gz'],'records/CSharp.json')
    files={'sample':repo/'examples/int32-records/sample.tsv'}
    for name,data in (('empty',b''),('invalid',b'a\t1\nb\t2147483648\n'),('overflow',b'a\t2147483647\nb\t1\n')):
        dest=output/f'files/{name}.tsv';dest.parent.mkdir(parents=True,exist_ok=True);dest.write_bytes(data);files[name]=dest
    for profile,level in (('dev',0),('release',2)):
        native=output/'native'/profile;native.mkdir(parents=True)
        run(['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library','examples/int32-records/Api.sp',
            'lib/Sharpest.Text/Int32Records.sp','lib/Sharpest.Text/Utf8Parser.sp','lib/Sharpest.Text/Utf8.sp',
            '--export','summarize=Sharpest.Records.Api.Summarize','--export','summarize_once=Sharpest.Records.Api.SummarizeOnce',
            '--profile',profile,'-o',native/'sharpest.dll'],f'tools/sharpest-{profile}.txt')
        run(['rustc','benchmarks/int32-records/single-pass.rs','--crate-name','rust','--crate-type','cdylib','--edition','2024',
            '--target','x86_64-pc-windows-msvc','-C',f'opt-level={level}','-C','panic=abort','-C','target-cpu=x86-64',
            '--emit=link,llvm-ir,asm','--out-dir',native],f'tools/rust-{profile}.txt')
        run(['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',native],f'tools/disasm-{profile}.txt')
        for impl in ('sharpest','rust'):
            label=impl+'-'+profile;dll=native/(impl+'.dll');host=output/'host/Host.dll'
            run(['dotnet',host,dll,label,output/f'records/{label}.gz'],f'records/{label}.json')
            run(['dotnet',host,'legacy',dll,label+'-legacy',output/f'records/{label}-legacy.gz'],f'records/{label}-legacy.json')
            for mode in ('guard','aliases'):run(['dotnet',host,mode,dll],f'{mode}/{label}.json')
            for kind in range(3):run(['dotnet',host,'invalid',dll,kind],f'invalid/{label}-{kind}.txt',70)
            for name,path in files.items():
                for mode in ('once','legacy'):
                    args=['dotnet',output/'example-host/Host.dll',dll,path]
                    if mode=='once':args.append('--single-pass')
                    run(args,f'file-runs/{label}-{name}-{mode}.json',0 if name in ('sample','empty') else 1)
    parent=repo/'benchmarks/results/2026-12-25-readonly-buffer-records-win-x64'
    (output/'regression').mkdir();shutil.copyfile(parent/'native/release/sharpest.dll',output/'regression/parent-sharpest.dll')
    sources=[parent/'sources'/p for p in ('examples/int32-records/Api.sp','lib/Sharpest.Text/Int32Records.sp','lib/Sharpest.Text/Utf8Parser.sp','lib/Sharpest.Text/Utf8.sp')]
    for i,p in enumerate(sources):shutil.copyfile(p,output/f'regression/input-{i}.sp')
    run(['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library',*sources,
        '--export','summarize=Sharpest.Records.Api.Summarize','--profile','release','-o',output/'regression/sharpest.dll'],'tools/legacy-rebuild.txt')
    if any(sha(repo/name)!=value for name,value in hashes.items()) or any(sha(repo/name)!=value for name,value in compiler.items()):raise ValueError('Inputs changed during collection')
    images={p.relative_to(output).as_posix():sha(p) for folder in ('compiler','host','example-host','native','regression') for p in (output/folder).rglob('*') if p.is_file()}
    origin=dict(PrimaryBaseline='Rust',FullAcceptance=False,TimingMeasured=False,ProcessMemoryMeasured=False,Target='x86_64-pc-windows-msvc',CPU='x86-64',
        Profiles={'dev':0,'release':2},SharpestLLVM='20.1.2',RustVersion=rust.splitlines(),LTO=False,PGO=False,
        SourceSHA256=hashes,CompilerSHA256=compiler,ImageSHA256=images,Commands=commands,
        RegressionParentArchive='../2026-12-25-readonly-buffer-records-win-x64',RegressionParentArchiveSHA256=sha(parent/'archive.json'),
        Scope='Single-call copy-out results; old four-call interface retained; no runtime or memory performance claim.')
    (output/'provenance.json').write_text(json.dumps(origin,indent=2),encoding='utf-8')
    print(json.dumps(dict(Output=str(output),Configurations=9,FileRuns=32,GuardCases=512,AliasCases=384,InvalidOutputRuns=12)))


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('output',type=Path);args=p.parse_args();collect(args.output)
