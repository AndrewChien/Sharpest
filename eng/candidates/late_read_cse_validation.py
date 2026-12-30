"""Validate the isolated late CSE candidate; replay requires its restored archive.

prepare builds a fresh snapshot and runs the unmodified complete gate. probes
can also consume an existing gate snapshot. freeze seals only a completed study;
verify reads the pinned archive without launching tools or loading native code.
"""
import argparse
import json
import os
from pathlib import Path
import shutil
import struct
import subprocess
import sys

sys.dont_write_bytecode = True
import sequence_length_range_values as V
import sequence_length_range_values_heap as H
import inspect_sequence_length_range as I
import list_add_cold_growth as C
import sequence_length_range_modules as M

ROOT = Path(__file__).resolve().parents[2]
NATIVE = "src/Sharpest.Compiler/NativeLlvm.cs"
APPEND_TEST = "tests/Sharpest.Compiler.Tests/DynamicAppendLoopTests.cs"
TEST = "eng/candidates/LateReadCseCandidateTests.cs"
DRIVER = "eng/candidates/late_read_cse_validation.py"
TOOLS = [DRIVER, "eng/candidates/late-read-cse.py", "eng/candidates/late_read_cse_modules.py", "eng/candidates/LateReadCseModuleHost.cs",
         "eng/candidates/test_late_read_cse_validation.py", "benchmarks/csv-row-scan/recheck.py", "eng/analyze-csv-scan.py"]
ENV = dict(SHARPEST_TARGET_CPU="x86-64", SHARPEST_TARGET_FEATURES="+cx16,+sse,+sse2,+sse3,+sahf")
TASKS = {"lists": (["benchmarks/lists/Kernels.sp"], ["prefix=Sharpest.Lists.Kernels.Prefix", "grow=Sharpest.Lists.Kernels.Grow"]), **M.TASKS}


def gate(folder):
    V.need(sys.platform == "win32" and not folder.exists(), "New Windows study directory")
    V.need(not any(os.environ.get(k) for k in [*ENV, "SHARPEST_LLVM_PASSES"]), "No external codegen overrides")
    folder.mkdir(parents=True)
    names = subprocess.check_output(["git", "ls-files", "-z"], cwd=ROOT).decode("utf-8").rstrip("\0").split("\0")
    work = folder/"workspace"
    for name in dict.fromkeys(names+TOOLS):
        target = work/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT/name, target)
    production = {n: V.sha(ROOT/n) for n in names if n.startswith(("src/", "tests/"))}
    native = work/NATIVE
    shutil.copy2(native, folder/"parent-native-llvm.cs")
    patch = V.load("late_cse_patch", work/"eng/candidates/late-read-cse.py")
    native.write_bytes(patch.patch(native.read_bytes()))
    shutil.copy2(work/APPEND_TEST, folder/"parent-append-test.cs")
    (work/APPEND_TEST).write_bytes(patch.patch_append_test((work/APPEND_TEST).read_bytes()))
    shutil.copy2(work/TEST, work/"tests/Sharpest.Compiler.Tests"/Path(TEST).name)
    V.save(folder/"source-identity.json", dict(head=subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip(),
        production=production, recorded_directory=str(folder)))
    V.command(folder, ["dotnet", "restore", work/"Sharpest.sln", "--locked-mode"], "precheck-restore.log")
    V.command(folder, ["dotnet", "test", work/"Sharpest.sln", "-c", "Release", "--no-restore", "--filter",
        "FullyQualifiedName~DynamicAppendLoopTests|FullyQualifiedName~LateReadCseCandidateTests",
        "--logger", "trx;LogFileName=precheck.trx", "--results-directory", folder/"precheck"], "precheck.log")
    V.command(folder, ["pwsh", "-NoProfile", "-File", work/"eng/verify.ps1"], "candidate-full-gate.log")
    V.save(folder/"full-gate-report.json", C.full_gate(folder))


