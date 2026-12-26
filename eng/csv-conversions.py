"""Collect default CSV bool/bool?/int? correctness and actual heap observations.

Run from any directory after building the CLI. This does not measure timing.
All generated output belongs in an ignored directory or external archive.
"""
from pathlib import Path
import argparse, hashlib, json, shutil, subprocess

REPO = Path(__file__).resolve().parents[1]


def collect(directory):
    root = directory.resolve()
    root.mkdir(parents=True, exist_ok=False)
    commands = []

    def run(command, name):
        path = root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        with path.open('wb') as stream:
            process = subprocess.run(list(map(str, command)), cwd=REPO, stdout=stream, stderr=subprocess.STDOUT)
        commands.append(dict(Arguments=list(map(str, command)), Log=name, ExitCode=process.returncode))
        (root / 'commands.json').write_text(json.dumps(commands, indent=2) + '\n')
        if process.returncode:
            raise RuntimeError('Failed command retained: ' + name)
        print(name, flush=True)

    run(['dotnet', '--info'], 'tools/dotnet.txt')
    run(['rustc', '-vV'], 'tools/rust.txt')
    run(['dotnet', 'build', 'benchmarks/csv-conversions/host/Host.csproj', '-c', 'Release',
         '-p:RestoreLockedMode=true', '-o', root / 'host'], 'tools/host-build.log')
    host = root / 'host/Host.dll'
    for mode in ['original', 'csharp']:
        run(['dotnet', host, mode, mode, root / f'records/{mode}.bin.gz'], f'records/{mode}.json')
    for profile, level in [('dev', 0), ('release', 2)]:
        native = root / 'native' / profile
        run(['dotnet', REPO / 'src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll', 'build-library',
             'lib/Sharpest.Text/Utf16Parser.sp', 'benchmarks/csv-conversions/Kernels.sp',
             '--export', 'convert=CsvConversions.Convert', '--export', 'buffer=CsvConversions.Buffer',
             '--profile', profile, '-o', native / 'sharpest.dll'], f'native/{profile}/build.log')
        run(['rustc', 'benchmarks/csv-conversions/main.rs', '--edition=2024', '--crate-name=rust', '--crate-type=cdylib',
             '--target=x86_64-pc-windows-msvc', '-C', f'opt-level={level}', '-C', 'panic=abort',
             '-C', 'target-cpu=x86-64', '-C', 'codegen-units=1', '--emit=link,llvm-ir,asm',
             '--out-dir', native], f'native/{profile}/rust.log')
        run(['pwsh', '-NoProfile', '-File', 'eng/inspect-codegen.ps1', '-NativeDirectory', native], f'native/{profile}/inspect.log')
        for side in ['sharpest', 'rust']:
            label = side + '-' + profile
            library = native / (side + '.dll')
            run(['dotnet', host, library, label, root / f'records/{label}.bin.gz'], f'records/{label}.json')
            for mode in range(3):
                for length in [0, 1, 17, 4096]:
                    run(['dotnet', host, 'heap', library, length, mode], f'heap/{label}-{mode}-{length}.json')
                for index, text in enumerate(['', 'TrUe', 'false', '\u3000', 'true ', '1\0', '-2147483648', '\ud800']):
                    encoded = ''.join(f'{ord(c):04X}' for c in text)
                    run(['dotnet', host, 'parseheap', library, encoded, mode], f'parse-heap/{label}-{mode}-{index}.json')
    inputs = ['lib/Sharpest.Text/Utf16Parser.sp', 'benchmarks/csv-conversions/Kernels.sp',
              'benchmarks/csv-conversions/Probe.cs', 'benchmarks/csv-conversions/main.rs',
              'benchmarks/csv-conversions/host/Program.cs', 'benchmarks/csv-conversions/host/Host.csproj',
              'benchmarks/csv-conversions/host/packages.lock.json', 'benchmarks/utf16-int32/Probe.cs',
              'benchmarks/retained-objects/host/HeapObservation.cs', 'third_party/tinycsvparser/upstream.json']
    inputs += ['third_party/tinycsvparser/' + name + '.cs' for name in ['Int32Converter', 'BoolConverter',
               'NullableBoolConverter', 'NullableInt32Converter', 'NullableConverter', 'NonNullableConverter',
               'SpanExtensions', 'ITypeConverter']]
    for name in inputs:
        target = root / 'sources' / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(REPO / name, target)
    manifest = {p.relative_to(root).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest().upper()
                for p in sorted(root.rglob('*')) if p.is_file()}
    (root / 'manifest.json').write_text(json.dumps(manifest, indent=2) + '\n')
    print('Collected original/C#/Sharpest/Rust outputs, code and calibrated heap observations; timing not measured', flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    collect(parser.parse_args().directory)
