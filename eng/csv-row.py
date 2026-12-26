"""Collect explicit-ownership CsvRow values, actual Rust code and heap observations; no timing."""
from pathlib import Path
import argparse,gzip,itertools,json,struct,subprocess

def rows():
    samples=[[],[97],[34,34],[97,98,99],[34,97,34], [34,97,34,34,98,34],
        [34,97,92,34,98,34],[34,97,92,92,98,34],[34,0,20013,0xd800,0xdfff,13,10,34]]
    for raw,flags,escape,index in itertools.product(samples,range(4),[34,92,0xdfff],[0,1,2147483647]):
        if flags&2 and len(raw)<2:continue
        yield raw,flags,34,escape,index
    for code in range(65536):
        for escape in [34,92]:yield [34,code,escape,34,escape,escape,34],3,34,escape,0
    state=0x1510061
    def next_():
        nonlocal state
        state=(1664525*state+1013904223)&0xffffffff;return state
    for i in range(3072):
        size=next_()%65;flags=next_()%4
        if flags&2:size=max(size,2)
        quote=next_()%65536;escape=next_()%65536
        yield [next_()%65536 for _ in range(size)],flags,quote,escape,[0,1,2147483647][i%3]
    for length in [510,511,512,513,1024]:yield [34]+[97]*length+[34,34,122,34],3,34,34,0

def collect(root):
    root=root.resolve();root.mkdir(parents=True,exist_ok=False);commands=[]
    def run(command,name):
        path=root/name;path.parent.mkdir(parents=True,exist_ok=True);command=list(map(str,command))
        with path.open('wb') as log:result=subprocess.run(command,stdout=log,stderr=subprocess.STDOUT)
        commands.append(dict(Command=command,Log=name,ExitCode=result.returncode))
        (root/'commands.json').write_text(json.dumps(commands,indent=2)+'\n',encoding='utf-8')
        if result.returncode:raise RuntimeError('Failed command retained: '+name)
        print(name,flush=True)
    (root/'inputs.bin').write_bytes(b''.join(struct.pack('<5i',len(raw),flags,quote,escape,index)+struct.pack('<'+'H'*len(raw),*raw) for raw,flags,quote,escape,index in rows()))
    run(['dotnet','--info'],'tools/dotnet.txt');run(['rustc','-vV'],'tools/rust.txt')
    run(['dotnet','build','benchmarks/csv-row/host/Host.csproj','-c','Release','-p:RestoreLockedMode=true','-o',root/'host'],'tools/host-build.log')
    run(['dotnet',root/'host/Host.dll','csharp',root/'inputs.bin',root/'records-csharp.bin'],'records-csharp.json')
    for profile,level in [('dev',0),('release',2)]:
        native=root/f'native/{profile}'
        run(['dotnet','src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll','build-library','benchmarks/csv-row/Kernels.sp',
            'modules/TinyCsvParser/CsvRow.sp','modules/TinyCsvParser/CsvFieldRange.sp','modules/TinyCsvParser/CsvOptions.sp','lib/Sharpest.Text/Utf16String.sp',
            '--export','probe=Sharpest.CsvRowProbe.Kernels.Probe',
            '--export','retained=Sharpest.CsvRowProbe.Kernels.Retained','--profile',profile,'-o',native/'sharpest.dll'],f'native/{profile}/build.log')
        run(['rustc','benchmarks/csv-row/main.rs','--crate-name','rust','--crate-type','cdylib','--edition','2024',
             '--target','x86_64-pc-windows-msvc','-C',f'opt-level={level}','-C','panic=abort','-C','target-cpu=x86-64',
             '-C','codegen-units=1','--emit=link,llvm-ir,asm','--out-dir',native],f'native/{profile}/rust.log')
        run(['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',native],f'native/{profile}/inspect.log')
        for side in ['sharpest','rust']:
            label=side+'-'+profile;dll=native/(side+'.dll')
            run(['dotnet',root/'host/Host.dll',dll,root/'inputs.bin',root/f'records-{label}.bin'],f'records-{label}.json')
            for count,mode in itertools.product([-1,0,1,17,257],[0,1]):
                run(['dotnet',root/'host/Host.dll','heap',dll,count,mode,7],f'heap/{label}-{count}-{mode}.json')
    for path in [root/'inputs.bin',*root.glob('records-*.bin')]:
        path.with_suffix(path.suffix+'.gz').write_bytes(gzip.compress(path.read_bytes(),mtime=0));path.unlink()
    scope=dict(PrimaryBaseline='Rust',TimingMeasured=False,ProcessMemoryMeasured=False,FullAcceptance=False,
        Target='x86_64-pc-windows-msvc',CPU='x86-64',Profiles=dict(dev=0,release=2),LTO=False,PGO=False,
        HeapScope='Calibrated module IAT HeapAlloc/HeapFree requests; not process memory',
        MigrationScope='Direct CsvRow construction, metadata, full UTF-16 GetSpan via caller scratch and owned GetString; explicit API changes, no stackalloc, encoding, full package or implicit temporary owner')
    (root/'scope.json').write_text(json.dumps(scope,indent=2)+'\n',encoding='utf-8')

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path);collect(parser.parse_args().directory)