def probes(folder):
    work = folder/"workspace"
    out = folder/"probes"
    V.need(not out.exists() and (folder/"source-identity.json").is_file(), "Existing isolated snapshot, new probes")
    V.need(not any(os.environ.get(k) for k in [*ENV, "SHARPEST_LLVM_PASSES"]), "No external codegen overrides")
    out.mkdir()
    V.command(out, ["dotnet", "build", ROOT/"src/Sharpest.Cli", "-c", "Release", "-p:RestoreLockedMode=true"], "parent-build.log")
    shutil.copytree(ROOT/"src/Sharpest.Cli/bin/Release/net10.0", out/"parent-cli")
    clis = {"parent": out/"parent-cli/sharpest.dll", "candidate": work/"src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll"}
    compilers = {s: V.sha(p.parent/"Sharpest.Compiler.dll") for s, p in clis.items()}
    host = out/"host"
    host.mkdir()
    for source, target in [("eng/candidates/SequenceLengthRangeValuesHost.cs", "Program.cs"),
                           ("eng/candidates/SequenceLengthRangeValuesHeap.cs", "ValuesHeap.cs"),
                           ("benchmarks/retained-objects/host/HeapObservation.cs", "HeapObservation.cs")]:
        shutil.copy2(work/source, host/target)
    (host/"Host.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
        '<TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>'
        '<RuntimeFrameworkVersion>10.0.10</RuntimeFrameworkVersion><RollForward>Disable</RollForward></PropertyGroup></Project>', encoding="utf-8")
    V.command(out, ["dotnet", "build", host/"Host.csproj", "-c", "Release"], "host-build.log")
    host_dll = host/"bin/Release/net10.0/Host.dll"
    V.command(out, ["dotnet", host_dll, "self-test"], "host-self-test.json")
    generated = out/"generated"
    generated.mkdir()
    for kind in V.NAMES:
        (generated/(kind+".sp")).write_text(V.sharpest_source((work/f"benchmarks/{kind}/Kernels.sp").read_text(encoding="utf-8-sig"), kind), encoding="utf-8")
        V.save(out/(kind+"-cases.json"), V.matrix(kind))
    (generated/"reference.rs").write_text("\n".join(f"mod {'lists' if k == 'lists' else 'arrays'} {{\n"+
        V.rust_source((work/f"benchmarks/{k}/main.rs").read_text(encoding="utf-8-sig"), k)+"\n}" for k in V.NAMES), encoding="utf-8")
    tool = C.dumpbin()
    for level in [0, 2]:
        profile = "dev" if level == 0 else "release"
        for side, cli in clis.items():
            for kind in V.NAMES:
                args = ["dotnet", "exec", "--fx-version", "10.0.10", cli, "build-library", generated/(kind+".sp"), "--profile", profile,
                        "-o", out/f"{side}-{kind}-o{level}.dll"]
                ns = "Sharpest.Lists" if kind == "lists" else "Sharpest.IntoArray"
                for name in V.NAMES[kind]:
                    args += ["--export", name+"="+ns+".Kernels."+name.title()]
                V.command(out, args, f"{side}-{kind}-o{level}-build.log", ENV)
        V.command(out, ["rustc", generated/"reference.rs", "--edition=2024", "--crate-type=cdylib", "--crate-name", f"rust_o{level}",
            "-C", f"opt-level={level}", "-C", "panic=abort", "-C", "codegen-units=1", "-C", "target-cpu=x86-64",
            "-C", "target-feature=+cmpxchg16b,+sse,+sse2,+sse3", "--emit=link,obj,llvm-ir,asm", "--out-dir", out], f"rust-o{level}-build.log")
        for side in ["parent", "candidate", "rust"]:
            for kind in V.NAMES:
                library = out/(f"rust_o{level}.dll" if side == "rust" else f"{side}-{kind}-o{level}.dll")
                for observed in [False, True]:
                    V.command(out, ["dotnet", host_dll, library, out/(kind+"-cases.json"), kind]+(["heap"] if observed else []),
                        f"{side}-{kind}-o{level}-{'heap' if observed else 'plain'}.json")
                if level == 2:
                    V.command(out, [tool, "/nologo", "/disasm", library], f"{side}-{kind}.disasm.log")
                    if side != "rust":
                        V.command(out, [tool, "/nologo", "/disasm", library.with_suffix(".obj")], f"{side}-{kind}.object-disasm.log")
    for kind in V.NAMES:
        static = out/("static-"+kind)
        (static/"libraries").mkdir(parents=True)
        for side in clis:
            for suffix in [".obj", ".dll", ".ll"]:
                shutil.copy2(out/(f"{side}-{kind}-o2"+suffix), static/"libraries"/(side+suffix))
            shutil.copy2(out/f"{side}-{kind}.object-disasm.log", static/(side+".object-disasm.log"))
    module_sources = {name: {file: V.sha(work/file) for file in files} for name, (files, _) in TASKS.items()}
    for name, (files, exports) in TASKS.items():
        for profile in ["dev", "release"]:
            native = out/"modules"/name/profile
            native.mkdir(parents=True)
            for side, cli in clis.items():
                args = ["dotnet", "exec", "--fx-version", "10.0.10", cli, "build-library", *[work/f for f in files], "--profile", profile,
                        "-o", native/(side+".dll")]
                for export in exports:
                    args += ["--export", export]
                log = f"module-{name}-{profile}-{side}.log"
                V.command(out, args, log, ENV)
                V.need(V.read(out/(log+".command.json"))["command"] == list(map(str, args)), "Actual exact module build command")
    V.command(out, ["rustc", "-vV"], "rust-version.log")
    V.command(out, ["dotnet", "--info"], "dotnet-info.log")
    V.need(all(V.sha(cli.parent/"Sharpest.Compiler.dll") == compilers[side] for side, cli in clis.items()), "Actual compilers unchanged")
    V.save(out/"identity.json", dict(compilers=compilers, module_sources=module_sources, recorded_directory=str(out)))
    ordinary(folder)


