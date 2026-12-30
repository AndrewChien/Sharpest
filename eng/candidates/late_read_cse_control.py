"""Freeze, preflight and replay same-implementation six-role controls.

Historical use requires the complete pinned late-CSE preparation. These controls
diagnose measurement repeatability and never grant candidate qualification.
"""
import argparse
import datetime
import json
from pathlib import Path
import shutil
import subprocess
import time

import late_read_cse_timing as C
import sequence_length_range_blocks_audit as A
import sequence_length_range_blocks_diagnose as D

B, M, O, T = C.B, C.M, C.O, C.T
ROOT = C.ROOT
require, sha, read, save = C.require, C.sha, C.read, C.save
HOST = "eng/candidates/SequenceLengthRangeBlockHost.rs"
EXECUTION = "benchmarks/fastenshtein/execution-observer/execution.rs"
SOURCES = C.SOURCES + ["eng/candidates/"+name for name in [
    "late_read_cse_control.py", "test_late_read_cse_control.py",
    "sequence_length_range_blocks_diagnose.py", "test_sequence_length_range_blocks_diagnose.py"]]


def policy():
    return dict(revision=1, kind="late-read-cse-same-implementation-control", format="SEQC0311", footer="ENDC0311",
        baseline=C.policy(), implementations=M.MODULES, roles=list(range(6)),
        assignment="In each process all six roles share the selected implementation's actual list/array DLLs and all export addresses. Roles are labels only, not different implementations.",
        host="Derive the original frozen host with only path/module identity assertions and eight-byte header/footer changes. Preserve input, warmups, schedules, budgets, batch loop, clock calls, observations and result checks byte-for-byte.",
        preflight="For each implementation: seven indices in both normal/guarded profiles, two wrong expectations and one invalid profile. No timed samples or equivalence claim.",
        timing="After protocol commit and frozen preflight: seven fresh guarded checks and one wrong expectation per implementation; then one batch of seven guarded processes per implementation. Interleave implementations by index, using the original rotating/reversed order reduced to three labels.",
        statistic="Use all twelve original role-pair/full/early/late families, now all A/A, and all sixty tasks. Original integer-tick sums, paired log medians, seven-process bootstrap and tail .05/(2*61*12) per implementation. 732 descriptive endpoints each, 2196 total; no joint coverage claim across implementations.",
        criterion="Describe every interval outside [1/1.03,1.03] and every original short block/window. No filtering, clock correction, budget adaptation, retries to pass, candidate gate, adoption or retrospective qualification.",
        scope="Ordinary folded-return ABI; pinned full-value/resource/language evidence remains separate. No cross-implementation speed, process-memory, GC, compilation-speed or whole-language acceptance.")


def host_source(raw):
    changes = [
        (b'for i in [1,5,9]{assert_eq!(&args[i..i+2],&args[i+2..i+4],"A/A must use the same paths");}',
         b'for i in [3,5,7,9,11]{assert_eq!(&args[1..3],&args[i..i+2],"All control roles must use the same paths");}'),
        (b'assert_eq!(unique.len(),6);', b'assert_eq!(unique.len(),2);assert!(modules.iter().all(|m|*m==modules[0]));assert!(kernels.iter().all(|k|k.map(|f|f as usize)==kernels[0].map(|f|f as usize)));'),
        (b'SEQR0297', b'SEQC0311'), (b'ENDR0297', b'ENDC0311')]
    for before, after in changes:
        require(raw.count(before) == 1, "Exact original host anchor; no speculative source patch")
        raw = raw.replace(before, after)
    return raw


def implementation_order(index):
    require(index in range(7), "Seven fixed control process indices")
    return [M.MODULES[j] for j in ([2, 1, 0] if index == 6 else [(index+j) % 3 for j in range(3)])]


def schedule(timing=False):
    return [(i, p, impl) for i in range(7)
        for p in (["guarded"] if timing else list(O.PROFILES) if i % 2 == 0 else list(reversed(O.PROFILES)))
        for impl in implementation_order(i)]


def build_args(compiler, folder):
    args = B.build_args(compiler, folder)
    args[1] = str(folder/"generated"/HOST)
    args[args.index("--crate-name")+1] = "sequence_same_implementation_host"
    args[-1] = str(folder/"build/host.exe")
    return args


