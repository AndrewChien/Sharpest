"""Freeze/replay split-growth measurements using the unchanged blocked native carrier.

Historical preparation needs the round303 evidence and pinned execution controls.
Only preflight runs precede the protocol commit; time is a separate, single batch.
"""
import argparse
import datetime
import json
from pathlib import Path
import shutil
import subprocess

import sequence_length_range_blocks as B
import list_add_growth_inputs as N

M, O, T = B.M, B.O, B.T
ROOT = Path(__file__).resolve().parents[2]
require, sha, read, save = B.require, B.sha, B.read, B.save
SOURCES = list(dict.fromkeys(B.SOURCES + N.C.OWN + N.C.SPLIT + ["eng/candidates/"+n for n in [
    "list_add_growth_inputs.py", "inspect_list_add_cold_growth.py", "sequence_length_range_values.py",
    "sequence_length_range_values_heap.py", "inspect_sequence_length_range.py", "list_add_growth_timing.py",
    "test_list_add_growth_timing.py", "sequence_length_range_blocks_audit.py", "sequence_length_range_audit.py"]]
    + ["benchmarks/csv-row-scan/index-diagnose.py"]))


def policy():
    p = B.policy()
    p.update(candidate_kind="list-add-split-growth", revision=1,
        evidence="Pinned original-ABI six DLLs from round303; exact originating compiler identity, same patched emitter and production sources as the independent full-gate study. No range attributes candidate.",
        checks="Reuse explicitly pinned 42 execution controls with identical observer/guard sources; 14 fresh normal/guarded checks, two wrong expectations and one invalid profile. Formal batch requires this frozen preflight, seven fresh guarded checks and one wrong expectation.",
        scope="Complete original-ABI calls include allocation, initialization, recursion, conversion, drops, free and return writes. Full-field probes and module-heap checks are separate pinned evidence. No new language tests, process-memory, GC or compile-speed acceptance.")
    return p


def link_identities(normal, early, gate, early_identity_pin, early_manifest_pin):
    require(normal["growth_variant"] == early["growth_variant"] == gate["growth_variant"] == "split"
        and normal["primary"] == "Rust" and not normal["complete_gate"] and not early.get("complete_gate", False)
        and gate["complete_gate"], "Explicit normal-input and independent full-gate identities")
    require(normal["origin_identity_sha256"] == early_identity_pin and normal["origin_manifest_sha256"] == early_manifest_pin
        and normal["compilers"] == early["compilers"], "Normal DLLs use the exact originating study compilers")
    require(early["production"] == gate["production"] and early["candidate_emitter_sha256"] == gate["candidate_emitter_sha256"],
        "Independent gate uses the same production sources and patched emitter")


def selection(folder):
    names = ["manifest.json", "study-01/identity.json", "study-01/parent-emitter.cs",
        "study-01/workspace/src/Sharpest.Compiler/LlvmEmitter.cs", "study-01/parent-cli/Sharpest.Compiler.dll",
        "study-01/workspace/src/Sharpest.Cli/bin/Release/net10.0/Sharpest.Compiler.dll"]
    return sorted(names + [p.relative_to(folder).as_posix() for part in ["normal-inputs-01", "study-02"]
        for p in (folder/part).rglob("*") if p.is_file()])