def ordinary(folder):
    """Observe the exact ordinary Sharpest DLLs, separately from output probes."""
    out = folder/"ordinary"
    out.mkdir()
    work = folder/"workspace"
    for kind in V.NAMES:
        built = out/kind
        libraries = built/"libraries"
        libraries.mkdir(parents=True)
        source = built/"main.rs"
        shutil.copy2(work/f"benchmarks/{kind}/main.rs", source)
        for side in ["parent", "candidate"]:
            for suffix in [".dll", ".obj", ".ll"]:
                shutil.copy2(folder/"probes/modules"/kind/"release"/(side+suffix), libraries/(side+suffix))
        V.command(built, ["rustc", source, "--edition=2024", "--crate-type=cdylib", "--crate-name=rust", "-C", "opt-level=2",
            "-C", "panic=abort", "-C", "codegen-units=1", "-C", "target-cpu=x86-64", "-C",
            "target-feature=+cmpxchg16b,+sse,+sse2,+sse3", "--emit=link,obj,llvm-ir,asm", "--out-dir", libraries], "rust-build.log")
        V.command(built, [C.dumpbin(), "/nologo", "/disasm", libraries/"rust.dll"], "rust.disasm.log")
        V.save(built/"actual.json", dict(libraries={side: {suffix: V.sha(libraries/(side+suffix))
            for suffix in ([".dll", ".o", ".ll"] if side == "rust" else [".dll", ".obj", ".ll"])} for side in ["parent", "candidate", "rust"]}))
        H.H.prepare(built, out/(kind+"-heap"), kind)


