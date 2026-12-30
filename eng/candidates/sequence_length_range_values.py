"""Build lossless sequence probes, or replay their archived outputs without native execution."""
import argparse
import datetime
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
COUNTS = [-2**31, -1, 0, 1, 2, 3, 4, 7, 8, 9, 15, 16, 17, 31, 127, 128, 129, 255, 256, 257, 4095, 4096, 4097]
SEEDS = [-2**31, -65537, -17, -1, 0, 1, 7, 15, 16, 65535, 2**31-1]
NAMES = {"lists": ["prefix", "grow"], "into-array": ["full", "spare", "entries"]}


def need(ok, message):
    if not ok:
        raise ValueError(message)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def save(path, value):
    with path.open("x", encoding="utf-8") as f:
        json.dump(value, f, ensure_ascii=False, indent=2)


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def matrix(kind):
    return [dict(Name=name, Count=count, Seed=seed) for name in NAMES[kind] for count in COUNTS for seed in SEEDS]


def payload(name, count, seed):
    n = max(0, count)
    if name in ["prefix", "spare", "entries"]:
        n = min(n, seed & 15)
    need(name in NAMES["lists"]+NAMES["into-array"], "Known sequence task")
    fields = []
    for i in range(n):
        v = (seed+17*i) & 65535
        fields.extend([v, (v+1) & 65535, (v+2) & 65535] if name in ["grow", "entries"] else [v])
    return [n, *fields]


def checksum(name, values):
    n, *fields = values
    if name in ["grow", "entries"]:
        total = sum(fields[i]+3*fields[i+1]+fields[i+2] for i in range(0, len(fields), 3))
    else:
        total = sum((i+1)*v for i, v in enumerate(fields))
    return (512*total+83+n) & 65535


def capacities(length):
    return list(dict.fromkeys([0, length-1, length, length+5]))


def replace(source, before, after, count=1):
    need(source.count(before) == count, "Exact source anchor: "+before)
    return source.replace(before, after)


def sharpest_source(original, kind):
    source = original.replace("\r\n", "\n")
    for name in NAMES[kind]:
        method = name.title()
        source = replace(source, f"public static int {method}(int count,int seed)",
            f"public static int {method}(int count,int seed,Span<int> output)")
    if kind == "into-array":
        source = replace(source, "static int Finish(List<Leaf> values)", "static int Finish(List<Leaf> values,Span<int> output)")
        source = replace(source, "Finish(values)", "Finish(values,output)", 2)
    for entry, sequence, reader, times in [(False, "values" if kind == "lists" else "result", "Read", 2 if kind == "lists" else 1),
            (True, "values" if kind == "lists" else "result", "ReadEntries", 1)]:
        length = "Count" if kind == "lists" else "Length"
        expression = f"({reader}(in {sequence},3)+{sequence}.{length})&65535"
        source = replace(source, expression,
            f"Write{'Entries' if entry else 'Leaves'}(in {sequence},output) ? {expression} : -1", times)
    helpers = []
    for entry in [False, True]:
        element = "Entry" if entry else "Leaf"
        container = f"List<{element}>" if kind == "lists" else element+"[]"
        length = "Count" if kind == "lists" else "Length"
        stride = 3 if entry else 1
        writes = "output[3*i+1]=values[i].Left.Value; output[3*i+2]=values[i].Right.Value; output[3*i+3]=values[i].Tag;" if entry else "output[i+1]=values[i].Value;"
        helpers.append(f"""
    static bool Write{'Entries' if entry else 'Leaves'}(in {container} values,Span<int> output)
    {{
        if(output.Length==0 || values.{length}>(output.Length-1)/{stride}) return false;
        output[0]=values.{length};
        for(int i=0;i<values.{length};i++) {{ {writes} }}
        return true;
    }}
""")
    at = source.rfind("}")
    need(at >= 0, "Kernel class closing brace")
    return "using System;\n"+source[:at]+"".join(helpers)+source[at:]