def evidence(folder, pin):
    require(sha(folder/"manifest.json") == pin and set(M.source_map(folder)) == set(selection(folder)), "Pinned exact selected originating evidence")
    manifest = read(folder/"manifest.json")
    require(all(sha(folder/n) == manifest[n] for n in selection(folder) if n != "manifest.json"), "Every selected original byte")
    normal, early, gate = [read(folder/n) for n in ["normal-inputs-01/identity.json", "study-01/identity.json", "study-02/identity.json"]]
    link_identities(normal, early, gate, sha(folder/"study-01/identity.json"), manifest["study-01/manifest.json"])
    emitter = "src/Sharpest.Compiler/LlvmEmitter.cs"
    require(sha(folder/"study-01/parent-emitter.cs") == early["production"][emitter]
        and sha(folder/"study-01/workspace"/emitter) == early["candidate_emitter_sha256"], "Original and originating patched emitter")
    for side, source in [("parent", "study-01/parent-cli/Sharpest.Compiler.dll"),
        ("candidate", "study-01/workspace/src/Sharpest.Cli/bin/Release/net10.0/Sharpest.Compiler.dll")]:
        require(sha(folder/source) == normal["compilers"][side], "Actual originating compiler bytes")
    values = N.I.inspect(folder/"study-02", manifest["study-02/manifest.json"])
    ordinary = N.verify(folder/"normal-inputs-01", manifest["normal-inputs-01/manifest.json"])
    for kind in N.C.V.NAMES:
        built = folder/"normal-inputs-01"/kind
        actual = read(built/"actual.json")
        for side in M.MODULES:
            require(sha(built/"libraries"/(side+".dll")) == actual["libraries"][side][".dll"] ==
                sha(folder/"normal-inputs-01"/(kind+"-heap")/"libraries"/(side+"-o2.dll")), "Measured and heap-observed ordinary DLLs are identical")
        for name in ["Kernels.sp", "main.rs"]:
            require(sha(folder/"normal-inputs-01/source/benchmarks"/kind/name) ==
                sha(folder/"study-02/workspace/benchmarks"/kind/name), "Same original task sources as the full-value study")
    return dict(full_gate=values["verified"]["full_gate"], full_values=values["verified"]["plain"],
        original_abi_resources=ordinary["resources"], production=gate["production"], candidate_emitter_sha256=gate["candidate_emitter_sha256"])


def prepare(origin, controls, folder, pin, controls_pin):
    O.pinned(origin, pin)
    companion = O.verify(controls, controls_pin)
    require(companion["controls_passed"] and companion["valid_records"] == 42 and not folder.exists(), "Complete pinned controls and new preparation")
    folder.mkdir(parents=True)
    for name in selection(origin):
        target = folder/"origin"/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(origin/name, target)
    validation = evidence(folder/"origin", pin)
    require(all(sha(ROOT/n) == digest for n, digest in validation["production"].items()), "Validated production src/tests unchanged")
    save(folder/"validation.json", validation)
    for name in SOURCES:
        target = folder/"source"/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT/name, target)
    shutil.copytree(controls, folder/"controls")
    (folder/"inputs").mkdir()
    for kind, family in [("lists", "lists"), ("into-array", "arrays")]:
        for side in M.MODULES:
            shutil.copy2(folder/"origin/normal-inputs-01"/kind/"libraries"/(side+".dll"), folder/"inputs"/(side+"-"+family+".dll"))
    for wrong, name in [(False, "inputs.bin"), (True, "wrong.bin")]:
        (folder/"inputs"/name).write_bytes(M.bundle(wrong))
    save(folder/"cases.json", M.cases())
    compiler = Path(subprocess.check_output(["rustup", "which", "rustc"], text=True).strip())
    version = subprocess.check_output([compiler, "-vV"], text=True)
    require("host: x86_64-pc-windows-msvc" in version, "Native Win64 host compiler")
    save(folder/"plan.json", dict(policy=policy(), origin_manifest_sha256=pin, controls_sha256=controls_pin,
        sources=M.source_map(folder/"source"), recorded_directory=str(folder), schedules=[B.schedule_check(i) for i in range(7)],
        compiler=str(compiler), compiler_sha256=sha(compiler), rustc_version=version))
    B.S.command(folder, B.build_args(compiler, folder), "host-build.log")
    require(sha(compiler) == read(folder/"plan.json")["compiler_sha256"], "Host compiler remains unchanged")
    save(folder/"manifest.json", B.S.inventory(folder))
    prepared(folder, sha(folder/"manifest.json"))
    print("prepared_manifest_sha256", sha(folder/"manifest.json"), flush=True)