def values(out, identity):
    counts = dict(calls=0, success=0, short=0, fields=0)
    summaries = []
    calibration = dict(Allocations=1, Frees=1, Reallocations=1, TotalRequestedBytes=17, TotalResizeRequestedBytes=31,
        PeakLiveRequestedBytes=31, PeakLiveBlocks=1, RemainingBlocks=0, RemainingRequestedBytes=0, AllocationHistogram={"17/0": 1})
    paired = {}
    for level in [0, 2]:
        for side in ["parent", "candidate", "rust"]:
            for kind in V.NAMES:
                V.need(V.read(out/(kind+"-cases.json")) == V.matrix(kind), "Exact complete input corpus")
                library = out/(f"rust_o{level}.dll" if side == "rust" else f"{side}-{kind}-o{level}.dll")
                image = I.PE(library)
                plain, heap = [V.read(out/f"{side}-{kind}-o{level}-{mode}.json") for mode in ["plain", "heap"]]
                for report, observed in [(plain, False), (heap, True)]:
                    V.need(report["Success"] is True and report["Observed"] is observed and report["Runtime"] == "10.0.10"
                        and report["PrimaryBaseline"] == "Rust" and report["LibrarySha256"] == V.sha(library)
                        and report["Path"].lower() == str(Path(identity["recorded_directory"])/library.name).lower(), "Actual runtime, observation and image")
                    V.need(report["Exports"] == {n: report["Base"]+image.export(n) for n in V.NAMES[kind]}, "Actual export RVAs")
                V.need(plain["Calibration"] is None, "Unobserved control")
                slots = {n: heap["Base"]+rva for n, rva in H.import_slots(image).items()}
                H.check(heap["Calibration"], calibration, "iat-alloc-resize-free", 17, 31, 0, slots)
                expected = [(ci, case, cap) for ci, case in enumerate(V.matrix(kind)) for cap in V.capacities(len(V.payload(case["Name"], case["Count"], case["Seed"])))]
                V.need(len(plain["Rows"]) == len(heap["Rows"]) == len(expected), "Complete call inventory")
                resources, models = [], []
                for (ci, case, cap), a, b in zip(expected, plain["Rows"], heap["Rows"]):
                    payload = V.payload(case["Name"], case["Count"], case["Seed"])
                    enough = cap >= len(payload)
                    buffer = [0x5A5A5A5A]*(cap+8)
                    if enough:
                        buffer[4:4+len(payload)] = payload
                    result = V.checksum(case["Name"], payload) if enough else -1
                    for row in [a, b]:
                        V.need([row[k] for k in ["Case", "Name", "Count", "Seed", "Capacity", "Actual", "Buffer"]]
                            == [ci, case["Name"], case["Count"], case["Seed"], cap, result, buffer], "Every complete field, checksum, guard and capacity")
                    V.need(a["Heap"] is None, "Plain call has no heap frame")
                    model = H.H.resource_model(case["Name"], case["Count"], case["Seed"], side == "rust")
                    actual = H.check(b["Heap"], model, case["Name"], case["Count"], case["Seed"], result, slots, heap["Calibration"]["Before"])
                    resources.append(actual)
                    models.append({k: actual[k] for k in model})
                    counts["calls"] += 1
                    counts["success" if enough else "short"] += 1
                    counts["fields"] += len(payload)-1 if enough else 0
                if side == "parent":
                    paired[level, kind] = models
                elif side == "candidate":
                    V.need(models == paired[level, kind], "Parent/candidate every complete request model identical")
                summaries.append(dict(level=level, side=side, kind=kind, **H.summarize(resources)))
    return dict(plain=counts, observed=counts, resources=summaries, calibration_processes=12, calibration_operations=36)


def verify(folder, pin):
    V.need(V.sha(folder/"manifest.json") == pin, "Explicit pinned manifest")
    V.need(V.read(folder/"manifest.json") == inventory(folder), "Complete archive inventory")
    return verify_contents(folder)


