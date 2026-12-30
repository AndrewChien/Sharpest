"""Freeze/replay late-read CSE timings using the unchanged blocked native carrier.

Preparation requires a restored complete late-CSE study and pinned execution
controls. Preflight is not performance qualification; time is a separate batch.
"""
import argparse
import datetime
import json
from pathlib import Path
import shutil
import subprocess

import sequence_length_range_blocks as B
import late_read_cse_validation as L

M, O, T = B.M, B.O, B.T
ROOT = Path(__file__).resolve().parents[2]
require, sha, read, save = B.require, B.sha, B.read, B.save
VALIDATION_SOURCES = L.TOOLS + ["eng/candidates/"+n for n in [
    "list_add_cold_growth.py", "sequence_length_range_values.py", "sequence_length_range_values_heap.py",
    "inspect_sequence_length_range.py", "sequence_length_range_modules.py", "sequence_length_range_blocks_audit.py",
    "sequence_length_range_audit.py"]] + ["benchmarks/csv-row-scan/index-diagnose.py"]
REUSED_SOURCES = list(dict.fromkeys(B.SOURCES + VALIDATION_SOURCES))
SOURCES = REUSED_SOURCES + ["eng/candidates/late_read_cse_timing.py", "eng/candidates/test_late_read_cse_timing.py"]


def policy():
    p = B.policy()
    p.update(candidate_kind="late-read-cse", revision=1,
        evidence="Pinned complete late-CSE study; ordinary-ABI six DLLs, full-value/module-heap probes and complete language gate use the same actual candidate Compiler. Only the default release pipeline adds early-cse<memssa>.",
        checks="Reuse explicitly pinned 42 execution controls with identical observer/guard sources; 14 fresh normal/guarded checks, two wrong expectations and one invalid profile. Formal batch requires this frozen preflight, seven fresh guarded checks and one wrong expectation.",
        scope="Complete original-ABI calls include allocation, initialization, recursion, conversion, drops, free and return writes. Full-field probes and module-heap checks are separate pinned evidence. No new language tests, process-memory, GC or compile-speed acceptance.")
    return p


def link_compilers(compilers, gate):
    require(set(compilers) == {"parent", "candidate"} and
        gate["compiler_assemblies"]["Sharpest.Compiler.dll"] == compilers.get("candidate"),
        "Ordinary DLLs and complete gate use the same actual candidate Compiler")


def evidence(folder, pin):
    proof = L.verify(folder, pin)
    source = read(folder/"source-identity.json")
    identity = read(folder/"probes/identity.json")
    link_compilers(identity["compilers"], proof["full_gate"])
    for kind in L.V.NAMES:
        actual = read(folder/"ordinary"/kind/"actual.json")
        for side in M.MODULES:
            library = folder/"ordinary"/kind/"libraries"/(side+".dll")
            require(sha(library) == actual["libraries"][side][".dll"] ==
                sha(folder/"ordinary"/(kind+"-heap")/"libraries"/(side+"-o2.dll")),
                "Exact ordinary ABI and heap-observed library")
    require(all(sha(ROOT/n) == sha(folder/"workspace"/n) for n in VALIDATION_SOURCES +
        [n for n in B.SOURCES if n.endswith(".rs")]), "Semantic tools and native carrier match the verified snapshot")
    return dict(candidate_kind="late-read-cse", full_gate=proof["full_gate"], full_values=proof["plain"],
        original_abi_resources=proof["ordinary_resources"], production=source["production"],
        compilers=identity["compilers"], candidate_native_llvm_sha256=sha(folder/"workspace"/L.NATIVE))


