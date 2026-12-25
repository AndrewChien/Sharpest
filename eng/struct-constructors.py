"""Collect constructor correctness, actual Rust DLLs and calibrated native heaps; no timing."""
from pathlib import Path
import argparse,hashlib,itertools,json,struct,subprocess

def inputs():
    boundaries=[-2147483648,-2147483647,-65536,-1,0,1,7,65535,65536,2147483646,2147483647]
    for i,(a,b,c) in enumerate(itertools.product(boundaries,repeat=3)):yield a,b,c,i%5-2
    for code in range(65536):yield code-32768,code&7,~code,(code%3)-1
    state=0x1480058
    def next_():
        nonlocal state
        state=(1664525*state+1013904223)&0xffffffff
        return state if state<0x80000000 else state-0x100000000
    for _ in range(16384):yield next_(),next_(),next_(),next_()%7-3

def collect(root):
    root=root.resolve();root.mkdir(parents=True,exist_ok=False)
    commands=[]
    def run(command,name):
        path=root/name;path.parent.mkdir(parents=True,exist_ok=True)
        with path.open('wb') as log:result=subprocess.run(list(map(str,command)),stdout=log,stderr=subprocess.STDOUT)
        commands.append(dict(Command=list(map(str,command)),Log=name,ExitCode=result.returncode))
        (root/'commands.json').write_text(json.dumps(commands,indent=2)+'\n',encoding='utf-8')
        if result.returncode:raise RuntimeError('Failed command retained: '+name)
        print(name,flush=True)
    (root/'inputs.bin').write_bytes(b''.join(struct.pack('<4i',*row) for row in inputs()))
    run(['dotnet','--info'],'tools/dotnet.txt');run(['rustc','-vV'],'tools/rust.txt')
    run(['dotnet','build','benchmarks/struct-constructors/host/Host.csproj','-c','Release','-p:RestoreLockedMode=true','-o',root/'host'],'tools/host-build.log')
    run(['dotnet',root/'host/Host.dll','csharp',root/'inputs.bin',root/'records-csharp.bin'],'records-csharp.json')
    for profile,level in [('dev',0),('release',2)]:
        native=root/f'native/{profile}'
        run(['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library','benchmarks/struct-constructors/Kernels.sp',
             '--export','retained=Sharpest.ConstructorProbe.Kernels.Sum','--export','stamp=Sharpest.ConstructorProbe.Kernels.Stamp',
             '--export','evolve=Sharpest.ConstructorProbe.Kernels.Evolve','--export','buffer=Sharpest.ConstructorProbe.Kernels.Owned',
             '--profile',profile,'-o',native/'sharpest.dll'],f'native/{profile}/build.log')
        run(['rustc','benchmarks/struct-constructors/main.rs','--crate-name','rust','--crate-type','cdylib','--edition','2024',
             '--target','x86_64-pc-windows-msvc','-C',f'opt-level={level}','-C','panic=abort','-C','target-cpu=x86-64',
             '-C','codegen-units=1','--emit=link,llvm-ir,asm','--out-dir',native],f'native/{profile}/rust.log')
        run(['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',native],f'native/{profile}/inspect.log')
        for side in ['sharpest','rust']:
            label=side+'-'+profile;dll=native/(side+'.dll')
            run(['dotnet',root/'host/Host.dll',dll,root/'inputs.bin',root/f'records-{label}.bin'],f'records-{label}.json')
            for export in ['retained','buffer']:
                for count in [-1,0,1,17,257]:
                    run(['dotnet',root/'host/Host.dll','heap',dll,export,count,-2147483648],f'heap/{label}-{export}-{count}.json')
    scope=dict(PrimaryBaseline='Rust',TimingMeasured=False,ProcessMemoryMeasured=False,FullAcceptance=False,
        Target='x86_64-pc-windows-msvc',CPU='x86-64',LTO=False,PGO=False,Profiles=dict(dev=0,release=2),
        HeapScope='Calibrated module IAT HeapAlloc/HeapFree requests; not process memory',
        AllocationFlags='Sharpest array zeroed flags8, Rust flags0 followed by full fill; retained distinction',
        MigrationScope='Ordinary struct constructors and readonly members; not ref struct/CsvRow')
    (root/'scope.json').write_text(json.dumps(scope,indent=2)+'\n',encoding='utf-8')

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    collect(parser.parse_args().directory)
