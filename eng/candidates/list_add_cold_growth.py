"""Build/replay an isolated Add-growth study against the parent and Rust.

prepare needs the local Windows toolchains, not any historical archive.
verify only reads the supplied archive; restore that archive before replaying.
"""
import argparse
import json
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import xml.etree.ElementTree as ET

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(HERE))
import sequence_length_range_values as V
import sequence_length_range_values_heap as H
import inspect_sequence_length_range as I

OWN = ["eng/candidates/list-add-cold-growth.py", "eng/candidates/list_add_cold_growth.py",
       "eng/candidates/ListAddColdGrowthCandidateTests.cs", "eng/candidates/test_list_add_cold_growth.py"]
SPLIT = ["eng/candidates/list-add-split-growth.py", "eng/candidates/ListAddSplitGrowthCandidateTests.cs",
         "eng/candidates/test_list_add_split_growth.py"]


def dumpbin():
    import os

    if os.environ.get("SHARPEST_LINKER"):
        return Path(os.environ["SHARPEST_LINKER"]).with_name("dumpbin.exe")
    vswhere = Path(os.environ["ProgramFiles(x86)"])/"Microsoft Visual Studio/Installer/vswhere.exe"
    installation = subprocess.check_output([vswhere, "-latest", "-products", "*", "-requires",
        "Microsoft.VisualStudio.Component.VC.Tools.x86.x64", "-property", "installationPath"], text=True).strip()
    versions = (Path(installation)/"VC/Tools/MSVC").iterdir()
    version = max(versions, key=lambda p: tuple(map(int, p.name.split("."))))
    return version/"bin/Hostx64/x64/dumpbin.exe"


def full_gate(folder):
    work = folder/"workspace"
    result = work/"tests/Sharpest.Compiler.Tests/TestResults/sharpest.trx"
    tree = ET.parse(result)
    ns = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
    counters = tree.find("t:ResultSummary/t:Counters", ns).attrib
    V.need(counters["total"] == counters["executed"] == counters["passed"] and int(counters["total"]) > 0,
        "Every complete-gate test executed and passed")
    V.need(all(int(v) == 0 for k, v in counters.items() if k not in {"total", "executed", "passed"}), "No skipped or incomplete full-gate tests")
    rows = tree.findall("t:Results/t:UnitTestResult", ns)
    V.need(len(rows) == int(counters["total"]) and all(r.attrib["outcome"] == "Passed" for r in rows), "Every full TRX result")
    V.need("64-bit .NET 10.0.10" in tree.find("t:ResultSummary/t:Output/t:StdOut", ns).text, "Actual full-gate runtime")
    assemblies = ["Sharpest.Compiler.dll", "Sharpest.Ownership.dll"]
    test_bin = result.parents[1]/"bin/Release/net10.0"
    cli = work/"src/Sharpest.Cli/bin/Release/net10.0"
    V.need(all(V.sha(test_bin/n) == V.sha(cli/n) for n in assemblies), "Full tests and CLI use the same assemblies")
    examples = sorted(p.name for p in (work/"artifacts/verify").glob("*.exe"))
    libraries = sorted(p.name for p in (work/"artifacts/verify").glob("*.dll"))
    V.need(len(examples) == 81 and libraries == ["int32-buffer.dll", "utf-transcode-buffer.dll"], "Complete current examples and external libraries")
    V.need(V.read(folder/"candidate-full-gate.log.command.json")["exit_code"] == 0 and
        "验证通过：构建、回归套件与原生示例。" in (folder/"candidate-full-gate.log").read_text(encoding="utf-8-sig"), "Complete verify.ps1 exit and footer")
    return dict(counters=counters, runtime="10.0.10", examples=examples, external_libraries=libraries,
        compiler_assemblies={n: V.sha(cli/n) for n in assemblies}, verify_source_sha256=V.sha(work/"eng/verify.ps1"))


