"""Run actual late-CSE module libraries against upstream and Rust references.

No timing is performed. verify only reads a restored, externally pinned study.
"""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import struct
import sys

sys.dont_write_bytecode = True
import sequence_length_range_values as V
import inspect_sequence_length_range as I
import sequence_length_range_modules as M

ROOT = Path(__file__).resolve().parents[2]
HOST_SOURCES = {"eng/candidates/LateReadCseModuleHost.cs": "Program.cs", "benchmarks/fastenshtein/Probe.cs": "Probe.cs",
    "third_party/fastenshtein/StaticLevenshtein.cs": "StaticLevenshtein.cs", "third_party/fastenshtein/Levenshtein.cs": "Levenshtein.cs"}


def prepare(study):
    out = study/"modules-runtime"
    out.mkdir()
    host = out/"host"
    host.mkdir()
    for source, target in HOST_SOURCES.items():
        shutil.copy2(ROOT/source, host/target)
    project = '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>'
    project += '<ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><RuntimeFrameworkVersion>10.0.10</RuntimeFrameworkVersion>'
    project += '<RollForward>Disable</RollForward></PropertyGroup></Project>'
    (host/"Host.csproj").write_text(project, encoding="utf-8")
    V.command(out, ["dotnet", "build", host/"Host.csproj", "-c", "Release"], "host-build.log")
    rust_sources = {"fastenshtein": "benchmarks/fastenshtein/main.rs", "reusable": "benchmarks/fastenshtein/reusable/kernel.rs"}
    for task, source in rust_sources.items():
        for profile, level in [("dev", 0), ("release", 2)]:
            native = out/task/profile
            native.mkdir(parents=True)
            V.command(out, ["rustc", study/"workspace"/source, "--edition=2021", "--crate-type=cdylib", "--crate-name=rust",
                "-C", f"opt-level={level}", "-C", "panic=abort", "-C", "codegen-units=1", "-C", "target-cpu=x86-64",
                "-C", "target-feature=+cmpxchg16b,+sse,+sse2,+sse3", "--emit=link,obj,llvm-ir,asm", "-o", native/"rust.dll"], f"{task}-{profile}-rust-build.log")
            for side in ["parent", "candidate", "rust"]:
                library = native/"rust.dll" if side == "rust" else study/"probes/modules"/task/profile/(side+".dll")
                name = f"{task}-{profile}-{side}"
                V.command(out, ["dotnet", host/"bin/Release/net10.0/Host.dll", "static" if task == "fastenshtein" else "reusable",
                    library, out/(name+".bin")], name+".json")
    utf = out/"utf-host"
    utf.mkdir()
    shutil.copy2(study/"workspace/examples/utf-transcode-buffer/host/Program.cs", utf/"Program.cs")
    (utf/"Host.csproj").write_text(project, encoding="utf-8")
    V.command(out, ["dotnet", "build", utf/"Host.csproj", "-c", "Release"], "utf-host-build.log")
    for profile in ["dev", "release"]:
        for side in ["parent", "candidate"]:
            V.command(out, ["dotnet", utf/"bin/Release/net10.0/Host.dll", study/"probes/modules/utf-buffer"/profile/(side+".dll")],
                f"utf-{profile}-{side}.json")
    csv = V.load("late_cse_csv_prepare", ROOT/"benchmarks/csv-row-scan/recheck.py")
    csv.prepare(study/"probes/parent-cli/sharpest.dll", study/"workspace/src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll", out/"csv")
    V.save(out/"identity.json", dict(recorded_directory=str(study), sources={n: V.sha(ROOT/n) for n in HOST_SOURCES},
        rust_sources={task: V.sha(study/"workspace"/source) for task, source in rust_sources.items()}))