def verify_contents(folder):
    source = V.read(folder/"source-identity.json")
    work = folder/"workspace"
    V.need(V.sha(folder/"parent-native-llvm.cs") == source["production"][NATIVE], "Original production pipeline")
    patch = V.load("archived_late_cse_patch", work/"eng/candidates/late-read-cse.py")
    V.need((work/NATIVE).read_bytes() == patch.patch((folder/"parent-native-llvm.cs").read_bytes()), "Only isolated late CSE pipeline change")
    V.need(all(V.sha(work/n) == digest for n, digest in source["production"].items() if n not in [NATIVE, APPEND_TEST]), "All other production inputs unchanged")
    V.need((work/APPEND_TEST).read_bytes() == patch.patch_append_test((folder/"parent-append-test.cs").read_bytes())
        and V.sha(folder/"parent-append-test.cs") == source["production"][APPEND_TEST], "Only the explicit append isolation baseline adaptation")
    V.need((work/"tests/Sharpest.Compiler.Tests"/Path(TEST).name).read_bytes() == (work/TEST).read_bytes(), "Exact added candidate tests")
    out = folder/"probes"
    identity = V.read(out/"identity.json")
    recorded = Path(source["recorded_directory"])
    for source_name, target in [("eng/candidates/SequenceLengthRangeValuesHost.cs", "Program.cs"),
                                ("eng/candidates/SequenceLengthRangeValuesHeap.cs", "ValuesHeap.cs"),
                                ("benchmarks/retained-objects/host/HeapObservation.cs", "HeapObservation.cs")]:
        V.need((work/source_name).read_bytes() == (out/"host"/target).read_bytes(), "Actual complete-value host source")
    for name, (files, exports) in TASKS.items():
        V.need(identity["module_sources"][name] == {file: V.sha(work/file) for file in files}, "Exact module source identity")
        for profile in ["dev", "release"]:
            for side, cli_name in [("parent", str(recorded/"probes/parent-cli/sharpest.dll")),
                                   ("candidate", str(recorded/"workspace/src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll"))]:
                library = recorded/"probes/modules"/name/profile/(side+".dll")
                args = ["dotnet", "exec", "--fx-version", "10.0.10", cli_name, "build-library", *[str(recorded/"workspace"/file) for file in files],
                    "--profile", profile, "-o", str(library)]
                for export in exports:
                    args += ["--export", export]
                command = V.read(out/f"module-{name}-{profile}-{side}.log.command.json")
                V.need(command["command"] == args and command["exit_code"] == 0 and command["overrides"] == ENV, "Actual exact module invocation and target")
    for kind in V.NAMES:
        V.need((out/"generated"/(kind+".sp")).read_text(encoding="utf-8") == V.sharpest_source(
            (work/f"benchmarks/{kind}/Kernels.sp").read_text(encoding="utf-8-sig"), kind), "Exact complete-value probe source")
        for level in [0, 2]:
            for side, cli in [("parent", recorded/"probes/parent-cli/sharpest.dll"),
                              ("candidate", recorded/"workspace/src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll")]:
                args = ["dotnet", "exec", "--fx-version", "10.0.10", cli, "build-library", recorded/"probes/generated"/(kind+".sp"),
                    "--profile", "dev" if level == 0 else "release", "-o", recorded/"probes"/f"{side}-{kind}-o{level}.dll"]
                ns = "Sharpest.Lists" if kind == "lists" else "Sharpest.IntoArray"
                for name in V.NAMES[kind]:
                    args += ["--export", name+"="+ns+".Kernels."+name.title()]
                command = V.read(out/f"{side}-{kind}-o{level}-build.log.command.json")
                V.need(command["command"] == list(map(str, args)) and command["exit_code"] == 0
                    and command["overrides"] == ENV, "Actual complete-value compiler invocation")
            V.need((out/f"parent-{kind}-o{level}.ll").read_bytes() == (out/f"candidate-{kind}-o{level}.ll").read_bytes(), "Identical unoptimized probe IR")
            if level == 0:
                V.need(all((out/(f"parent-{kind}-o0"+s)).read_bytes() == (out/(f"candidate-{kind}-o0"+s)).read_bytes()
                    for s in [".codegen.ll", ".obj"]) and M.text(out/f"parent-{kind}-o0.dll") == M.text(out/f"candidate-{kind}-o0.dll"), "Unchanged O0 probe code")
    V.need((out/"generated/reference.rs").read_text(encoding="utf-8") == "\n".join(f"mod {'lists' if k == 'lists' else 'arrays'} {{\n"+
        V.rust_source((work/f"benchmarks/{k}/main.rs").read_text(encoding="utf-8-sig"), k)+"\n}" for k in V.NAMES), "Exact Rust complete-value reference")
    for level in [0, 2]:
        args = ["rustc", recorded/"probes/generated/reference.rs", "--edition=2024", "--crate-type=cdylib", "--crate-name", f"rust_o{level}",
            "-C", f"opt-level={level}", "-C", "panic=abort", "-C", "codegen-units=1", "-C", "target-cpu=x86-64",
            "-C", "target-feature=+cmpxchg16b,+sse,+sse2,+sse3", "--emit=link,obj,llvm-ir,asm", "--out-dir", recorded/"probes"]
        command = V.read(out/f"rust-o{level}-build.log.command.json")
        V.need(command["command"] == list(map(str, args)) and command["exit_code"] == 0, "Actual Rust complete-value invocation")
    for side, compiler in [("parent", out/"parent-cli/Sharpest.Compiler.dll"), ("candidate", work/"src/Sharpest.Cli/bin/Release/net10.0/Sharpest.Compiler.dll")]:
        V.need(V.sha(compiler) == identity["compilers"][side], "Actual compiled assembly")
    full = C.full_gate(folder)
    V.need(full == V.read(folder/"full-gate-report.json"), "Complete gate replay")
    V.need(full["compiler_assemblies"]["Sharpest.Compiler.dll"] == identity["compilers"]["candidate"], "Same candidate for tests, examples and probes")
    result = values(out, identity)
    result["static"] = {kind: {side: I.sharpest(out/("static-"+kind), side) for side in ["parent", "candidate"]} for kind in V.NAMES}
    rust = {}
    image = I.PE(out/"rust_o2.dll")
    base = struct.unpack_from("<Q", image.data, image.optional+24)[0]
    for kind in V.NAMES:
        instructions = I.D.disassembly((out/f"rust-{kind}.disasm.log").read_text(encoding="utf-8-sig"))
        for name in V.NAMES[kind]:
            rva, code = image.function(image.export(name))
            cursor = 0
            rows = [r for r in instructions if base+rva <= r["address"] < base+rva+len(code)]
            for row in rows:
                V.need(row["address"] == base+rva+cursor and row["code"] == code[cursor:cursor+len(row["code"])], "Actual Rust instruction bytes")
                cursor += len(row["code"])
            V.need(cursor == len(code), "Complete actual Rust export disassembly")
            rust[name] = dict(rva=rva, bytes=len(code), records=len(rows))
    result["rust"] = rust
    result["ordinary_resources"] = {}
    result["ordinary_rust_code"] = {}
    for kind in V.NAMES:
        ordinary = folder/"ordinary"/kind
        observed = folder/"ordinary"/(kind+"-heap")
        for name in ["eng/candidates/SequenceLengthRangeHeapHost.cs", "benchmarks/retained-objects/host/HeapObservation.cs",
                     "benchmarks/lists/Probe.cs", "benchmarks/into-array/Probe.cs"]:
            V.need((work/name).read_bytes() == (observed/"source"/name).read_bytes() ==
                (observed/"host"/(Path(name).parent.name+"-"+Path(name).name)).read_bytes(), "Actual ordinary ABI heap host source")
        V.need((ordinary/"main.rs").read_bytes() == (work/f"benchmarks/{kind}/main.rs").read_bytes(), "Original Rust ordinary ABI source")
        args = ["rustc", recorded/"ordinary"/kind/"main.rs", "--edition=2024", "--crate-type=cdylib", "--crate-name=rust", "-C", "opt-level=2",
            "-C", "panic=abort", "-C", "codegen-units=1", "-C", "target-cpu=x86-64", "-C",
            "target-feature=+cmpxchg16b,+sse,+sse2,+sse3", "--emit=link,obj,llvm-ir,asm", "--out-dir", recorded/"ordinary"/kind/"libraries"]
        command = V.read(ordinary/"rust-build.log.command.json")
        V.need(command["command"] == list(map(str, args)) and command["exit_code"] == 0, "Actual Rust ordinary ABI invocation")
        V.need(V.sha(ordinary/"libraries/rust.dll") == V.sha(folder/"ordinary"/(kind+"-heap")/"libraries/rust-o2.dll"),
            "Same actual ordinary Rust reference and observed DLL")
        for side in ["parent", "candidate"]:
            V.need(V.sha(out/"modules"/kind/"release"/(side+".dll")) == V.sha(ordinary/"libraries"/(side+".dll")) ==
                V.sha(folder/"ordinary"/(kind+"-heap")/"libraries"/(side+"-o2.dll")), "Same exact ordinary Sharpest module and heap-observed DLL")
        result["ordinary_resources"][kind] = H.H.verify(folder/"ordinary"/(kind+"-heap"))
        result["ordinary_rust_code"][kind] = I.rust(ordinary)
    modules = []
    for name in TASKS:
        for profile in ["dev", "release"]:
            native = out/"modules"/name/profile
            V.need((native/"parent.ll").read_bytes() == (native/"candidate.ll").read_bytes(), "Identical unoptimized module IR")
            same = {s: (native/("parent"+s)).read_bytes() == (native/("candidate"+s)).read_bytes() for s in [".codegen.ll", ".obj"]}
            same_text = M.text(native/"parent.dll") == M.text(native/"candidate.dll")
            if profile == "dev":
                V.need(all(same.values()) and same_text, "Unchanged O0 module code")
            modules.append(dict(task=name, profile=profile, identical=same, linked_text_identical=same_text,
                text_bytes={s: len(M.text(native/(s+".dll"))) for s in ["parent", "candidate"]}))
    result.update(primary="Rust", adopted=False, timed=False, production_change=False, full_gate=full, modules=modules,
        scope="Complete O0/O2 sequence values and target-module heap requests; actual module compilation and complete language gate. "
        "Heap requests exclude CLR, allocator overhead, stack and whole-process memory. No performance, GC or build-speed acceptance.")
    runtime = V.load("late_cse_actual_modules", work/"eng/candidates/late_read_cse_modules.py")
    result["runtime_modules"] = runtime.verify(folder)
    return result


