"""Build frozen parent/candidate/Rust inputs from two explicit, separately built CLIs."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]


def prepare(parent_cli, candidate_cli, output):
    output.mkdir(parents=True, exist_ok=False)
    commands = []

    def run(args, log, stdout=None):
        with (output/log).open('xb') as stream:
            result = subprocess.run(list(map(str, args)), cwd=ROOT, stdout=stream, stderr=subprocess.STDOUT)
        commands.append(dict(args=list(map(str, args)), exit_code=result.returncode, log=log))
        (output/'commands.json').write_text(json.dumps(commands, indent=2), encoding='utf-8')
        if result.returncode:
            raise RuntimeError('Command failed: '+log)
        if stdout is not None:
            (output/stdout).write_bytes((output/log).read_bytes())

    identities = {}
    for label, cli in [('before', parent_cli), ('after', candidate_cli)]:
        identities[label] = dict(path=str(cli), files={p.relative_to(cli.parent).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest()
            for p in sorted(cli.parent.rglob('*')) if p.is_file()})
    (output/'cli-identities.json').write_text(json.dumps(identities, indent=2), encoding='utf-8')
    run(['dotnet', 'restore', 'benchmarks/moved-handle-clearing/Host.csproj', '--locked-mode'], 'restore-host.log')
    run(['dotnet', 'build', 'benchmarks/moved-handle-clearing/Host.csproj', '-c', 'Release', '--no-restore'], 'build-host.log')
    run(['rustc', '--version', '--verbose'], 'rust-version.txt')
    run(['dotnet', '--info'], 'dotnet-info.txt')
    vswhere = Path(os.environ['ProgramFiles(x86)'])/'Microsoft Visual Studio/Installer/vswhere.exe'
    vs = Path(subprocess.check_output([str(vswhere), '-latest', '-products', '*', '-requires', 'Microsoft.VisualStudio.Component.VC.Tools.x86.x64', '-property', 'installationPath'], text=True).strip())
    msvc = max((vs/'VC/Tools/MSVC').iterdir(), key=lambda p: tuple(map(int, p.name.split('.'))))
    dumpbin = msvc/'bin/Hostx64/x64/dumpbin.exe'
    (output/'dumper.json').write_text(json.dumps(dict(path=str(dumpbin), sha256=hashlib.sha256(dumpbin.read_bytes()).hexdigest())), encoding='utf-8')
    run([sys.executable, '-X', 'utf8', 'benchmarks/moved-handle-clearing/verify.py', 'generate', output/'inputs.bin'], 'generate.log')
    for level, profile in [(0, 'dev'), (2, 'release')]:
        for label, cli in [('before', parent_cli), ('after', candidate_cli)]:
            name = f'{label}-o{level}'
            args = ['dotnet', cli, 'build-library', 'benchmarks/moved-handle-clearing/Kernels.sp', '--profile', profile, '-o', output/(name+'.dll'), '--timings', output/(name+'.timings.json')]
            for export, method in [('array_swap', 'ArraySwap'), ('list_swap', 'ListSwap'), ('array_control', 'ArrayControl'), ('list_control', 'ListControl')]:
                args += ['--export', export+'=Api.'+method]
            run(args, name+'.build.log')
        run(['rustc', 'benchmarks/moved-handle-clearing/reference.rs', '--edition=2024', '--crate-type=cdylib', '-C', f'opt-level={level}', '-C', 'panic=abort', '-C', 'codegen-units=1', '-C', 'target-cpu=x86-64', '--emit=link,obj,llvm-ir,asm', '--crate-name', f'rust_o{level}', '--out-dir', output], f'rust-o{level}.build.log')
        for name in [f'before-o{level}', f'after-o{level}', f'rust_o{level}']:
            run([dumpbin, '/nologo', '/disasm:nobytes', output/(name+'.dll')], name+'.disasm.txt')
            suffix = '.o' if name.startswith('rust') else '.obj'
            run([dumpbin, '/nologo', '/disasm', output/(name+suffix)], name+'.object-disasm.txt')
            run([dumpbin, '/nologo', '/headers', '/exports', '/imports', '/pdata', output/(name+'.dll')], name+'.pe.txt')
            run(['dotnet', ROOT/'benchmarks/moved-handle-clearing/bin/Release/net10.0/Host.dll', output/(name+'.dll'), output/'inputs.bin'], name+'.json')
    run(['rustc', 'benchmarks/moved-handle-clearing/timing-host.rs', '--edition=2024', '-C', 'opt-level=2', '-C', 'panic=abort', '-C', 'codegen-units=1', '-C', 'target-cpu=x86-64', '-o', output/'timing-host.exe'], 'build-timing-host.log')
    run([sys.executable, '-X', 'utf8', 'benchmarks/moved-handle-clearing/verify.py', 'verify', output], 'verification.log', 'verification.json')
    run([sys.executable, '-X', 'utf8', 'benchmarks/moved-handle-clearing/codegen.py', output], 'codegen.log', 'codegen.json')
    print(json.dumps(dict(directory=str(output), commands=len(commands), primary_baseline='Rust')))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--parent-cli', type=Path, required=True)
    parser.add_argument('--candidate-cli', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    if any(os.getenv(k) for k in ['SHARPEST_TARGET_CPU', 'SHARPEST_TARGET_FEATURES', 'SHARPEST_LLVM_PASSES']):
        raise SystemExit('Default generic x86-64/O0/O2 required')
    prepare(args.parent_cli.resolve(), args.candidate_cli.resolve(), args.output.resolve())
