"""Build and check the sequence-length range candidate in a fresh ignored snapshot."""
import argparse
import importlib.util
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / "benchmarks/sequence-batches"))
import study as S

spec = importlib.util.spec_from_file_location("sequence_length_range", HERE / "sequence-length-range.py")
candidate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(candidate)


def run(folder, args, name, overrides=None):
    result = S.command(folder, args, name, overrides)
    S.require(result["exit_code"] == 0, "Command failed: " + name)
    return result


def main(destination):
    S.require(not destination.exists(), "Destination must not exist")
    S.require(sys.platform == "win32", "The native comparison requires Windows x64")
    S.require("SHARPEST_LLVM_PASSES" not in os.environ, "Use the production optimization pipeline")
    destination.mkdir(parents=True)
    source_snapshot = destination / "source"
    source_snapshot.mkdir()
    for path in [*HERE.glob("*sequence_length_range*"), HERE / "sequence-length-range.py",
                 HERE / "SequenceLengthRangeCandidateTests.cs",
                 ROOT / "benchmarks/sequence-batches/study.py",
                 ROOT / "benchmarks/csv-row-scan/index-diagnose.py",
                 ROOT / "eng/verify-stack-probes.py",
                 ROOT / "tests/Sharpest.Compiler.Tests/MultiInputBorrowTests.cs",
                 ROOT / "src/Sharpest.Compiler/LlvmEmitter.cs"]:
        if path.is_file():
            target = source_snapshot / path.relative_to(ROOT)
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(path, target)
    work = destination / "workspace"
    work.mkdir()
    tracked = subprocess.check_output(["git", "ls-files", "-z"], cwd=ROOT).decode("utf-8").rstrip("\0").split("\0")
    original = {}
    for name in tracked:
        source = ROOT / name
        if not source.is_file():
            continue
        target = work / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, target)
        original[name] = S.sha(source)

    emitter = work / "src/Sharpest.Compiler/LlvmEmitter.cs"
    emitter.write_bytes(candidate.patch(emitter.read_bytes()))
    signatures = work / "tests/Sharpest.Compiler.Tests/MultiInputBorrowTests.cs"
    signatures.write_bytes(candidate.signature_tests(signatures.read_bytes()))
    candidate_test = work / "tests/Sharpest.Compiler.Tests/SequenceLengthRangeCandidateTests.cs"
    shutil.copy2(HERE / "SequenceLengthRangeCandidateTests.cs", candidate_test)
    S.save(destination / "origin.json", dict(
        head=subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, encoding="utf-8").strip(),
        root=str(ROOT), workspace=str(work), original=original,
        changed={"src/Sharpest.Compiler/LlvmEmitter.cs": S.sha(emitter),
                 "tests/Sharpest.Compiler.Tests/MultiInputBorrowTests.cs": S.sha(signatures),
                 "tests/Sharpest.Compiler.Tests/SequenceLengthRangeCandidateTests.cs": S.sha(candidate_test)},
        production_change=False, adopted=False, timed=False,
    ))

    tests = work / "tests/Sharpest.Compiler.Tests/Sharpest.Compiler.Tests.csproj"
    run(destination, ["dotnet", "restore", tests, "--locked-mode"], "restore.log")
    run(destination, ["dotnet", "test", tests, "-c", "Release", "--no-restore",
        "--filter", "FullyQualifiedName~SequenceLengthRangeCandidateTests|FullyQualifiedName~MultiInputBorrowTests",
        "--logger", "trx;LogFileName=range.trx", "--results-directory", destination / "tests"], "tests.log")
    run(destination, ["dotnet", "build", ROOT / "src/Sharpest.Cli/Sharpest.Cli.csproj",
        "-c", "Release", "--no-restore"], "parent-cli.log")
    run(destination, ["dotnet", "build", work / "src/Sharpest.Cli/Sharpest.Cli.csproj",
        "-c", "Release", "--no-restore"], "candidate-cli.log")
    run(destination, ["dotnet", "--info"], "dotnet-info.log")
    run(destination, ["rustc", "--version", "--verbose"], "rust-version.log")

    libraries = destination / "libraries"
    libraries.mkdir()
    source = "benchmarks/lists/Kernels.sp"
    export = ["--export", "prefix=Sharpest.Lists.Kernels.Prefix",
              "--export", "grow=Sharpest.Lists.Kernels.Grow", "--profile", "release"]
    parent_cli = ROOT / "src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll"
    candidate_cli = work / "src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll"
    for name, cli, env in [
        ("parent", parent_cli, {"SHARPEST_TARGET_CPU": "x86-64", "SHARPEST_TARGET_FEATURES": "+cx16,+sse,+sse2,+sse3,+sahf"}),
        ("candidate", candidate_cli, {"SHARPEST_TARGET_CPU": "x86-64", "SHARPEST_TARGET_FEATURES": "+cx16,+sse,+sse2,+sse3,+sahf"}),
    ]:
        run(destination, ["dotnet", cli, "build-library", source, *export,
            "-o", libraries / (name + ".dll")], name + ".build.log", env)

    run(destination, ["rustc", ROOT / "benchmarks/lists/main.rs", "--edition=2024",
        "--crate-type=cdylib", "--crate-name=rust", "-C", "opt-level=2",
        "-C", "panic=abort", "-C", "codegen-units=1", "-C", "target-cpu=x86-64",
        "-C", "target-feature=+cmpxchg16b,+sse,+sse2,+sse3",
        "--emit=link,obj,llvm-ir,asm", "-o", libraries / "rust.dll"], "rust.log")

    host = destination / "host"
    host.mkdir()
    shutil.copy2(ROOT / "benchmarks/lists/Probe.cs", host / "Probe.cs")
    (host / "Host.csproj").write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
        '<TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
        '<Nullable>enable</Nullable></PropertyGroup></Project>', encoding="utf-8")
    (host / "Program.cs").write_text(
        'using System.Text.Json;\nvar outputs = args.SelectMany((path,index) => '
        'ListProbe.Run(path, new[] { "parent", "candidate", "rust" }[index])).ToArray();\n'
        'Console.WriteLine(JsonSerializer.Serialize(new { Runtime=Environment.Version.ToString(), Outputs=outputs }));\n', encoding="utf-8")
    run(destination, ["dotnet", "run", "--project", host / "Host.csproj", "-c", "Release", "--",
        libraries / "parent.dll", libraries / "candidate.dll", libraries / "rust.dll"], "oracle.log")
    oracle = json.loads((destination / "oracle.log").read_text(encoding="utf-8-sig"))
    S.require(oracle["Runtime"] == "10.0.10", "The oracle host uses the required local .NET runtime")
    rows = oracle["Outputs"]
    S.require(len(rows) == 210 and all(row["Expected"] == row["Actual"] for row in rows),
        "Every parent/candidate/Rust result matches the independent list oracle")
    S.save(destination / "oracle-report.json", dict(rows=len(rows), implementations=3,
        each_implementation=70, runtime=oracle["Runtime"], output_sha256=S.sha(destination / "oracle.log")))

    vswhere = Path("C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe")
    S.require(vswhere.is_file(), "Visual Studio vswhere.exe is required for actual PE disassembly")
    install = Path(subprocess.check_output([vswhere, "-latest", "-products", "*", "-requires",
        "Microsoft.VisualStudio.Component.VC.Tools.x86.x64", "-property", "installationPath"], text=True).strip())
    versions = list((install / "VC/Tools/MSVC").iterdir())
    S.require(versions, "MSVC x64 tools are required for actual PE disassembly")
    version = max(versions, key=lambda path: tuple(map(int, path.name.split("."))))
    dumpbin = version / "bin/Hostx64/x64/dumpbin.exe"
    S.save(destination / "toolchain.json", dict(dumpbin=str(dumpbin), dumpbin_sha256=S.sha(dumpbin)))
    for name in ["parent", "candidate", "rust"]:
        run(destination, [dumpbin, "/nologo", "/disasm", libraries / (name + ".dll")], name + ".disasm.log")
        run(destination, [dumpbin, "/nologo", "/headers", "/exports", "/pdata", libraries / (name + ".dll")], name + ".pe.log")
        obj = libraries / (name + (".o" if name == "rust" else ".obj"))
        run(destination, [dumpbin, "/nologo", "/disasm", "/symbols", obj], name + ".object-disasm.log")
    S.save(destination / "actual.json", dict(
        libraries={name: {suffix: S.sha(libraries / (name + suffix)) for suffix in [".dll", ".obj", ".o", ".ll", ".s", ".codegen.ll"]
                          if (libraries / (name + suffix)).is_file()}
                   for name in ["parent", "candidate", "rust"]},
        disassembly={name: S.sha(destination / (name + ".disasm.log")) for name in ["parent", "candidate", "rust"]},
        object_disassembly={name: S.sha(destination / (name + ".object-disasm.log")) for name in ["parent", "candidate", "rust"]},
        pe={name: S.sha(destination / (name + ".pe.log")) for name in ["parent", "candidate", "rust"]},
    ))
    print(json.dumps(S.read(destination / "actual.json"), indent=2))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("destination", type=Path)
    main(parser.parse_args().destination.resolve())