def prepare(folder, split_growth=False, complete_gate=False):
    import os

    V.need(sys.platform == "win32" and not folder.exists(), "New Windows study directory")
    V.need(not any(os.environ.get(k) for k in ["SHARPEST_TARGET_CPU", "SHARPEST_TARGET_FEATURES", "SHARPEST_LLVM_PASSES"]),
        "No external optimization overrides")
    folder.mkdir(parents=True)
    names = subprocess.check_output(["git", "ls-files", "-z"], cwd=ROOT).decode("utf-8").rstrip("\0").split("\0")
    production = {n: V.sha(ROOT/n) for n in names if n.startswith(("src/", "tests/"))}
    work = folder/"workspace"
    for name in dict.fromkeys(names+OWN+(SPLIT if split_growth else [])):
        target = work/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT/name, target)
    patch_path = SPLIT[0] if split_growth else OWN[0]
    test_path = SPLIT[1] if split_growth else OWN[2]
    candidate = V.load("list_cold_patch", work/patch_path)
    emitter = work/"src/Sharpest.Compiler/LlvmEmitter.cs"
    shutil.copy2(emitter, folder/"parent-emitter.cs")
    emitter.write_bytes(candidate.patch(emitter.read_bytes()))
    shutil.copy2(work/test_path, work/"tests/Sharpest.Compiler.Tests"/Path(test_path).name)
    if complete_gate:
        V.command(folder, ["pwsh", "-NoProfile", "-File", work/"eng/verify.ps1"], "candidate-full-gate.log")
        V.save(folder/"full-gate-report.json", full_gate(folder))
    else:
        V.command(folder, ["dotnet", "restore", work/"Sharpest.sln", "--locked-mode"], "candidate-restore.log")
        V.command(folder, ["dotnet", "test", work/"Sharpest.sln", "-c", "Release", "--no-restore",
            "--filter", "FullyQualifiedName~List|FullyQualifiedName~IntoArray|FullyQualifiedName~Iteration|FullyQualifiedName~ZeroSized",
            "--logger", "trx;LogFileName=cold-growth.trx", "--results-directory", folder/"tests"], "candidate-tests.log")
    V.command(folder, ["dotnet", "build", ROOT/"src/Sharpest.Cli", "-c", "Release", "--no-restore"], "parent-build.log")
    shutil.copytree(ROOT/"src/Sharpest.Cli/bin/Release/net10.0", folder/"parent-cli")
    clis = {"parent": folder/"parent-cli/sharpest.dll",
            "candidate": work/"src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll"}
    compilers = {side: V.sha(cli.parent/"Sharpest.Compiler.dll") for side, cli in clis.items()}
    host = folder/"host"
    host.mkdir()
    for source, target in [("eng/candidates/SequenceLengthRangeValuesHost.cs", "Program.cs"),
                           ("eng/candidates/SequenceLengthRangeValuesHeap.cs", "ValuesHeap.cs"),
                           ("benchmarks/retained-objects/host/HeapObservation.cs", "HeapObservation.cs")]:
        shutil.copy2(work/source, host/target)
    (host/"Host.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
        '<TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>'
        '<RuntimeFrameworkVersion>10.0.10</RuntimeFrameworkVersion><RollForward>Disable</RollForward></PropertyGroup></Project>', encoding="utf-8")
    V.command(folder, ["dotnet", "build", host/"Host.csproj", "-c", "Release"], "host-build.log")
    host_dll = host/"bin/Release/net10.0/Host.dll"
    V.command(folder, ["dotnet", host_dll, "self-test"], "host-self-test.json")
    generated = folder/"generated"
    generated.mkdir()
    for kind in V.NAMES:
        (generated/(kind+".sp")).write_text(V.sharpest_source((work/f"benchmarks/{kind}/Kernels.sp").read_text(encoding="utf-8-sig"), kind), encoding="utf-8")
        V.save(folder/(kind+"-cases.json"), V.matrix(kind))
    (generated/"reference.rs").write_text("\n".join(f"mod {'lists' if k == 'lists' else 'arrays'} {{\n"+
        V.rust_source((work/f"benchmarks/{k}/main.rs").read_text(encoding="utf-8-sig"), k)+"\n}" for k in V.NAMES), encoding="utf-8")
    env = dict(SHARPEST_TARGET_CPU="x86-64", SHARPEST_TARGET_FEATURES="+cx16,+sse,+sse2,+sse3,+sahf")
    tool = dumpbin()
    for level in [0, 2]:
        for side, cli in clis.items():
            for kind in V.NAMES:
                args = ["dotnet", "exec", "--fx-version", "10.0.10", cli, "build-library", generated/(kind+".sp"),
                    "--profile", "dev" if level == 0 else "release", "-o", folder/f"{side}-{kind}-o{level}.dll"]
                ns = "Sharpest.Lists" if kind == "lists" else "Sharpest.IntoArray"
                for name in V.NAMES[kind]:
                    args += ["--export", name+"="+ns+".Kernels."+name.title()]
                V.command(folder, args, f"{side}-{kind}-o{level}-build.log", env)
        V.command(folder, ["rustc", generated/"reference.rs", "--edition=2024", "--crate-type=cdylib", "--crate-name", f"rust_o{level}",
            "-C", f"opt-level={level}", "-C", "panic=abort", "-C", "codegen-units=1", "-C", "target-cpu=x86-64",
            "-C", "target-feature=+cmpxchg16b,+sse,+sse2,+sse3", "--emit=link,obj,llvm-ir,asm", "--out-dir", folder], f"rust-o{level}-build.log")
        for side in ["parent", "candidate", "rust"]:
            for kind in V.NAMES:
                library = folder/(f"rust_o{level}.dll" if side == "rust" else f"{side}-{kind}-o{level}.dll")
                for observed in [False, True]:
                    V.command(folder, ["dotnet", host_dll, library, folder/(kind+"-cases.json"), kind]+(["heap"] if observed else []),
                        f"{side}-{kind}-o{level}-{'heap' if observed else 'plain'}.json")
                if level == 2:
                    V.command(folder, [tool, "/nologo", "/disasm", library], f"{side}-{kind}.disasm.log")
                    if side != "rust":
                        V.command(folder, [tool, "/nologo", "/disasm", library.with_suffix(".obj")], f"{side}-{kind}.object-disasm.log")
    V.command(folder, ["rustc", "-vV"], "rust-version.log")
    V.command(folder, ["dotnet", "--info"], "dotnet-info.log")
    V.need(all(V.sha(ROOT/n) == pin for n, pin in production.items()), "Production src/tests unchanged")
    V.need(all(V.sha(cli.parent/"Sharpest.Compiler.dll") == compilers[side] for side, cli in clis.items()), "Actual compilers unchanged")
    V.save(folder/"identity.json", dict(head=subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip(),
        production=production, compilers=compilers, candidate_emitter_sha256=V.sha(emitter), recorded_directory=str(folder),
        growth_variant="split" if split_growth else "location", complete_gate=complete_gate))
    # Reuse the existing complete object-to-image and disassembly-byte verifier.
    for kind in V.NAMES:
        static = folder/("static-"+kind)
        (static/"libraries").mkdir(parents=True)
        for side in ["parent", "candidate"]:
            for suffix in [".obj", ".dll", ".ll"]:
                shutil.copy2(folder/(f"{side}-{kind}-o2"+suffix), static/"libraries"/(side+suffix))
            shutil.copy2(folder/f"{side}-{kind}.object-disasm.log", static/(side+".object-disasm.log"))
    V.save(folder/"manifest.json", {p.relative_to(folder).as_posix(): V.sha(p) for p in sorted(folder.rglob("*")) if p.is_file()})


