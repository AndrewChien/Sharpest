"""Collect readonly borrowed aggregate correctness, actual Rust DLLs and native heap requests; no timing."""
from pathlib import Path
import argparse,itertools,json,struct,subprocess

def rows():
    for row in itertools.product([-1,0,1,2,7,17,257],[-2147483648,-1,0,1,2,7,8,2147483647],
                                 [-2147483648,-65536,-1,0,1,7,65535,65536,2147483647]):yield row
    for code in range(65536):yield 3,code&7,code-32768
    state=0x1490059
    def next_():
        nonlocal state
        state=(1664525*state+1013904223)&0xffffffff
        return state if state<0x80000000 else state-0x100000000
    for _ in range(4096):
        length=next_()%65;rounds=next_();seed=next_()
        yield length,rounds,seed

def collect(root):
    root=root.resolve();root.mkdir(parents=True,exist_ok=False)
    commands=[]
    def run(command,name):
        path=root/name;path.parent.mkdir(parents=True,exist_ok=True)
        command=list(map(str,command))
        with path.open('wb') as log:result=subprocess.run(command,stdout=log,stderr=subprocess.STDOUT)
        commands.append(dict(Command=command,Log=name,ExitCode=result.returncode))
        (root/'commands.json').write_text(json.dumps(commands,indent=2)+'\n',encoding='utf-8')
        if result.returncode:raise RuntimeError('Failed command retained: '+name)
        print(name,flush=True)
    (root/'inputs.bin').write_bytes(b''.join(struct.pack('<3i',*row) for row in rows()))
    run(['dotnet','--info'],'tools/dotnet.txt');run(['rustc','-vV'],'tools/rust.txt')
    run(['dotnet','build','benchmarks/borrowed-aggregates/host/Host.csproj','-c','Release','-p:RestoreLockedMode=true','-o',root/'host'],'tools/host-build.log')
    run(['dotnet',root/'host/Host.dll','csharp',root/'inputs.bin',root/'records-csharp.bin'],'records-csharp.json')
    for profile,level in [('dev',0),('release',2)]:
        native=root/f'native/{profile}'
        run(['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library','benchmarks/borrowed-aggregates/Kernels.sp',
             '--export','retained=Sharpest.BorrowedAggregateProbe.Kernels.Retained','--export','metadata=Sharpest.BorrowedAggregateProbe.Kernels.Metadata',
             '--export','snapshot=Sharpest.BorrowedAggregateProbe.Kernels.Snapshot',
             '--profile',profile,'-o',native/'sharpest.dll'],f'native/{profile}/build.log')
        run(['rustc','benchmarks/borrowed-aggregates/main.rs','--crate-name','rust','--crate-type','cdylib','--edition','2024',
             '--target','x86_64-pc-windows-msvc','-C',f'opt-level={level}','-C','panic=abort','-C','target-cpu=x86-64',
             '-C','codegen-units=1','--emit=link,llvm-ir,asm','--out-dir',native],f'native/{profile}/rust.log')
        run(['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',native],f'native/{profile}/inspect.log')
        for side in ['sharpest','rust']:
            label=side+'-'+profile;dll=native/(side+'.dll')
            run(['dotnet',root/'host/Host.dll',dll,root/'inputs.bin',root/f'records-{label}.bin'],f'records-{label}.json')
            for count in [-1,0,1,17,257]:
                run(['dotnet',root/'host/Host.dll','heap',dll,count,3,-2147483648],f'heap/{label}-{count}.json')
    scope=dict(PrimaryBaseline='Rust',TimingMeasured=False,ProcessMemoryMeasured=False,FullAcceptance=False,
        Target='x86_64-pc-windows-msvc',CPU='x86-64',Profiles=dict(dev=0,release=2),LTO=False,PGO=False,
        HeapScope='Calibrated module IAT HeapAlloc/HeapFree requests; not process memory',
        AllocationFlags='Sharpest zeroed flags8, Rust flags0 then full fill; retained distinction',
        MigrationScope='Readonly ref struct with UTF-16 line/range views; not full original CsvRow or unescaping')
    (root/'scope.json').write_text(json.dumps(scope,indent=2)+'\n',encoding='utf-8')

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    collect(parser.parse_args().directory)
