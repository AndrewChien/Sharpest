"""Freeze the real static-module migration, Rust u16 comparison and fresh full gate."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def collect(output):
    repo=Path(__file__).resolve().parent.parent
    output=output.resolve()
    output.mkdir(parents=True,exist_ok=False)
    commands=[]
    for original,target in [('tests/Sharpest.Compiler.Tests/TestResults/char-module-final.trx','verification/focused.trx'),
        ('artifacts/char-module-final.log','verification/focused.log')]:
        dest=output/target
        dest.parent.mkdir(parents=True,exist_ok=True)
        shutil.copyfile(repo/original,dest)
    def run(args,name,expected=0):
        result=subprocess.run([str(x) for x in args],cwd=repo,capture_output=True)
        path=output/name
        path.parent.mkdir(parents=True,exist_ok=True)
        path.write_bytes(result.stdout+result.stderr)
        commands.append(dict(Arguments=[str(x) for x in args],Log=name,ExitCode=result.returncode,ExpectedExitCode=expected))
        (output/'commands.json').write_text(json.dumps(commands,indent=2),encoding='utf-8')
        print(name+': '+str(result.returncode),flush=True)
        if result.returncode!=expected:
            raise RuntimeError(name+': exit '+str(result.returncode))
        return result.stdout.decode('utf-8-sig',errors='replace')

    rust=run(['rustc','-vV'],'tools/rust.txt')
    run(['dotnet','--info'],'tools/dotnet.txt')
    if 'release: 1.98.1' not in rust or 'LLVM version: 22.1.8' not in rust:
        raise ValueError('Rust compiler differs')
    for folder,target in [('benchmarks/fastenshtein/host','host'),('examples/fastenshtein/host','example-host')]:
        run(['dotnet','restore',folder,'--locked-mode'],f'tools/{target}-restore.txt')
        run(['dotnet','build',folder,'-c','Release','--no-restore','-o',output/target],f'tools/{target}-build.txt')
    paths=[]
    for folder in ('src','tests','eng','lib','examples','modules','third_party','benchmarks'):
        for path in (repo/folder).rglob('*'):
            parts=path.relative_to(repo).parts
            if path.is_file() and not {'bin','obj','TestResults','results','__pycache__'}.intersection(parts) and path.suffix in (
                '.cs','.sp','.csproj','.json','.props','.ps1','.py','.ll','.rs','.txt','.tsv','.md'):
                paths.append(path.relative_to(repo).as_posix())
    paths+=['global.json','Directory.Build.props','Sharpest.sln','.gitattributes','AGENTS.md','third_party/fastenshtein/LICENSE']
    paths=sorted(set(paths))
    sources={name:sha(repo/name) for name in paths}
    for name in paths:
        target=output/'sources'/name
        target.parent.mkdir(parents=True,exist_ok=True)
        shutil.copyfile(repo/name,target)
    compiler={}
    for name in ('Sharpest.Compiler.dll','Sharpest.Ownership.dll','sharpest.dll','sharpest.deps.json','sharpest.runtimeconfig.json'):
        path=repo/'src/Sharpest.Cli/bin/Release/net10.0'/name
        target=output/'compiler'/name
        target.parent.mkdir(exist_ok=True)
        shutil.copyfile(path,target)
        compiler[name]=sha(path)
    (output/'records').mkdir()
    run(['dotnet',output/'host/Host.dll','csharp','CSharp',output/'records/CSharp.gz'],'records/CSharp.json')
    files={'first':'中文😀\ne\u0301\0尾','second':'中问😁\né\0尾','empty':''}
    for name,value in files.items():
        target=output/f'files/{name}.txt'
        target.parent.mkdir(exist_ok=True)
        target.write_bytes(value.encode('utf-8'))
    for profile,level in (('dev',0),('release',2)):
        native=output/'native'/profile
        native.mkdir(parents=True)
        run(['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library',
            'modules/Fastenshtein/StaticLevenshtein.sp','--export','distance=Fastenshtein.Levenshtein.Distance',
            '--profile',profile,'-o',native/'sharpest.dll'],f'tools/sharpest-{profile}.txt')
        run(['rustc','benchmarks/fastenshtein/main.rs','--crate-name','rust','--crate-type','cdylib','--edition','2024',
            '--target','x86_64-pc-windows-msvc','-C',f'opt-level={level}','-C','panic=abort','-C','target-cpu=x86-64',
            '--emit=link,llvm-ir,asm','--out-dir',native],f'tools/rust-{profile}.txt')
        run(['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',native],f'tools/disasm-{profile}.txt')
        for impl in ('sharpest','rust'):
            label=impl+'-'+profile
            dll=native/(impl+'.dll')
            host=output/'host/Host.dll'
            run(['dotnet',host,dll,label,output/f'records/{label}.gz'],f'records/{label}.json')
            for mode in ('guard','aliases'):
                run(['dotnet',host,mode,dll],f'{mode}/{label}.json')
            for kind in range(8):
                run(['dotnet',host,'invalid',dll,kind],f'invalid/{label}-{kind}.txt',70)
            for first,second in (('first','second'),('first','empty'),('empty','second'),('empty','empty')):
                run(['dotnet',output/'example-host/Host.dll',dll,output/f'files/{first}.txt',output/f'files/{second}.txt'],
                    f'file-runs/{label}-{first}-{second}.json')
    parent=repo/'benchmarks/results/2026-12-25-copyout-records-win-x64'
    regression=output/'regression'
    regression.mkdir()
    shutil.copyfile(parent/'native/release/sharpest.dll',regression/'parent-sharpest.dll')
    inputs=['examples/int32-records/Api.sp','lib/Sharpest.Text/Int32Records.sp','lib/Sharpest.Text/Utf8Parser.sp','lib/Sharpest.Text/Utf8.sp']
    for i,name in enumerate(inputs):
        shutil.copyfile(parent/'sources'/name,regression/f'input-{i}.sp')
    run(['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library',
        *[regression/f'input-{i}.sp' for i in range(4)],
        '--export','summarize=Sharpest.Records.Api.Summarize','--export','summarize_once=Sharpest.Records.Api.SummarizeOnce',
        '--profile','release','-o',regression/'sharpest.dll'],'tools/legacy-rebuild.txt')
    # Freeze all source/project/resource inputs before the fresh full gate.
    # Documentation is permitted to evolve while the compiler gate runs.
    gate_sources={name:value for name,value in sources.items() if not name.endswith('.md')}
    before=dict(gate_sources)
    for name in compiler:
        before['src/Sharpest.Cli/bin/Release/net10.0/'+name]=sha(repo/'src/Sharpest.Cli/bin/Release/net10.0'/name)
    test_assembly='tests/Sharpest.Compiler.Tests/bin/Release/net10.0/Sharpest.Compiler.Tests.dll'
    before[test_assembly]=sha(repo/test_assembly)
    (output/'verification/inputs-before.json').write_text(json.dumps(before,indent=2),encoding='utf-8')
    run(['pwsh','-NoProfile','-File','eng/verify.ps1','-Configuration','Release'],'verification/verify.log')
    after={name:sha(repo/name) for name in before}
    if before!=after:
        raise ValueError('Gate inputs or compiler/test assemblies changed')
    shutil.copyfile(repo/'tests/Sharpest.Compiler.Tests/TestResults/sharpest.trx',output/'verification/sharpest.trx')
    shutil.copytree(repo/'artifacts/verify',output/'verification/examples')
    shutil.copyfile(repo/test_assembly,output/'verification/Sharpest.Compiler.Tests.dll')
    (output/'verification/inputs.json').write_text(json.dumps(dict(Before=before,After=after),indent=2),encoding='utf-8')
    if any(sha(repo/name)!=value for name,value in gate_sources.items()):
        raise ValueError('Inputs changed during collection')
    origin=dict(PrimaryBaseline='Rust',FullAcceptance=False,TimingMeasured=False,ProcessMemoryMeasured=False,
        FreshFullCompilerRegression=True,Target='x86_64-pc-windows-msvc',CPU='x86-64',Profiles={'dev':0,'release':2},
        SharpestLLVM='20.1.2',RustVersion=rust.splitlines(),LTO=False,PGO=False,
        UpstreamCommit='4083e7423c058e28ab1a517729524761807e1e44',SourceSHA256=sources,CompilerSHA256=compiler,
        Commands=commands,Scope='Static Distance module only; instance API and E08 remain incomplete.')
    origin['ImageSHA256']={p.relative_to(output).as_posix():sha(p) for folder in ('compiler','host','example-host','native','regression')
        for p in (output/folder).rglob('*') if p.is_file()}
    (output/'provenance.json').write_text(json.dumps(origin,indent=2),encoding='utf-8')
    print(json.dumps(dict(Output=str(output),Configurations=5,InputsPerConfiguration=262864,GuardCases=256,AliasCases=80,InvalidRuns=32,FileRuns=16)))


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output',type=Path)
    collect(parser.parse_args().output)
