"""Collect UTF-16 invariant Integer conversion outputs and actual heaps; no timing."""
from pathlib import Path
import argparse,hashlib,json,shutil,subprocess

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest().upper()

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
    run(['rustc','-vV'],'tools/rust.txt')
    run(['dotnet','--info'],'tools/dotnet.txt')
    run(['dotnet','build','benchmarks/utf16-int32/host/Host.csproj','-c','Release','-p:RestoreLockedMode=true','-o',root/'host'],'tools/host-build.log')
    for mode in ['original','csharp']:
        run(['dotnet',root/'host/Host.dll',mode,mode,root/f'records/{mode}.bin.gz'],f'records/{mode}.json')
    for profile,level in [('dev',0),('release',2)]:
        native=root/f'native/{profile}'
        run(['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library',
             'lib/Sharpest.Text/Utf16Parser.sp','benchmarks/utf16-int32/Kernels.sp',
             '--export','parse_utf16=Sharpest.Utf16Int32.Kernels.Parse','--export','buffer=Sharpest.Utf16Int32.Kernels.Buffer',
             '--profile',profile,'-o',native/'sharpest.dll'],f'native/{profile}/build.log')
        run(['rustc','benchmarks/utf16-int32/main.rs','--crate-name','rust','--crate-type','cdylib','--edition','2024',
             '--target','x86_64-pc-windows-msvc','-C',f'opt-level={level}','-C','panic=abort','-C','target-cpu=x86-64',
             '-C','codegen-units=1','--emit=link,llvm-ir,asm','--out-dir',native],f'native/{profile}/rust.log')
        run(['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',native],f'native/{profile}/inspect.log')
        for side in ['sharpest','rust']:
            label=side+'-'+profile;dll=native/(side+'.dll')
            run(['dotnet',root/'host/Host.dll',dll,label,root/f'records/{label}.bin.gz'],f'records/{label}.json')
            for length in [-1,0,1,17,65536]:
                for kind in range(4):
                    run(['dotnet',root/'host/Host.dll','heap',dll,length,kind],f'heap/{label}-{length}-{kind}.json')
            for index,text in enumerate(['','123','-2147483648','2147483648',' \t+007\r\n\0','1\0 ','\ud800','0'*4096]):
                encoded=''.join(f'{ord(c):04X}' for c in text)
                run(['dotnet',root/'host/Host.dll','parseheap',dll,encoded],f'parse-heap/{label}-{index}.json')
    save=dict(PrimaryBaseline='Rust',TimingMeasured=False,ProcessMemoryMeasured=False,FullAcceptance=False,
              Target='x86_64-pc-windows-msvc',CPU='x86-64',LTO=False,PGO=False,Profiles=dict(dev=0,release=2),
              UpstreamCommit='1dd89c087df09f0547e449e3d10c5f563d33ee3e',Semantics='InvariantCulture NumberStyles.Integer; default original Int32Converter',
              NativeCorrectness='Borrowed UTF-16 input, copied out int; no transcoding; overlap checked by host',
              HeapScope='Calibrated borrowed parser plus separately allocated caller buffer; not process memory')
    (root/'scope.json').write_text(json.dumps(save,indent=2)+'\n',encoding='utf-8')
    print('Complete original/C#/Sharpest/Rust records and actual heaps saved',flush=True)

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path)
    collect(p.parse_args().directory)