def prepare(source, folder, pin):
    original, _ = C.prepared(source, pin, False)
    require(not folder.exists(), "New control preparation directory")
    folder.mkdir(parents=True)
    shutil.copytree(source, folder/"origin")
    for name in SOURCES:
        target = folder/"source"/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT/name, target)
    for name in [HOST, EXECUTION]:
        target = folder/"generated"/name
        target.parent.mkdir(parents=True, exist_ok=True)
        raw = (folder/"source"/name).read_bytes()
        target.write_bytes(host_source(raw) if name == HOST else raw)
    (folder/"build").mkdir()
    plan = dict(policy=policy(), origin_manifest_sha256=pin, recorded_directory=str(folder),
        sources=M.source_map(folder/"source"), compiler=original["compiler"], compiler_sha256=original["compiler_sha256"],
        schedules=[B.schedule_check(i) for i in range(7)])
    require(sha(Path(plan["compiler"])) == plan["compiler_sha256"], "Same actual host compiler")
    save(folder/"plan.json", plan)
    B.S.command(folder, build_args(plan["compiler"], folder), "host-build.log")
    require(sha(Path(plan["compiler"])) == plan["compiler_sha256"], "Host compiler remains unchanged")
    for impl in M.MODULES:
        inputs = folder/"inputs"/impl
        inputs.mkdir(parents=True)
        shutil.copy2(folder/"build/host.exe", inputs/"host.exe")
        for name in sorted(set(B.role_files(impl)))+["inputs.bin", "wrong.bin"]:
            shutil.copy2(folder/"origin/inputs"/name, inputs/name)
    save(folder/"manifest.json", B.S.inventory(folder))
    prepared(folder, sha(folder/"manifest.json"))
    print("prepared_manifest_sha256", sha(folder/"manifest.json"), flush=True)


def prepared(folder, pin, current=True):
    O.pinned(folder, pin)
    plan = read(folder/"plan.json")
    require(plan["policy"] == policy() and set(plan["sources"]) == set(SOURCES) and
        plan["sources"] == M.source_map(folder/"source"), "Exact control protocol and sources")
    if current:
        require(all(sha(ROOT/name) == digest for name, digest in plan["sources"].items()), "Current sources match frozen control protocol")
    original, _ = C.prepared(folder/"origin", plan["origin_manifest_sha256"], False)
    if current:
        require(all(sha(ROOT/name) == digest for name, digest in read(folder/"origin/validation.json")["production"].items()),
            "Validated production src/tests unchanged")
    require(all(plan[k] == original[k] for k in ["compiler", "compiler_sha256"]), "Original actual host compiler identity")
    require(plan["schedules"] == [B.schedule_check(i) for i in range(7)], "Original full blocked schedule")
    require(M.source_map(folder/"generated") == {HOST: sha(folder/"generated"/HOST), EXECUTION: sha(folder/"generated"/EXECUTION)} and
        (folder/"generated"/HOST).read_bytes() == host_source((folder/"source"/HOST).read_bytes()) and
        (folder/"generated"/EXECUTION).read_bytes() == (folder/"source"/EXECUTION).read_bytes(), "Only explicit control host derivation")
    require(all(sha(folder/"source"/n) == sha(folder/"origin/source"/n) for n in [HOST, EXECUTION]), "Unchanged original carrier and observer sources")
    command = read(folder/"host-build.log.command.json")
    require(command["command"] == build_args(plan["compiler"], Path(plan["recorded_directory"])) and command["exit_code"] == 0 and command["pid"] > 0,
        "Actual derived control host build")
    for impl in M.MODULES:
        inputs = folder/"inputs"/impl
        require(set(p.name for p in inputs.iterdir()) == {"host.exe", "inputs.bin", "wrong.bin", *B.role_files(impl)} and
            sha(inputs/"host.exe") == sha(folder/"build/host.exe"), "Only selected implementation and actual derived host")
        for name in sorted(set(B.role_files(impl)))+["inputs.bin", "wrong.bin"]:
            require(sha(inputs/name) == sha(folder/"origin/inputs"/name), "Exact validated DLLs and original input bundles")
    return plan


def invoke(inputs, impl, index, profile, path, wrong=False, timing=False):
    args = B.arguments(inputs, index, "time" if timing else "check", path, profile, wrong, impl)
    before = T.input_inventory(inputs)
    started = datetime.datetime.now(datetime.timezone.utc).isoformat()
    tick, qpc = time.perf_counter(), T.qpc()
    with path.with_suffix(".log").open("xb") as log:
        process = subprocess.Popen(args, stdout=log, stderr=subprocess.STDOUT, cwd=ROOT)
        code = process.wait()
    launch = dict(index=index, profile=profile, command=args, pid=process.pid, exit_code=code, started_utc=started,
        completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(), elapsed_seconds=time.perf_counter()-tick,
        qpc_before=qpc, qpc_after=T.qpc(), frequency=T.frequency(), inputs_before=before, inputs_after=T.input_inventory(inputs))
    save(path.with_suffix(".launch.json"), launch)
    require(before == launch["inputs_after"], "Stable actual control inputs")
    require(code != 0 if wrong or profile not in O.PROFILES else code == 0, "Control process failed; preserve without retry")
    return launch