def prepared(folder, pin, current=True):
    O.pinned(folder, pin)
    plan = read(folder/"plan.json")
    require(plan["policy"] == policy() and set(plan["sources"]) == set(SOURCES)
        and plan["sources"] == M.source_map(folder/"source"), "Exact split-growth measurement protocol and sources")
    if current:
        require(all(sha(ROOT/n) == v for n, v in plan["sources"].items()), "Current sources match frozen protocol")
    validation = evidence(folder/"origin", plan["origin_manifest_sha256"])
    require(validation == read(folder/"validation.json"), "Exact original semantic and resource evidence")
    if current:
        require(all(sha(ROOT/n) == v for n, v in validation["production"].items()), "Current production matches validated parent")
    controls = O.verify(folder/"controls", plan["controls_sha256"])
    require(controls["controls_passed"] and controls["valid_records"] == 42, "Reused actual execution controls")
    require(all(sha(folder/"source/benchmarks/fastenshtein/execution-observer"/n) == sha(folder/"controls/prepared/source"/n)
        for n in O.SOURCES), "Identical validated execution observer and guard")
    require(plan["schedules"] == [B.schedule_check(i) for i in range(7)] and read(folder/"cases.json") == M.cases()
        and all((folder/"inputs"/n).read_bytes() == M.bundle(wrong) for n, wrong in [("inputs.bin", False), ("wrong.bin", True)]), "Unchanged full cases, budgets and schedule")
    for kind, family in [("lists", "lists"), ("into-array", "arrays")]:
        for side in M.MODULES:
            require(sha(folder/"inputs"/(side+"-"+family+".dll")) == sha(folder/"origin/normal-inputs-01"/kind/"libraries"/(side+".dll")), "Exact actual measured six libraries")
    build = read(folder/"host-build.log.command.json")
    require(build["command"] == B.build_args(plan["compiler"], Path(plan["recorded_directory"])) and build["exit_code"] == 0 and build["pid"] > 0, "Actual unchanged carrier build")
    return plan, M.cases()


def analyze(folder):
    plan = read(folder/"plan.json")
    require(plan["policy"] == policy() and plan["phase"] in ["preflight", "time"], "Explicit split-growth measurement phase")
    phase, recorded = plan["phase"], Path(plan["recorded_directory"])
    _, rows = prepared(folder/"prepared", plan["prepared_sha256"], False)
    if phase == "time":
        prior = verify(folder/"preflight", plan["preflight_sha256"])
        require(prior["phase"] == "preflight" and read(folder/"preflight/plan.json")["prepared_sha256"] == plan["prepared_sha256"], "Identical frozen preflight before one formal batch")
    inventory = T.input_inventory(folder/"prepared/inputs")
    identities, last = set(), None
    def collect(index, profile, checking):
        nonlocal last
        name = f"check-{index}-{profile}.bin" if checking else f"time-{index}.bin"
        launch = read(folder/Path(name).with_suffix(".launch.json"))
        begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ["started_utc", "completed_utc"]]
        require((last is None or last <= begin) and launch["inputs_before"] == launch["inputs_after"] == inventory, "Sequential fresh processes and immutable inputs")
        last = end
        p = B.parse(folder/name, launch, recorded, rows, index, profile, checking)
        identity = tuple(p["identity"])
        require(identity not in identities, "Fresh native process identity")
        identities.add(identity)
        return p
    schedule = [(i, p) for i in range(7) for p in (list(O.PROFILES) if i % 2 == 0 else list(reversed(O.PROFILES)))] if phase == "preflight" else [(i, "guarded") for i in range(7)]
    checks = [collect(i, p, True) for i, p in schedule]
    for p in (list(O.PROFILES) if phase == "preflight" else ["guarded"]):
        B.negative(folder, recorded, p)
    if phase == "preflight":
        B.negative(folder, recorded, "realtime", False)
    timed = [collect(i, "guarded", False) for i in range(7)] if phase == "time" else []
    strip = lambda p: {k: v for k, v in p.items() if k not in ["times", "short_slices", "short_windows"]}
    report = dict(phase=phase, reused_companion_processes=42, new_companion_processes=0, check_processes=len(checks),
        negative_processes=3 if phase == "preflight" else 1, check_slices=sum(p["slices"] for p in checks),
        check_logical_windows=sum(p["logical_windows"] for p in checks), check_results=sum(p["results"] for p in checks),
        all_settings_restored=True, new_language_tests=0, adopted=False, production_change=False, checks=[strip(p) for p in checks])
    if timed:
        families = B.summarize([p["times"] for p in timed], rows)
        report.update(timed_processes=7, slices=sum(p["slices"] for p in timed), logical_windows=sum(p["logical_windows"] for p in timed),
            results=sum(p["results"] for p in timed), snapshots=sum(p["snapshots"] for p in timed), families=families,
            verdict=B.verdict(families, [r for p in timed for r in p["short_slices"]], [r for p in timed for r in p["short_windows"]]),
            processes=[strip(p) for p in timed])
    return report