def inventory(folder):
    return {p.relative_to(folder).as_posix(): V.sha(p) for p in sorted(folder.rglob("*")) if p.is_file() and p != folder/"manifest.json"}


def freeze(folder):
    V.need(not (folder/"manifest.json").exists(), "Never rewrite a sealed study")
    C.full_gate(folder)
    source = V.read(folder/"source-identity.json")
    V.need(all(V.sha(ROOT/n) == digest for n, digest in source["production"].items()), "Production src/tests unchanged")
    for name in TOOLS:
        shutil.copy2(ROOT/name, folder/"workspace"/name)
    report = verify_contents(folder)
    V.save(folder/"manifest.json", inventory(folder))
    pin = V.sha(folder/"manifest.json")
    return pin, report


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["prepare", "probes", "freeze", "verify"])
    parser.add_argument("folder", type=Path)
    parser.add_argument("--manifest-sha256")
    args = parser.parse_args()
    folder = args.folder.resolve()
    if args.mode == "prepare":
        gate(folder)
        probes(folder)
        V.load("late_cse_prepare_modules", ROOT/"eng/candidates/late_read_cse_modules.py").prepare(folder)
        pin, report = freeze(folder)
        print(json.dumps(dict(manifest_sha256=pin, report=report), ensure_ascii=False, indent=2))
    elif args.mode == "probes":
        probes(folder)
    elif args.mode == "freeze":
        pin, report = freeze(folder)
        print(json.dumps(dict(manifest_sha256=pin, report=report), ensure_ascii=False, indent=2))
    else:
        V.need(args.manifest_sha256, "Explicit manifest required")
        print(json.dumps(verify(folder, args.manifest_sha256), ensure_ascii=False, indent=2))