def negative(folder, recorded, impl, profile, wrong=True):
    path = folder/("wrong-"+profile+".bin" if wrong else "invalid.bin")
    launch = read(path.with_suffix(".launch.json"))
    require(launch["command"] == B.arguments(recorded/"prepared/inputs", 0, "check", recorded/path.name, profile, wrong, impl) and
        launch["index"] == 0 and launch["profile"] == profile and launch["pid"] > 0 and launch["exit_code"] != 0 and
        launch["inputs_before"] == launch["inputs_after"] == T.input_inventory(folder/"prepared/inputs"), "Actual control negative invocation")
    message = "Every logical result must match" if wrong else "Expected normal or guarded profile"
    require(message in path.with_suffix(".log").read_text(encoding="utf-8", errors="replace"), "Actual control refusal reason")
    require(path.exists() and b"ENDC0311" not in path.read_bytes() if wrong else not path.exists(), "Refused before successful control footer")
    return launch


def diagnostic(processes):
    original = B.summarize([p["times"] for p in processes], M.cases())
    families = {f"role-{n}/role-{d}"+(":"+name.split(":")[1] if ":" in name else ""): original[name]
        for name, (n, d, _) in B.COMPARISONS.items()}
    failures = [dict(comparison=name, **row) for name, family in families.items()
        for row in family["cases"]+[dict(name="all", **family["all"])] if row["lower"] < 1/1.03 or row["upper"] > 1.03]
    return dict(families=families, interval_failures=failures, phase_work=D.phase_work(processes),
        short_slices=[r for p in processes for r in p["short_slices"]], short_windows=[r for p in processes for r in p["short_windows"]],
        candidate_gate=False, adopted=False, production_change=False, whole_language_acceptance=False)


def analyze(folder):
    plan = read(folder/"plan.json")
    require(plan["policy"] == policy() and plan["phase"] in ["preflight", "time"], "Explicit same-implementation control phase")
    timing = plan["phase"] == "time"
    prepared(folder/"prepared", plan["prepared_sha256"], False)
    if timing:
        prior = verify(folder/"preflight", plan["preflight_sha256"])
        require(prior["phase"] == "preflight" and read(folder/"preflight/plan.json")["prepared_sha256"] == plan["prepared_sha256"] and
            len(plan["protocol_commit"]) == 40, "Same frozen preflight and recorded protocol commit")
    recorded, last, identities = Path(plan["recorded_directory"]), None, set()
    checks, timed = {n: [] for n in M.MODULES}, {n: [] for n in M.MODULES}

    def chronology(launch):
        nonlocal last
        begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ["started_utc", "completed_utc"]]
        require((last is None or last <= begin) and begin < end and launch["elapsed_seconds"] > 0 and
            0 < launch["qpc_before"] < launch["qpc_after"] and launch["frequency"] > 0, "Sequential actual control launches and raw clocks")
        last = end

    def collect(index, profile, impl, checking):
        local = folder/impl
        name = f"check-{index}-{profile}.bin" if checking else f"time-{index}.bin"
        launch = read(local/Path(name).with_suffix(".launch.json"))
        chronology(launch)
        inventory = T.input_inventory(local/"prepared/inputs")
        require(launch["inputs_before"] == launch["inputs_after"] == inventory == T.input_inventory(folder/"prepared/inputs"/impl), "Same prepared actual control inputs")
        p = B.parse(local/name, launch, recorded/impl, M.cases(), index, profile, checking, implementation=impl)
        identity = tuple(p["identity"])
        require(identity not in identities, "Fresh independent control process")
        identities.add(identity)
        require([(r["case"], r["sample"], r["block"], r["side"]) for r in p["rows"]] == list(A.schedule(index, checking)) and
            p["times"] == A.logical(p["rows"], M.cases(), checking, p["metadata"]["Frequency"]), "Independent schedule and integer-budget reconstruction")
        return p

    for index, profile, impl in schedule(timing):
        checks[impl].append(collect(index, profile, impl, True))
    for impl in M.MODULES:
        for profile in (["guarded"] if timing else list(O.PROFILES)):
            chronology(negative(folder/impl, recorded/impl, impl, profile))
        if not timing:
            chronology(negative(folder/impl, recorded/impl, impl, "realtime", False))
    if timing:
        for index, _, impl in schedule(True):
            timed[impl].append(collect(index, "guarded", impl, False))
    strip = lambda p: {k: v for k, v in p.items() if k not in ["times", "short_slices", "short_windows"]}
    report = dict(phase=plan["phase"], kind=policy()["kind"], new_language_tests=0, candidate_gate=False,
        adopted=False, production_change=False, whole_language_acceptance=False, implementations={})
    for impl in M.MODULES:
        group = dict(checks=[strip(p) for p in checks[impl]], check_processes=len(checks[impl]), negative_processes=1 if timing else 3,
            check_slices=sum(p["slices"] for p in checks[impl]), check_results=sum(p["results"] for p in checks[impl]), all_settings_restored=True)
        if timing:
            group.update(processes=[strip(p) for p in timed[impl]], timed_processes=7, diagnostic=diagnostic(timed[impl]))
        report["implementations"][impl] = group
    return report