def rust_source(original, kind, corrupt=False):
    source = original.replace("\r\n", "\n")
    for name in NAMES[kind]:
        pattern = rf'pub extern "C" fn {name}\(count:\s*i32,\s*seed:\s*i32\) -> i32 \{{'
        source, count = re.subn(pattern, f'pub extern "C" fn {name}(count: i32, seed: i32, output: *mut i32, capacity: i32) -> i32 {{\n'
            '    let output = unsafe { std::slice::from_raw_parts_mut(output, capacity as usize) };', source)
        need(count == 1, "Single Rust export "+name)
    if kind == "into-array":
        source = replace(source, "fn finish(values: Vec<Box<Leaf>>) -> i32", "fn finish(values: Vec<Box<Leaf>>, output: &mut [i32]) -> i32")
        source = replace(source, "finish(values)", "finish(values,output)", 2)
    for entry, sequence, reader, times in [(False, "values" if kind == "lists" else "result", "read", 2 if kind == "lists" else 1),
            (True, "values" if kind == "lists" else "result", "read_entries", 1)]:
        expression = f"({reader}(&{sequence},3) + {sequence}.len() as i32) & 65535"
        source = replace(source, expression,
            f"if write{'_entries' if entry else ''}(&{sequence},output) {{ {expression} }} else {{ -1 }}", times)
    for entry in [False, True]:
        stride, element = (3, "Entry") if entry else (1, "Box<Leaf>")
        writes = "output[3*i+1]=v.left.value; output[3*i+2]=v.right.value; output[3*i+3]=v.tag;" if entry else "output[i+1]=v.value;"
        source += f"""
fn write{'_entries' if entry else ''}(values: &[{element}], output: &mut [i32]) -> bool {{
    if output.is_empty() || values.len() > (output.len()-1)/{stride} {{ return false; }}
    output[0]=values.len() as i32;
    for (i,v) in values.iter().enumerate() {{ {writes} }}
    {"if !values.is_empty() { output[1] ^= 128; }" if corrupt else ""}
    true
}}
"""
    return source