def verify(study):
    out = study/"modules-runtime"
    identity = V.read(out/"identity.json")
    recorded = Path(identity["recorded_directory"])
    for source, digest in identity["sources"].items():
        V.need(V.sha(study/"workspace"/source) == digest and V.sha(out/"host"/HOST_SOURCES[source]) == digest,
            "Actual archived module host source")
    rust_sources = {"fastenshtein": "benchmarks/fastenshtein/main.rs", "reusable": "benchmarks/fastenshtein/reusable/kernel.rs"}
    for task, source in rust_sources.items():
        V.need(V.sha(study/"workspace"/source) == identity["rust_sources"][task], "Actual archived Rust source")
        for profile, level in [("dev", 0), ("release", 2)]:
            native = recorded/"modules-runtime"/task/profile
            args = ["rustc", recorded/"workspace"/source, "--edition=2021", "--crate-type=cdylib", "--crate-name=rust", "-C",
                f"opt-level={level}", "-C", "panic=abort", "-C", "codegen-units=1", "-C", "target-cpu=x86-64", "-C",
                "target-feature=+cmpxchg16b,+sse,+sse2,+sse3", "--emit=link,obj,llvm-ir,asm", "-o", native/"rust.dll"]
            command = V.read(out/f"{task}-{profile}-rust-build.log.command.json")
            V.need(command["command"] == list(map(str, args)) and command["exit_code"] == 0, "Actual exact Rust compiler invocation")
    oracle = V.load("late_cse_module_oracle", study/"workspace/eng/verify-fastenshtein.py")
    expected_static = oracle.expected_records()
    expected_reusable = b"".join(struct.pack("<iii", i, oracle.oracle(a, b), 0) for i, (a, b) in enumerate(oracle.inputs()))
    rows = []
    for task in ["fastenshtein", "reusable"]:
        for profile in ["dev", "release"]:
            for side in ["parent", "candidate", "rust"]:
                relative = Path("modules-runtime")/task/profile/"rust.dll" if side == "rust" else Path("probes/modules")/task/profile/(side+".dll")
                library = study/relative
                name = f"{task}-{profile}-{side}"
                host_kind = "static" if task == "fastenshtein" else "reusable"
                report = V.read(out/(name+".json"))
                command = V.read(out/(name+".json.command.json"))
                expected_command = ["dotnet", str(recorded/"modules-runtime/host/bin/Release/net10.0/Host.dll"), host_kind,
                    str(recorded/relative), str(recorded/"modules-runtime"/(name+".bin"))]
                V.need(command["exit_code"] == 0 and command["command"] == expected_command, "Actual complete module invocation")
                V.need(report["Success"] is True and report["Runtime"] == "10.0.10" and report["Path"] == str(recorded/relative)
                    and report["LibrarySha256"] == V.sha(library), "Actual module, runtime and loaded path")
                export = "distance" if task == "fastenshtein" else "check"
                V.need(report["Export"]-report["Base"] == I.PE(library).export(export), "Actual module export RVA")
                details = report["Report"]
                V.need(details["Inputs"] == 262864 and (out/(name+".bin")).read_bytes() ==
                    (expected_static if task == "fastenshtein" else expected_reusable), "Every result against independent full-matrix DP")
                if task == "fastenshtein":
                    V.need(details["ResultsSHA256"].lower() == hashlib.sha256(expected_static).hexdigest(), "Complete static result identity")
                    guards, aliases = details["Guards"], details["Aliases"]
                    V.need([(r["Length"], r["FirstSide"], r["SecondSide"]) for r in guards] ==
                        [(n, a, b) for n in [0,1,2,3,7,15,16,17,31,32,33,127,256,257,2047,2048] for a in [0,1] for b in [0,1]], "All read-only guard-page calls")
                    for row in guards:
                        n = row["Length"]
                        V.need(row["Result"] == oracle.oracle([(i*257)&65535 for i in range(n)], [(i*257+1)&65535 for i in range(min(n,3))]), "Every guard-page result")
                    V.need([(r["Offset"], r["Length"]) for r in aliases] == [(o, n) for o in [0,1,7,31] for n in [0,1,2,16,65]], "All read-only aliases")
                    for row in aliases:
                        n, offset = row["Length"], row["Offset"]
                        V.need(row["Result"] == oracle.oracle([(i*513)&65535 for i in range(n)], [(i*513)&65535 for i in range(offset,offset+n)]), "Every alias result")
                else:
                    V.need(details["Rounds"] == 3 and details["Rejected"] == 2, "Repeated-query scope and wrong-expectation control")
                rows.append(dict(task=task, profile=profile, side=side, inputs=262864, sha256=V.sha(out/(name+".bin"))))
    for profile in ["dev", "release"]:
        for side in ["parent", "candidate"]:
            V.need(V.read(out/f"utf-{profile}-{side}.json") == dict(Success=True, Runtime="10.0.10", CodeUnits=9, Utf8Bytes=18), "Actual UTF caller-buffer smoke checks")
            command = V.read(out/f"utf-{profile}-{side}.json.command.json")
            V.need(command["exit_code"] == 0 and command["command"] == ["dotnet", str(recorded/"modules-runtime/utf-host/bin/Release/net10.0/Host.dll"),
                str(recorded/"probes/modules/utf-buffer"/profile/(side+".dll"))], "Actual UTF smoke invocation")
    csv = V.load("late_cse_csv_replay", study/"workspace/benchmarks/csv-row-scan/recheck.py")
    csv_identity = V.read(out/"csv/source-identity.json")
    compilers = V.read(study/"probes/identity.json")["compilers"]
    V.need(csv_identity["compiler"] == {"before": compilers["parent"], "after": compilers["candidate"]}, "Same actual CSV compilers")
    V.need(all(V.sha(study/"workspace"/n) == digest for n, digest in csv_identity["sources"].items()), "Same real CSV sources")
    for profile in ["dev", "release"]:
        for side, label in [("parent", "before"), ("candidate", "after")]:
            built = study/"probes/modules/csv"/profile/(side+".dll")
            run = out/"csv"/profile/(label+".dll")
            V.need(built.with_suffix(".obj").read_bytes() == run.with_suffix(".obj").read_bytes()
                and M.text(built) == M.text(run), "CSV runtime and module matrix use identical object and linked code")
    outputs, heap, cases = csv.verify_prepared(out/"csv")
    return dict(primary="Rust", timed=False, adopted=False, fastenshtein=rows, static_guard_calls=384, static_alias_calls=120,
        reusable_rejected_controls=6, utf_smoke_processes=4, csv_results=len(outputs), csv_heap_calls=len(heap), csv_heap_cases=len(cases),
        scope="Actual static distances; reusable wrappers check nine distances per input and export status, not nine external values. "
        "CSV checks complete-task folded returns and module requests. UTF external checks are smoke coverage; full gate has broader strict/guard cases.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["prepare", "verify"])
    parser.add_argument("study", type=Path)
    args = parser.parse_args()
    if args.mode == "prepare":
        prepare(args.study.resolve())
    else:
        print(json.dumps(verify(args.study.resolve()), ensure_ascii=False, indent=2))