def verify(folder, pin):
    O.pinned(folder, pin)
    report = analyze(folder)
    require(report == read(folder/"report.json"), "Exact read-only same-implementation control replay")
    O.pinned(folder, pin)
    return report


def run(source, folder, pin, timing=False):
    if timing:
        require(not subprocess.check_output(["git", "status", "--porcelain"], cwd=ROOT), "Committed clean protocol before one control batch")
        commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
        require(verify(source, pin)["phase"] == "preflight", "Frozen control preflight required")
        prep, prep_pin = source/"prepared", read(source/"plan.json")["prepared_sha256"]
    else:
        prep, prep_pin = source, pin
    prepared(prep, prep_pin)
    folder.mkdir(parents=True, exist_ok=False)
    shutil.copytree(prep, folder/"prepared")
    plan = dict(phase="time" if timing else "preflight", policy=policy(), recorded_directory=str(folder), prepared_sha256=prep_pin)
    if timing:
        shutil.copytree(source, folder/"preflight")
        plan.update(preflight_sha256=pin, protocol_commit=commit)
    save(folder/"plan.json", plan)
    T.snapshot(folder, "before.json")
    for impl in M.MODULES:
        shutil.copytree(folder/"prepared/inputs"/impl, folder/impl/"prepared/inputs")
    for index, profile, impl in schedule(timing):
        path = folder/impl/f"check-{index}-{profile}.bin"
        launch = invoke(path.parent/"prepared/inputs", impl, index, profile, path)
        B.parse(path, launch, path.parent, M.cases(), index, profile, True, implementation=impl)
        print("Completed control check", impl, index, profile, flush=True)
    for impl in M.MODULES:
        for profile in (["guarded"] if timing else list(O.PROFILES)):
            invoke(folder/impl/"prepared/inputs", impl, 0, profile, folder/impl/("wrong-"+profile+".bin"), True)
        if not timing:
            invoke(folder/impl/"prepared/inputs", impl, 0, "realtime", folder/impl/"invalid.bin")
    if timing:
        for index, _, impl in schedule(True):
            path = folder/impl/f"time-{index}.bin"
            launch = invoke(path.parent/"prepared/inputs", impl, index, "guarded", path, timing=True)
            B.parse(path, launch, path.parent, M.cases(), index, "guarded", False, implementation=impl)
            print("Completed control timed process", impl, index, flush=True)
    T.snapshot(folder, "after.json")
    prepared(prep, prep_pin)
    save(folder/"report.json", analyze(folder))
    save(folder/"manifest.json", B.S.inventory(folder))
    print("control_manifest_sha256", sha(folder/"manifest.json"), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["prepare", "preflight", "time", "verify"])
    parser.add_argument("paths", nargs="+", type=Path)
    parser.add_argument("--manifest-sha256", required=True)
    args = parser.parse_args()
    paths = [p.resolve() for p in args.paths]
    require(len(paths) == (1 if args.action == "verify" else 2), "Pinned source and new destination, or one replay path")
    if args.action == "prepare":
        prepare(*paths, args.manifest_sha256)
    elif args.action == "verify":
        report = verify(paths[0], args.manifest_sha256)
        print(json.dumps({k: v for k, v in report.items() if k != "implementations"}, indent=2))
    else:
        run(*paths, args.manifest_sha256, timing=args.action == "time")
