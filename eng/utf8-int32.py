"""Build and record strict Int32 correctness and heap evidence; deliberately no timing."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def collect(output):
    root=Path(__file__).resolve().parent.parent
    output=output.resolve()
    output.mkdir(parents=True,exist_ok=False)
    commands=[]

    def run(arguments,log):
        result=subprocess.run([str(x) for x in arguments],cwd=root,capture_output=True,encoding='utf-8',errors='replace')
        (output/log).parent.mkdir(parents=True,exist_ok=True)
        (output/log).write_text(result.stdout+result.stderr,encoding='utf-8')
        commands.append(dict(Arguments=[str(x) for x in arguments],Log=log,ExitCode=result.returncode))
        if result.returncode:
            raise RuntimeError(f'{log}: command failed with {result.returncode}')
        return result.stdout

    rust=run(['rustc','-vV'],'tools/rust.txt')
    if 'release: 1.98.1\n' not in rust or 'LLVM version: 22.1.8\n' not in rust:
        raise ValueError('This batch requires Rust 1.98.1 / LLVM 22.1.8.')
    run(['dotnet','--info'],'tools/dotnet.txt')
    sysroot=run(['rustc','--print','sysroot'],'tools/rust-sysroot.txt').strip()
    paths=['lib/Sharpest.Text/Utf8Parser.sp','benchmarks/utf8-int32/Kernels.sp',
        'benchmarks/utf8-int32/Probe.cs','benchmarks/utf8-int32/main.rs',
        'benchmarks/utf8-int32/host/Host.csproj','benchmarks/utf8-int32/host/Program.cs',
        'benchmarks/retained-objects/host/Host.csproj','benchmarks/retained-objects/host/Program.cs',
        'benchmarks/retained-objects/host/HeapObservation.cs','eng/utf8-int32.py','eng/inspect-codegen.ps1',
        'Directory.Build.props','global.json','examples/utf8-int32/Program.sp']
    sources={name:sha(root/name) for name in paths}
    for name in sources:
        dest=output/'sources'/name
        dest.parent.mkdir(parents=True,exist_ok=True)
        shutil.copyfile(root/name,dest)
    run(['dotnet','build','benchmarks/utf8-int32/host/Host.csproj','-c','Release','-o',output/'host'],'tools/host-build.txt')
    run(['dotnet','build','benchmarks/retained-objects/host/Host.csproj','-c','Release','--no-restore',
         '-p:SelfContained=false','-o',output/'heap-host'],'tools/heap-host-build.txt')
    records=output/'records'
    records.mkdir()
    run(['dotnet',output/'host/Host.dll','csharp','CSharp',records/'CSharp.gz'],'records/CSharp.json')
    for profile,level in (('dev',0),('release',2)):
        native=output/'native'/profile
        native.mkdir(parents=True)
        run(['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library',
             'lib/Sharpest.Text/Utf8Parser.sp','benchmarks/utf8-int32/Kernels.sp',
             '--export','packed=Sharpest.Int32Parsing.Kernels.Packed',
             '--export','zeros=Sharpest.Int32Parsing.Kernels.Zeros',
             '--profile',profile,'-o',native/'sharpest.dll'],f'tools/sharpest-{profile}.txt')
        run(['rustc','benchmarks/utf8-int32/main.rs','--crate-name','rust','--crate-type','cdylib',
             '--edition','2024','--target','x86_64-pc-windows-msvc','-C',f'opt-level={level}',
             '-C','panic=abort','-C','target-cpu=x86-64','--emit=link,llvm-ir,asm','--out-dir',native],
            f'tools/rust-{profile}.txt')
        run(['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',native],f'tools/disasm-{profile}.txt')
        for implementation in ('sharpest','rust'):
            label=f'{implementation}-{profile}'
            dll=native/f'{implementation}.dll'
            run(['dotnet',output/'host/Host.dll',dll,label,records/f'{label}.gz'],f'records/{label}.json')
            for length in (-1,0,1,17,65536):
                for kind in range(4):
                    run(['dotnet',output/'heap-host/Host.dll','heapbuffer',dll,'zeros',length,kind],
                        f'heap/{label}-{length}-{kind}.json')
    for name,digest in sources.items():
        if sha(root/name)!=digest:
            raise ValueError('Source changed during collection: '+name)
    tools={str(Path(sysroot)/'bin/rustc.exe'):sha(Path(sysroot)/'bin/rustc.exe')}
    compiler={p.relative_to(root).as_posix():sha(p) for p in (root/'src/Sharpest.Cli/bin/Release/net10.0').glob('Sharpest*.dll')}
    (output/'compiler').mkdir()
    for name,digest in compiler.items():
        dest=output/'compiler'/Path(name).name
        shutil.copyfile(root/name,dest)
    provenance=dict(PrimaryBaseline='Rust',FullAcceptance=False,TimingMeasured=False,
        ProcessMemoryMeasured=False,Target='x86_64-pc-windows-msvc',CPU='x86-64',
        SharpestLLVM='20.1.2',RustVersion=rust.splitlines(),Profiles={'dev':0,'release':2},
        LTO=False,PGO=False,SourceSHA256=sources,CompilerSHA256=compiler,ToolSHA256=tools,Commands=commands,
        Scope='strict whole-token parser correctness and caller-buffer heap requests; packed adapters are not allocation-equivalent speed kernels')
    (output/'provenance.json').write_text(json.dumps(provenance,indent=2),encoding='utf-8')
    print(json.dumps(dict(Output=str(output),Implementations=5,PackedCasesEach=98719,LongCasesEach=48,HeapObservations=80)))


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output',type=Path)
    collect(parser.parse_args().output)
