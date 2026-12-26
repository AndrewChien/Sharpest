"""Collect configured ordinal CSV bool/bool? output, native code and calibrated heap evidence.

Build the Release CLI first. The new output directory must not exist; keep it
outside Git or in artifacts/benchmarks/results. Timing is collected separately.
"""
from pathlib import Path
import argparse, hashlib, json, shutil, subprocess

REPO=Path(__file__).resolve().parents[1]


def collect(directory):
    root=directory.resolve();root.mkdir(parents=True,exist_ok=False);commands=[]
    def run(command,name):
        output=root/name;output.parent.mkdir(parents=True,exist_ok=True)
        with output.open('wb') as stream:
            process=subprocess.run(list(map(str,command)),cwd=REPO,stdout=stream,stderr=subprocess.STDOUT)
        commands.append(dict(Arguments=list(map(str,command)),Log=name,ExitCode=process.returncode))
        (root/'commands.json').write_text(json.dumps(commands,indent=2)+'\n')
        if process.returncode:raise RuntimeError('Failed command retained: '+name)
        print(name,flush=True)
    run(['dotnet','--info'],'tools/dotnet.txt');run(['rustc','-vV'],'tools/rust.txt')
    run(['dotnet','build','benchmarks/csv-ordinal-tokens/host/Host.csproj','-c','Release','-p:RestoreLockedMode=true','-o',root/'host'],'tools/host-build.log')
    host=root/'host/Host.dll'
    for side in ['original','csharp']:
        run(['dotnet',host,side,side,root/f'records/{side}.bin.gz'],f'records/{side}.json')
    inputs=['lib/Sharpest.Text/Utf16Parser.sp','modules/TinyCsvParser/OrdinalBoolConverter.sp','benchmarks/csv-ordinal-tokens/Kernels.sp']
    cli=REPO/'src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll'
    layout_source=root/'layout.sp'
    layout_source.write_text('using System;using TinyCsvParser.Native;static class LayoutProbe{static int Main(){var c=new OrdinalBoolConverter(ReadOnlySpan<char>.Empty,ReadOnlySpan<char>.Empty);bool value;return c.TryConvert(ReadOnlySpan<char>.Empty,out value)?1:0;}}\n')
    run(['dotnet',cli,'layout',*inputs,layout_source],'tools/layout.txt')
    observations=[('Yes','Yes','No'),('No','Yes','No'),('same','same','same'),('','',''),
                  ('\u3000','\u3000',''),('\0','\0','\0x'),('中\ud800','中\ud800','中\udfff'),('no','Yes','No')]
    for profile,level in [('dev',0),('release',2)]:
        native=root/'native'/profile
        run(['dotnet',cli,'build-library',*inputs,'--export','convert=OrdinalConversions.Convert','--export','buffer=OrdinalConversions.Buffer',
             '--profile',profile,'-o',native/'sharpest.dll'],f'native/{profile}/build.log')
        run(['rustc','benchmarks/csv-ordinal-tokens/main.rs','--edition=2024','--crate-name=rust','--crate-type=cdylib',
             '--target=x86_64-pc-windows-msvc','-C',f'opt-level={level}','-C','target-cpu=x86-64','-C','panic=abort',
             '-C','codegen-units=1','--emit=link,llvm-ir,asm','--out-dir',native],f'native/{profile}/rust.log')
        run(['pwsh','-NoProfile','-File','eng/inspect-codegen.ps1','-NativeDirectory',native],f'native/{profile}/inspect.log')
        run(['dotnet',host,'metadata',native/'rust.dll'],f'native/{profile}/rust-layout.json')
        for side in ['sharpest','rust']:
            label=side+'-'+profile;library=native/(side+'.dll')
            run(['dotnet',host,library,label,root/f'records/{label}.bin.gz'],f'records/{label}.json')
            for mode in range(2):
                for length in [0,1,17,4096]:
                    run(['dotnet',host,'heap',library,length,mode],f'heap/{label}-{mode}-{length}.json')
                for index,values in enumerate(observations):
                    encoded=[''.join(f'{ord(c):04X}' for c in value) for value in values]
                    run(['dotnet',host,'parseheap',library,*encoded,mode],f'parse-heap/{label}-{mode}-{index}.json')
    inputs+=['benchmarks/csv-ordinal-tokens/'+name for name in ['Probe.cs','main.rs','host/Host.csproj','host/Program.cs','host/packages.lock.json']]
    inputs+=['third_party/tinycsvparser/'+name for name in ['BoolConverter.cs','NullableBoolConverter.cs','NullableConverter.cs','NonNullableConverter.cs','ITypeConverter.cs','SpanExtensions.cs','upstream.json']]
    inputs+=['benchmarks/retained-objects/host/HeapObservation.cs','eng/csv-ordinal-tokens.py','eng/check-csv-ordinal-tokens.py']
    for name in inputs:
        target=root/'sources'/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(REPO/name,target)
    (root/'manifest.json').write_text(json.dumps({p.relative_to(root).as_posix():hashlib.sha256(p.read_bytes()).hexdigest().upper() for p in sorted(root.rglob('*')) if p.is_file()},indent=2)+'\n')
    print('Collected configured ordinal original/C#/Sharpest/Rust records, code, layout and calibrated heap observations; no timing',flush=True)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path);collect(parser.parse_args().directory)