def prepare(origin, controls, folder, pin, controls_pin):
    O.pinned(origin, pin)
    companion = O.verify(controls, controls_pin)
    require(companion["controls_passed"] and companion["valid_records"] == 42 and not folder.exists(),
        "Complete pinned execution controls and new preparation")
    folder.mkdir(parents=True)
    shutil.copytree(origin, folder/"origin")
    validation = evidence(folder/"origin", pin)
    require(all(sha(ROOT/n) == digest for n, digest in validation["production"].items()),
        "Validated production src/tests unchanged")
    save(folder/"validation.json", validation)
    for name in SOURCES:
        target = folder/"source"/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT/name, target)
    shutil.copytree(controls, folder/"controls")
    (folder/"inputs").mkdir()
    for kind, family in [("lists", "lists"), ("into-array", "arrays")]:
        for side in M.MODULES:
            shutil.copy2(folder/"origin/ordinary"/kind/"libraries"/(side+".dll"),
                folder/"inputs"/(side+"-"+family+".dll"))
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
        and plan["sources"] == M.source_map(folder/"source"), "Exact late-CSE measurement protocol and sources")
    if current:
        require(all(sha(ROOT/n) == digest for n, digest in plan["sources"].items()), "Current sources match frozen protocol")
    validation = evidence(folder/"origin", plan["origin_manifest_sha256"])
    require(validation == read(folder/"validation.json"), "Exact late-CSE semantic and resource evidence")
    if current:
        require(all(sha(ROOT/n) == digest for n, digest in validation["production"].items()),
            "Current production matches validated parent")
    controls = O.verify(folder/"controls", plan["controls_sha256"])
    require(controls["controls_passed"] and controls["valid_records"] == 42, "Reused actual execution controls")
    require(all(sha(folder/"source/benchmarks/fastenshtein/execution-observer"/n) == sha(folder/"controls/prepared/source"/n)
        for n in O.SOURCES), "Identical validated execution observer and guard")
    require(plan["schedules"] == [B.schedule_check(i) for i in range(7)] and read(folder/"cases.json") == M.cases()
        and all((folder/"inputs"/n).read_bytes() == M.bundle(wrong) for n, wrong in [("inputs.bin", False), ("wrong.bin", True)]),
        "Unchanged full cases, budgets and schedule")
    for kind, family in [("lists", "lists"), ("into-array", "arrays")]:
        for side in M.MODULES:
            require(sha(folder/"inputs"/(side+"-"+family+".dll")) ==
                sha(folder/"origin/ordinary"/kind/"libraries"/(side+".dll")), "Exact actual measured six libraries")
    build = read(folder/"host-build.log.command.json")
    require(build["command"] == B.build_args(plan["compiler"], Path(plan["recorded_directory"])) and
        build["exit_code"] == 0 and build["pid"] > 0, "Actual unchanged carrier build")
    return plan, M.cases()


def analyze(folder):
    plan = read(folder/"plan.json")
    require(plan["policy"] == policy() and plan["phase"] in ["preflight", "time"], "Explicit late-CSE measurement phase")
    phase, recorded = plan["phase"], Path(plan["recorded_directory"])
    _, rows = prepared(folder/"prepared", plan["prepared_sha256"], False)
    if phase == "time":
        prior = verify(folder/"preflight", plan["preflight_sha256"])
        require(prior["phase"] == "preflight" and read(folder/"preflight/plan.json")["prepared_sha256"] == plan["prepared_sha256"],
            "Identical frozen preflight before one formal batch")
    inventory = T.input_inventory(folder/"prepared/inputs")
    identities, last = set(), None

    def collect(index, profile, checking):
        nonlocal last
        name = f"check-{index}-{profile}.bin" if checking else f"time-{index}.bin"
        launch = read(folder/Path(name).with_suffix(".launch.json"))
        begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ["started_utc", "completed_utc"]]
        require((last is None or last <= begin) and launch["inputs_before"] == launch["inputs_after"] == inventory,
            "Sequential fresh processes and immutable inputs")
        last = end
        parsed = B.parse(folder/name, launch, recorded, rows, index, profile, checking)
        identity = tuple(parsed["identity"])
        require(identity not in identities, "Fresh native process identity")
        identities.add(identity)
        return parsed

    schedule = [(i, p) for i in range(7) for p in (list(O.PROFILES) if i % 2 == 0 else list(reversed(O.PROFILES)))] if phase == "preflight" else [(i, "guarded") for i in range(7)]
    checks = [collect(i, p, True) for i, p in schedule]
    for profile in (list(O.PROFILES) if phase == "preflight" else ["guarded"]):
        B.negative(folder, recorded, profile)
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
    require(report == read(folder/"report.json"), "Exact late-CSE read-only replay")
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
    for index, profile in schedule:
        path = folder/f"check-{index}-{profile}.bin"
        B.parse(path, M.invoke(inputs, index, profile, path), folder, M.cases(), index, profile, True)
        print("Completed late-CSE check", index, profile, flush=True)
    for profile in (["guarded"] if timing else list(O.PROFILES)):
        M.invoke(inputs, 0, profile, folder/("wrong-"+profile+".bin"), True)
    if not timing:
        M.invoke(inputs, 0, "realtime", folder/"invalid.bin")
    else:
        for index in range(7):
            path = folder/f"time-{index}.bin"
            B.parse(path, M.invoke(inputs, index, "guarded", path, mode="time"), folder, M.cases(), index, "guarded", False)
            print("Completed late-CSE formal process", index, flush=True)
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
    require(len(paths) == (3 if args.action == "prepare" else 1 if args.action == "verify" else 2),
        "Explicit source and new destination paths")
    if args.action == "prepare":
        require(args.controls_manifest_sha256, "Explicit execution controls pin")
        prepare(*paths, args.manifest_sha256, args.controls_manifest_sha256)
    elif args.action == "verify":
        report = verify(paths[0], args.manifest_sha256)
        print(json.dumps({k: v for k, v in report.items() if k not in ["checks", "processes", "families"]}, indent=2))
    else:
        run(*paths, args.manifest_sha256, timing=args.action == "time")