def command(folder, args, name, overrides=None, success=True):
    args = list(map(str, args))
    started = datetime.datetime.now(datetime.timezone.utc).isoformat()
    with (folder/name).open("x", encoding="utf-8") as log:
        process = subprocess.Popen(args, cwd=ROOT, env=dict(os.environ, **(overrides or {})), stdout=log, stderr=subprocess.STDOUT)
        code = process.wait()
    save(folder/(name+".command.json"), dict(command=args, exit_code=code, pid=process.pid, overrides=overrides or {},
        started_utc=started, completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    need(not success or code == 0, "Command failed: "+name)
    return code


def prepare(folder):
    need(not folder.exists() and sys.platform == "win32", "New destination on Windows x64")
    need(not any(os.environ.get(k) for k in ["SHARPEST_TARGET_CPU", "SHARPEST_TARGET_FEATURES", "SHARPEST_LLVM_PASSES"]), "No external code generation overrides")
    folder.mkdir(parents=True)
    tracked = subprocess.check_output(["git", "ls-files", "-z"], cwd=ROOT).decode("utf-8").strip("\0").split("\0")
    production = {n: sha(ROOT/n) for n in tracked if n.startswith(("src/", "tests/"))}
    work = folder/"workspace"
    for name in tracked:
        if name.startswith(("src/", "lib/")) or name in ["Directory.Build.props", "Directory.Build.targets", "NuGet.Config", "nuget.config", "global.json"]:
            target = work/name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(ROOT/name, target)
    patch = load("sequence_values_candidate", ROOT/"eng/candidates/sequence-length-range.py")
    emitter = work/"src/Sharpest.Compiler/LlvmEmitter.cs"
    emitter.write_bytes(patch.patch(emitter.read_bytes()))
    clis = {"parent": ROOT/"src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll", "candidate": work/"src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll"}
    for name, project in [("parent", ROOT/"src/Sharpest.Cli/Sharpest.Cli.csproj"), ("candidate", work/"src/Sharpest.Cli/Sharpest.Cli.csproj")]:
        command(folder, ["dotnet", "restore", project, "--locked-mode"], name+"-restore.log")
        command(folder, ["dotnet", "build", project, "-c", "Release", "--no-restore"], name+"-build.log")
    compiler_identity = {name: sha(cli.parent/"Sharpest.Compiler.dll") for name, cli in clis.items()}
    source = folder/"source"
    names = ["eng/candidates/sequence_length_range_values.py", "eng/candidates/test_sequence_length_range_values.py", "eng/candidates/SequenceLengthRangeValuesHost.cs",
        "eng/candidates/SequenceLengthRangeValuesHeap.cs", "benchmarks/retained-objects/host/HeapObservation.cs",
        "eng/candidates/sequence-length-range.py", "eng/verify-stack-probes.py"]
    names += [f"benchmarks/{kind}/{name}" for kind in NAMES for name in ["Kernels.sp", "main.rs"]]
    for name in names:
        target = source/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT/name, target)
    generated = folder/"generated"
    generated.mkdir()
    for kind in NAMES:
        (generated/(kind+".sp")).write_text(sharpest_source((source/f"benchmarks/{kind}/Kernels.sp").read_text(encoding="utf-8-sig"), kind), encoding="utf-8")
        save(folder/(kind+"-cases.json"), matrix(kind))
    for corrupt in [False, True]:
        code = "\n".join(f"mod {'lists' if kind == 'lists' else 'arrays'} {{\n"+
            rust_source((source/f"benchmarks/{kind}/main.rs").read_text(encoding="utf-8-sig"), kind, corrupt)+"\n}" for kind in NAMES)
        (generated/("corrupt.rs" if corrupt else "reference.rs")).write_text(code, encoding="utf-8")
    host = folder/"host"
    host.mkdir()
    shutil.copy2(source/"eng/candidates/SequenceLengthRangeValuesHost.cs", host/"Program.cs")
    shutil.copy2(source/"eng/candidates/SequenceLengthRangeValuesHeap.cs", host/"ValuesHeap.cs")
    shutil.copy2(source/"benchmarks/retained-objects/host/HeapObservation.cs", host/"HeapObservation.cs")
    (host/"Host.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
        '<TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>'
        '<RuntimeFrameworkVersion>10.0.10</RuntimeFrameworkVersion><RollForward>Disable</RollForward></PropertyGroup></Project>', encoding="utf-8")
    command(folder, ["dotnet", "build", host/"Host.csproj", "-c", "Release"], "host-build.log")
    host_dll = host/"bin/Release/net10.0/Host.dll"
    command(folder, ["dotnet", host_dll, "self-test"], "host-self-test.json")
    env = dict(SHARPEST_TARGET_CPU="x86-64", SHARPEST_TARGET_FEATURES="+cx16,+sse,+sse2,+sse3,+sahf")
    for level in [0, 2]:
        for side, cli in clis.items():
            for kind in NAMES:
                library = folder/f"{side}-{kind}-o{level}.dll"
                args = ["dotnet", "exec", "--fx-version", "10.0.10", cli, "build-library", generated/(kind+".sp"), "--profile", "dev" if level == 0 else "release", "-o", library]
                ns = "Sharpest.Lists" if kind == "lists" else "Sharpest.IntoArray"
                for name in NAMES[kind]:
                    args += ["--export", name+"="+ns+".Kernels."+name.title()]
                command(folder, args, f"{side}-{kind}-o{level}-build.log", env)
        command(folder, ["rustc", generated/"reference.rs", "--edition=2024", "--crate-type=cdylib", "--crate-name", f"rust_o{level}",
            "-C", f"opt-level={level}", "-C", "panic=abort", "-C", "codegen-units=1", "-C", "target-cpu=x86-64",
            "-C", "target-feature=+cmpxchg16b,+sse,+sse2,+sse3", "--emit=link,obj,llvm-ir,asm", "--out-dir", folder], f"rust-o{level}-build.log")
        for side in ["parent", "candidate", "rust"]:
            for kind in NAMES:
                library = folder/(f"rust_o{level}.dll" if side == "rust" else f"{side}-{kind}-o{level}.dll")
                command(folder, ["dotnet", host_dll, library, folder/(kind+"-cases.json"), kind], f"{side}-{kind}-o{level}.json")
    command(folder, ["rustc", generated/"corrupt.rs", "--edition=2024", "--crate-type=cdylib", "--crate-name", "corrupt_values",
        "-C", "opt-level=2", "-C", "panic=abort", "-o", folder/"corrupt.dll"], "corrupt-build.log")
    code = command(folder, ["dotnet", host_dll, folder/"corrupt.dll", folder/"into-array-cases.json", "into-array"], "corrupt.json", success=False)
    need(code != 0, "Native folded-checksum collision must fail full-value checking")
    command(folder, ["rustc", "--version", "--verbose"], "rust-version.log")
    command(folder, ["dotnet", "--info"], "dotnet-info.log")
    need(all(sha(ROOT/n) == pin for n, pin in production.items()), "Production source unchanged")
    need(all(sha(cli.parent/"Sharpest.Compiler.dll") == compiler_identity[name] for name, cli in clis.items()), "Actual compiler assemblies unchanged")
    save(folder/"identity.json", dict(head=subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip(),
        production=production, parent_cli=str(clis["parent"]), candidate_cli=str(clis["candidate"]),
        compiler_sha256=compiler_identity,
        candidate_emitter_sha256=sha(emitter), recorded_directory=str(folder)))
    save(folder/"manifest.json", {p.relative_to(folder).as_posix(): sha(p) for p in sorted(folder.rglob("*")) if p.is_file()})


def verify(folder, pin, reports=None):
    need(sha(folder/"manifest.json") == pin, "Pinned full-value archive")
    manifest = read(folder/"manifest.json")
    need(manifest == {p.relative_to(folder).as_posix(): sha(p) for p in folder.rglob("*") if p.is_file() and p != folder/"manifest.json"}, "Exact full-value archive inventory")
    pe = load("sequence_values_pe", folder/"source/eng/verify-stack-probes.py").PE
    reports = folder if reports is None else reports
    totals = dict(calls=0, successful=0, short=0, value_fields=0)
    for level in [0, 2]:
        for kind in NAMES:
            before = (folder/f"parent-{kind}-o{level}.ll").read_bytes()
            after = (folder/f"candidate-{kind}-o{level}.ll").read_bytes()
            need(after.count(b" range(i32 0, -2147483648)") > 0 and after.replace(b" range(i32 0, -2147483648)", b"") == before,
                "Only isolated internal length ranges differ in raw probe IR")
        for side in ["parent", "candidate", "rust"]:
            for kind in NAMES:
                report = read(reports/f"{side}-{kind}-o{level}.json")
                library = folder/(f"rust_o{level}.dll" if side == "rust" else f"{side}-{kind}-o{level}.dll")
                need(report["Success"] and report["Runtime"] == "10.0.10" and report["PrimaryBaseline"] == "Rust", "Actual host runtime and primary reference")
                launch = read(reports/f"{side}-{kind}-o{level}.json.command.json")
                need(launch["exit_code"] == 0 and launch["pid"] == report["Pid"], "Actual successful host process")
                need(report["LibrarySha256"] == sha(library) and report["Path"] == str(Path(read(folder/"identity.json")["recorded_directory"])/library.name), "Actual loaded library identity")
                image = pe(library)
                need(report["Base"] > 0 and report["Exports"] == {n: report["Base"]+image.export(n) for n in NAMES[kind]}, "All actual loaded export RVAs")
                need(read(folder/(kind+"-cases.json")) == matrix(kind), "Complete fixed input matrix")
                expected_cases = [(ci, c, capacity) for ci, c in enumerate(matrix(kind)) for capacity in capacities(len(payload(c["Name"], c["Count"], c["Seed"])))]
                need(len(report["Rows"]) == len(expected_cases), "Every full-value capacity case")
                for row, (ci, case, capacity) in zip(report["Rows"], expected_cases):
                    need([row[k] for k in ["Case", "Name", "Count", "Seed", "Capacity"]] == [ci, *case.values(), capacity], "Exact task and capacity identity")
                    need(row["Address"] > 0 and row["Address"] % 4 == 0, "Actual aligned output address")
                    values = payload(case["Name"], case["Count"], case["Seed"])
                    enough = capacity >= len(values)
                    expected = [0x5A5A5A5A]*(capacity+8)
                    if enough:
                        expected[4:4+len(values)] = values
                    need(row["Actual"] == (checksum(case["Name"], values) if enough else -1), "Original recursive result or capacity failure")
                    need(row["Buffer"] == expected, "Every full int32 field, length, slack and eight guards")
                    totals["calls"] += 1
                    totals["successful" if enough else "short"] += 1
                    totals["value_fields"] += len(values)-1 if enough else 0
    control = read(folder/"corrupt.json")
    need(not control["Success"] and control["Failure"] == "full-values" and control["Actual"] == control["ExpectedReturn"] and
        control["Buffer"] != control["ExpectedBuffer"] and control["OriginalFold"] == control["MutatedFold"], "Actual native collision rejected despite unchanged original checksum")
    need(read(folder/"host-self-test.json") == dict(Success=True, Runtime="10.0.10", Rejected=["value", "order", "length", "slack", "guard", "short-write", "return"]), "Host rejection controls")
    return dict(primary="Rust", profiles=[0, 2], implementations=["parent", "candidate", "rust"], tasks_per_implementation=1265,
        **totals, native_collision_rejected=True, host_rejection_controls=7, adopted=False, timed=False,
        scope="Lossless correctness probes generated from current five tasks; includes output instrumentation and guards. Does not retroactively validate old timing binaries, lifetime identity, heap/process memory, GC, or full language acceptance.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["prepare", "verify"])
    parser.add_argument("folder", type=Path)
    parser.add_argument("--manifest-sha256")
    args = parser.parse_args()
    if args.mode == "prepare":
        prepare(args.folder.resolve())
    else:
        need(args.manifest_sha256, "Explicit archive manifest SHA-256 required")
        print(json.dumps(verify(args.folder.resolve(), args.manifest_sha256), ensure_ascii=False, indent=2))