def verify(folder, pin):
    V.need(V.sha(folder/"manifest.json") == pin, "Pinned study manifest")
    V.need(V.read(folder/"manifest.json") == {p.relative_to(folder).as_posix(): V.sha(p) for p in folder.rglob("*")
        if p.is_file() and p != folder/"manifest.json"}, "Complete archive inventory")
    identity = V.read(folder/"identity.json")
    work = folder/"workspace"
    emitter = "src/Sharpest.Compiler/LlvmEmitter.cs"
    V.need(V.sha(folder/"parent-emitter.cs") == identity["production"][emitter], "Original production emitter")
    variant = identity.get("growth_variant", "location")
    V.need(variant in ["location", "split"], "Known archived growth variant")
    candidate = V.load("archived_list_cold_patch", work/(SPLIT[0] if variant == "split" else OWN[0]))
    V.need((work/emitter).read_bytes() == candidate.patch((folder/"parent-emitter.cs").read_bytes())
        and V.sha(work/emitter) == identity["candidate_emitter_sha256"], "Only the independent Add-growth patch")
    V.need(all(V.sha(work/n) == digest for n, digest in identity["production"].items() if n != emitter), "All other production src/tests unchanged")
    for side, compiler in [("parent", folder/"parent-cli/Sharpest.Compiler.dll"),
                           ("candidate", work/"src/Sharpest.Cli/bin/Release/net10.0/Sharpest.Compiler.dll")]:
        V.need(V.sha(compiler) == identity["compilers"][side], "Archived actual compiler")
    counts = dict(calls=0, success=0, short=0, fields=0)
    summaries = []
    calibration = dict(Allocations=1, Frees=1, Reallocations=1, TotalRequestedBytes=17, TotalResizeRequestedBytes=31,
        PeakLiveRequestedBytes=31, PeakLiveBlocks=1, RemainingBlocks=0, RemainingRequestedBytes=0, AllocationHistogram={"17/0": 1})
    for level in [0, 2]:
        for side in ["parent", "candidate", "rust"]:
            for kind in V.NAMES:
                V.need(V.read(folder/(kind+"-cases.json")) == V.matrix(kind), "Exact complete input corpus")
                library = folder/(f"rust_o{level}.dll" if side == "rust" else f"{side}-{kind}-o{level}.dll")
                image = I.PE(library)
                plain, heap = [V.read(folder/f"{side}-{kind}-o{level}-{mode}.json") for mode in ["plain", "heap"]]
                for report, observed in [(plain, False), (heap, True)]:
                    V.need(report["Success"] is True and report["Observed"] is observed and report["Runtime"] == "10.0.10"
                        and report["PrimaryBaseline"] == "Rust" and report["LibrarySha256"] == V.sha(library)
                        and report["Path"].lower() == str(Path(identity["recorded_directory"])/library.name).lower(),
                        "Actual runtime, mode and loaded library identity")
                    V.need(report["Exports"] == {name: report["Base"]+image.export(name) for name in V.NAMES[kind]}, "Actual export RVAs")
                V.need(plain["Calibration"] is None, "Unobserved control")
                slots = {name: heap["Base"]+rva for name, rva in H.import_slots(image).items()}
                H.check(heap["Calibration"], calibration, "iat-alloc-resize-free", 17, 31, 0, slots)
                expected = [(ci, case, cap) for ci, case in enumerate(V.matrix(kind)) for cap in V.capacities(len(V.payload(case["Name"], case["Count"], case["Seed"])))]
                V.need(len(plain["Rows"]) == len(heap["Rows"]) == len(expected), "Complete call inventory")
                resources = []
                for (ci, case, cap), a, b in zip(expected, plain["Rows"], heap["Rows"]):
                    values = V.payload(case["Name"], case["Count"], case["Seed"])
                    enough = cap >= len(values)
                    buffer = [0x5A5A5A5A]*(cap+8)
                    if enough:
                        buffer[4:4+len(values)] = values
                    result = V.checksum(case["Name"], values) if enough else -1
                    for row in [a, b]:
                        V.need([row[k] for k in ["Case", "Name", "Count", "Seed", "Capacity", "Actual", "Buffer"]]
                            == [ci, case["Name"], case["Count"], case["Seed"], cap, result, buffer], "Every complete value, capacity, checksum and guard")
                    V.need(a["Heap"] is None, "Plain call has no heap frame")
                    model = H.H.resource_model(case["Name"], case["Count"], case["Seed"], side == "rust")
                    resources.append(H.check(b["Heap"], model, case["Name"], case["Count"], case["Seed"], result, slots, heap["Calibration"]["Before"]))
                    counts["calls"] += 1
                    counts["success" if enough else "short"] += 1
                    counts["fields"] += len(values)-1 if enough else 0
                summaries.append(dict(level=level, side=side, kind=kind, **H.summarize(resources)))
    static = {kind: {side: I.sharpest(folder/("static-"+kind), side) for side in ["parent", "candidate"]} for kind in V.NAMES}
    # Check actual Rust DLL instructions byte-for-byte over each exported unwind interval.
    rust = {}
    image = I.PE(folder/"rust_o2.dll")
    base = struct.unpack_from("<Q", image.data, image.optional+24)[0]
    for kind in V.NAMES:
        instructions = I.D.disassembly((folder/f"rust-{kind}.disasm.log").read_text(encoding="utf-8-sig"))
        for name in V.NAMES[kind]:
            rva, code = image.function(image.export(name))
            cursor = 0
            rows = [r for r in instructions if base+rva <= r["address"] < base+rva+len(code)]
            for row in rows:
                V.need(row["address"] == base+rva+cursor and row["code"] == code[cursor:cursor+len(row["code"])], "Actual Rust instruction bytes")
                cursor += len(row["code"])
            V.need(cursor == len(code), "Complete actual Rust export disassembly")
            rust[name] = dict(rva=rva, bytes=len(code), records=len(rows))
    result = dict(primary="Rust", production_change=False, adopted=False, timed=False, plain=counts, observed=counts,
        resources=summaries, static=static, rust=rust,
        scope="Complete values and calibrated target-module heap requests at O0/O2; static O2 code is not runtime or whole-process memory acceptance.")
    if variant == "split":
        result["growth_variant"] = variant
    if identity.get("complete_gate", False):
        gate = full_gate(folder)
        V.need(gate == V.read(folder/"full-gate-report.json"), "Exact complete language gate replay")
        result["full_gate"] = gate
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["prepare", "verify"])
    parser.add_argument("folder", type=Path)
    parser.add_argument("--manifest-sha256")
    parser.add_argument("--split-growth", action="store_true", help="Prepare the independent data/capacity return candidate")
    parser.add_argument("--full-gate", action="store_true", help="Run the unmodified complete language/example gate in the new workspace")
    args = parser.parse_args()
    if args.mode == "prepare":
        prepare(args.folder.resolve(), args.split_growth, args.full_gate)
    else:
        V.need(args.manifest_sha256, "Explicit manifest required")
        print(json.dumps(verify(args.folder.resolve(), args.manifest_sha256), ensure_ascii=False, indent=2))