def verify(folder, pin):
    O.pinned(folder, pin)
    report = analyze(folder)
    require(report == read(folder/"report.json"), "Exact split-growth read-only replay")
    O.pinned(folder, pin)
    return report


def run(source, folder, pin, timing=False):
    if timing:
        require(verify(source, pin)["phase"] == "preflight", "Frozen preflight required")
        prep, prep_pin = source/"prepared", read(source/"plan.json")["prepared_sha256"]
    else:
        prep, prep_pin = source, pin
    prepared(prep, prep_pin)
    folder.mkdir(parents=True, exist_ok=False)
    shutil.copytree(prep, folder/"prepared")
    plan = dict(phase="time" if timing else "preflight", policy=policy(), prepared_sha256=prep_pin, recorded_directory=str(folder))
    if timing:
        shutil.copytree(source, folder/"preflight")
        plan["preflight_sha256"] = pin
    save(folder/"plan.json", plan)
    T.snapshot(folder, "before.json")
    schedule = [(i, "guarded") for i in range(7)] if timing else [(i, p) for i in range(7) for p in (list(O.PROFILES) if i % 2 == 0 else list(reversed(O.PROFILES)))]
    inputs = folder/"prepared/inputs"
    for i, p in schedule:
        path = folder/f"check-{i}-{p}.bin"
        B.parse(path, M.invoke(inputs, i, p, path), folder, M.cases(), i, p, True)
        print("Completed split-growth check", i, p, flush=True)
    for p in (["guarded"] if timing else list(O.PROFILES)):
        M.invoke(inputs, 0, p, folder/("wrong-"+p+".bin"), True)
    if not timing:
        M.invoke(inputs, 0, "realtime", folder/"invalid.bin")
    else:
        for i in range(7):
            path = folder/f"time-{i}.bin"
            B.parse(path, M.invoke(inputs, i, "guarded", path, mode="time"), folder, M.cases(), i, "guarded", False)
            print("Completed split-growth formal process", i, flush=True)
    T.snapshot(folder, "after.json")
    prepared(prep, prep_pin)
    save(folder/"report.json", analyze(folder))
    save(folder/"manifest.json", B.S.inventory(folder))
    print("batch_manifest_sha256", sha(folder/"manifest.json"), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["prepare", "preflight", "time", "verify"])
    parser.add_argument("paths", nargs="+", type=Path)
    parser.add_argument("--manifest-sha256", required=True)
    parser.add_argument("--controls-manifest-sha256")
    args = parser.parse_args()
    paths = [p.resolve() for p in args.paths]
    require(len(paths) == (3 if args.action == "prepare" else 1 if args.action == "verify" else 2), "Explicit source and new destination paths")
    if args.action == "prepare":
        require(args.controls_manifest_sha256, "Explicit execution controls pin")
        prepare(*paths, args.manifest_sha256, args.controls_manifest_sha256)
    elif args.action == "verify":
        report = verify(paths[0], args.manifest_sha256)
        print(json.dumps({k: v for k, v in report.items() if k not in ["checks", "processes", "families"]}, indent=2))
    else:
        run(*paths, args.manifest_sha256, timing=args.action == "time")
