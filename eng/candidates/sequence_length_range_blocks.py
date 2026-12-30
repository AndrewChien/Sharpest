"""Prospective blocked sequence timings; restore the frozen prior preflight for historical use."""
import argparse
from collections import Counter, defaultdict
import datetime
import importlib.util
import json
import math
from pathlib import Path
import shutil
import statistics
import struct
import sys

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SPEC = importlib.util.spec_from_file_location("blocked_sequence_prior", HERE / "sequence_length_range_timing.py")
M = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(M)
S, G, O, T, PE = M.S, M.G, M.O, M.T, M.PE
require, sha, read, save = S.require, S.sha, S.read, S.save
BLOCKS = 6
ROW = struct.Struct("<5i4q2I")
SOURCES = M.SOURCES + ["eng/candidates/" + n for n in
    ["sequence_length_range_blocks.py", "SequenceLengthRangeBlockHost.rs", "test_sequence_length_range_blocks.py"]]
COMPARISONS = {name: (n, d, list(range(6))) for name, (n, d) in M.COMPARISONS.items()}
COMPARISONS.update({name+":"+phase: (n, d, pairs) for name, (n, d) in M.COMPARISONS.items() if name.endswith("-aa")
    for phase, pairs in [("early", [0, 1, 2]), ("late", [3, 4, 5])]})


def policy():
    p = M.policy()
    p.update(format="SEQR0297", footer="ENDR0297", blocks=BLOCKS, comparison_families=12,
        minimum_slice_ms=.05, minimum_window_ms=1,
        splitting="Each original logical-window budget C is split as floor(C*(b+1)/6)-floor(C*b/6). No extra or omitted calls. Every chunk call remains complete.",
        schedule="Within each stage and task, six blocks use original orders[(stage+block)%6], each immediately mirrored. Every role/position and directed adjacency occurs twice per stage/task. Original case shuffles and seven load orders retained.",
        checks="Reuse pinned prior42controls and preflight by identity; new14 normal/guarded blocked full checks,2 wrong expected,1 invalid profile. Before one formal7process batch,7 fresh guarded checks and1 wrong expected. Logical check budget128 split into6blocks.",
        statistic="Sum raw QPC ticks across all six blocks for each original logical sample/role, then median of six mirrored log ratios. Additional A/A early/late families use medians of stages0..2/3..5. Seven independent processes; all60 tasks equally weighted.",
        uncertainty="1716 exact multinomial compositions, weight7^7. Each tail .05/(2*61*12),732endpoints including phase A/A. Nominal bootstrap allocation, not exact coverage guarantee.",
        qualification="All raw slices>=0.05ms and six-block logical windows>=1ms; each case/aggregate interval of all nine full/early/late A/A families within[1/1.03,1.03]. No deletion, correction or retries; no automatic adoption.",
        storage="Every actual result and8guards checked per slice and stored as canonical lossless RLE. Raw QPC start/end, before/after brackets, counters, positions and all stage totals retained. Original16bit fold, not full element arrays. One output buffer<=64MiB.")
    return p


def portion(total, block):
    require(isinstance(total, int) and total >= BLOCKS and block in range(BLOCKS), "Positive fixed six-way budget")
    return total*(block+1)//BLOCKS-total*block//BLOCKS


def sequence(index, checking=False):
    require(index in range(7), "Seven fixed independent process indices")
    state = M.SEED+index
    for stage in range(1 if checking else 6):
        cases, state = T.shuffled(60, state)
        for ci in cases:
            orders = M.orders(index, ci)
            for block in range(BLOCKS):
                order = orders[(stage+block) % BLOCKS]
                for mirror in range(2):
                    for side in order if mirror == 0 else order[::-1]:
                        yield ci, 2*stage+mirror, block, side


def schedule_check(index):
    rows = list(sequence(index))
    require(len(rows) == len(set(rows)) == 25920, "Complete60x12x6x6 slice inventory")
    grouped = defaultdict(list)
    for ci, sample, block, side in rows:
        grouped[ci, sample//2, block, sample % 2].append(side)
    for ci in range(60):
        for stage in range(6):
            positions, adjacent = Counter(), Counter()
            for block in range(BLOCKS):
                first, second = [grouped[ci, stage, block, m] for m in range(2)]
                require(first == second[::-1], "Immediate exact mirror")
                for order in [first, second]:
                    positions.update((role, at) for at, role in enumerate(order))
                    adjacent.update(zip(order, order[1:]))
            require(len(positions) == 36 and set(positions.values()) == {2} and
                len(adjacent) == 30 and set(adjacent.values()) == {2}, "Every stage balances roles,positions and directed adjacency")
    return dict(slices=len(rows), logical_windows=4320, per_stage_role_position_count=2, per_stage_directed_adjacency_count=2)


def aggregate(records, rows, checking, frequency):
    samples = 2 if checking else 12
    expected = {(ci, s, b, k) for ci in range(60) for s in range(samples) for b in range(BLOCKS) for k in range(6)}
    keys = [(r["case"], r["sample"], r["block"], r["side"]) for r in records]
    require(len(keys) == len(set(keys)) and set(keys) == expected and frequency > 0, "Every original slice exactly once")
    ticks, calls = defaultdict(int), defaultdict(int)
    for r in records:
        total = 128 if checking else rows[r["case"]]["calls"]
        require(r["calls"] == portion(total, r["block"]), "Exact block budget, no rescaling")
        key = r["case"], r["sample"], r["side"]
        require(r["start"] <= r["finish"] and (checking or r["start"] < r["finish"]), "Uncorrected positive formal QPC slices")
        ticks[key] += r["finish"]-r["start"]
        calls[key] += r["calls"]
    require(all(calls[key] == (128 if checking else rows[key[0]]["calls"]) for key in ticks), "Original logical budgets preserved")
    return {key: value/frequency for key, value in ticks.items()}


def bounds(logs):
    require(len(logs) == 7 and all(math.isfinite(v) for v in logs), "Seven finite process logs")
    values = sorted((math.exp(sum(n*v for n, v in zip(counts, logs))/7), weight) for counts, weight in T.weights())
    tail = .05/(2*61*len(COMPARISONS))
    def quantile(rank):
        total = 0
        for value, weight in values:
            total += weight
            if total > rank:
                return value
        raise ValueError("Resample rank")
    return dict(ratio=math.exp(statistics.mean(logs)), lower=quantile(math.floor(tail*7**7)),
        upper=quantile(math.ceil((1-tail)*7**7)-1), process_logs=logs)


def summarize(processes, rows):
    require(len(processes) == 7 and len(rows) == 60, "Full process and task scope")
    output = {}
    for name, (n, d, pairs) in COMPARISONS.items():
        logs = [[statistics.median([(math.log(p[ci, 2*j, n])-math.log(p[ci, 2*j, d])+
            math.log(p[ci, 2*j+1, n])-math.log(p[ci, 2*j+1, d]))/2 for j in pairs]) for ci in range(60)] for p in processes]
        output[name] = dict(cases=[dict(name=c["name"], **bounds([p[ci] for p in logs])) for ci, c in enumerate(rows)],
            all=bounds([statistics.mean(p) for p in logs]))
    return output


def verdict(families, short_slices, short_windows):
    failed = [dict(comparison=name, **row) for name, family in families.items() if "-aa" in name
        for row in family["cases"]+[dict(name="all", **family["all"])] if row["lower"] < 1/1.03 or row["upper"] > 1.03]
    regression = [r for r in families["candidate/parent"]["cases"] if r["upper"] > 1.05]
    qualified = not failed and not short_slices and not short_windows
    rust = families["candidate/rust"]["all"]["upper"] <= 1.10
    parent = families["candidate/parent"]["all"]["upper"] <= 1 and not regression
    return dict(qualified=qualified, aa_failed=failed, short_slices=short_slices, short_windows=short_windows,
        parent_regressions=regression, rust_case_exceedances={name: [r for r in families[name]["cases"] if r["upper"] > 1.25]
            for name in ["candidate/rust", "parent/rust"]}, diagnostic_rust_gate=rust, diagnostic_parent_gate=parent,
        candidate_gate=qualified and rust and parent, adopted=False, production_change=False, whole_language_acceptance=False)


def role_files(implementation=None):
    require(implementation in [None, *M.MODULES], "Known implementation or original six-library carrier")
    return M.ROLE_FILES if implementation is None else [implementation+"-"+family+".dll" for _ in range(6) for family in ["lists", "arrays"]]


def arguments(inputs, index, mode, output, profile, negative=False, implementation=None):
    args = M.arguments(inputs, index, mode, output, profile, negative)
    args[1:13] = [str(inputs/n) for n in role_files(implementation)]
    return args


def module_layout(modules, output, implementation=None):
    files = role_files(implementation)
    require(len(modules) == 6 and all(len(m) == 2 for m in modules) and
        len({v["Base"] for m in modules for v in m}) == len(set(files)) and
        output > 0 and output % 4 == 0 and all(modules[i] == modules[i+1] for i in [0, 2, 4]),
        "Actual shared A/A modules and output")
    if implementation is not None:
        require(all(m == modules[0] for m in modules), "All six control roles share modules and exports")


def parse(path, launch, recorded, rows, index, profile, checking, *, implementation=None):
    inputs = path.parent/"prepared/inputs"
    files = role_files(implementation)
    labels = M.SIDES if implementation is None else [f"role-{i}" for i in range(6)]
    args = arguments(recorded/"prepared/inputs", index, "check" if checking else "time", recorded/path.name, profile, implementation=implementation)
    require([launch[k] for k in ["index", "profile", "command", "exit_code"]] == [index, profile, args, 0], "Actual blocked invocation")
    begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ["started_utc", "completed_utc"]]
    require(begin < end and launch["elapsed_seconds"] > 0 and 0 < launch["qpc_before"] < launch["qpc_after"] and launch["frequency"] > 0, "Actual launch clocks")
    images = {name: PE.image(inputs/name) for name in set(files)}
    host = PE.image(inputs/"host.exe")[0]
    records, short, total = [], [], 0
    with path.open("rb") as stream:
        require(G.exact(stream, 8) == (b"SEQR0297" if implementation is None else b"SEQC0311"), "Blocked binary magic")
        meta = G.object_record(stream)
        require([meta[k] for k in ["Carrier", "Index", "Testing", "Warmups", "Samples", "Blocks", "LoadOrder"]] ==
            ["Native", index, checking, 0 if checking else 2, 2 if checking else 12, BLOCKS, M.LOADS[index]], "Exact blocked protocol")
        require(meta["PID"] == launch["pid"] > 0 and meta["TID"] > 0 and meta["Frequency"] == launch["frequency"] and
            meta["Affinity"] == 4 and meta["Clr"] == [0, 0, 0], "Actual native identity,frequency,affinity")
        execution = meta["Execution"]
        require(set(execution) == {"Profile", "Original", "Applied"} and execution["Profile"] == profile, "Exact execution metadata")
        original, applied = execution["Original"], execution["Applied"]
        G.snapshot(original, original, None, launch)
        G.snapshot(applied, original, original, launch, profile, applied)
        require(meta["Creation"] == original["process_times"][0] and meta["TID"] == original["tid"] and
            meta["PreviousAffinity"] == original["settings"]["affinity"]["mask"] and
            applied["qpc"][1] <= meta["Start"] <= launch["qpc_after"], "Original identity and applied-before-start")
        require(meta["Host"] == args[0] and meta["HostBase"] > 0 and
            any(a <= meta["Loop"]-meta["HostBase"] < b for a, b in host), "Actual common blocked host loop")
        modules = meta["Modules"]
        module_layout(modules, meta["Output"], implementation)
        for side, pair in enumerate(modules):
            for family, library in enumerate(pair):
                image = images[files[2*side+family]]
                names = M.NAMES[:2] if family == 0 else M.NAMES[2:]
                require(library["Base"] > 0 and library["Path"] == str(recorded/"prepared/inputs"/files[2*side+family]) and
                    [a-library["Base"] for a in library["Exports"]] == [image[1][name] for name in names] and
                    all(any(a <= v-library["Base"] < b for a, b in image[0]) for v in library["Exports"]), "Actual loaded DLL and all export RVAs")
        previous, last = applied, meta["Start"]
        for ordinal, (ci, si, bi, ki) in enumerate(sequence(index, checking)):
            case, sample, block, side, calls, start, finish, tc, pc, first, last_cpu = ROW.unpack(G.exact(stream, ROW.size))
            c = rows[ci]
            require((case, sample, block, side, calls) == (ci, si, bi, ki, portion(128 if checking else c["calls"], bi)), "Exact slice inventory,order,budget")
            require(last <= start <= finish <= launch["qpc_after"] and (checking or start < finish) and min(tc, pc) >= 0 and first == last_cpu == 2, "Pinned monotonic raw slice")
            M.results(stream, c, calls)
            before, after = G.object_record(stream), G.object_record(stream)
            G.snapshot(before, original, previous, launch, profile, applied)
            G.snapshot(after, original, before, launch, profile, applied)
            require(last <= before["qpc"][0] <= before["qpc"][1] <= start <= finish <= after["qpc"][0], "Observations outside slice")
            accounting = G.accounting(start, finish, before, after, meta["Frequency"])
            require((tc, pc) == (accounting["thread_ticks"], accounting["process_ticks"]) and max(tc, pc)/1e7 <= launch["elapsed_seconds"]+.1, "Raw wider-bracket CPU accounting")
            records.append(dict(ordinal=ordinal, position=ordinal % 6, case=case, sample=sample, block=block, side=side, calls=calls,
                start=start, finish=finish, before_qpc=before["qpc"], after_qpc=after["qpc"], **accounting))
            total += calls
            if not checking and accounting["wall_ms"] < .05:
                short.append(dict(process=index, name=c["name"], sample=sample, block=block, side=labels[side], ms=accounting["wall_ms"]))
            previous, last = after, finish
        require(G.exact(stream, 8) == (b"ENDR0297" if implementation is None else b"ENDC0311"), "Completed blocked footer")
        count, finish, mask = struct.unpack("<IqQ", G.exact(stream, 20))
        restored = G.object_record(stream)
        G.snapshot(restored, original, previous, launch)
        require(count == len(records) and last <= restored["qpc"][0] <= restored["qpc"][1] <= finish <= launch["qpc_after"] and
            mask == meta["PreviousAffinity"] and restored["settings"] == original["settings"] and not stream.read(1), "Complete blocked inventory,actual restoration,EOF")
    times = aggregate(records, rows, checking, meta["Frequency"])
    short_windows = [dict(process=index, name=rows[ci]["name"], sample=s, side=labels[k], ms=t*1000)
        for (ci, s, k), t in times.items() if not checking and t < .001]
    stages = [dict(stage=j, per_role_seconds=[sum(r["finish"]-r["start"] for r in records if r["sample"]//2 == j and r["side"] == k)/meta["Frequency"]
        for k in range(6)]) for j in range(1 if checking else 6)]
    return dict(index=index, profile=profile, identity=[meta["PID"], meta["Creation"]], metadata=meta, slices=len(records), logical_windows=len(times),
        results=total, snapshots=2*len(records)+3, rows=records, stages=stages, times=times, short_slices=short, short_windows=short_windows)


def build_args(compiler, folder):
    args = M.build_args(compiler, folder)
    args[1] = str(folder/"source/eng/candidates/SequenceLengthRangeBlockHost.rs")
    args[args.index("--crate-name")+1] = "sequence_block_host"
    return args


def prepare(prior, folder, pin):
    baseline = M.verify(prior, pin)
    require(baseline["phase"] == "preflight" and baseline["controls_passed"], "Pinned original complete preflight")
    pp = read(prior/"plan.json")
    bp, _ = M.prepared(prior/"prepared", pp["prepared_sha256"])
    folder.mkdir(parents=True, exist_ok=False)
    shutil.copytree(prior, folder/"baseline")
    (folder/"inputs").mkdir()
    for name in SOURCES:
        target = folder/"source"/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT/name, target)
    for name in sorted(set(M.ROLE_FILES)) + ["inputs.bin", "wrong.bin"]:
        shutil.copy2(prior/"prepared/inputs"/name, folder/"inputs"/name)
    save(folder/"cases.json", M.cases())
    compiler = Path(bp["compiler"])
    require(sha(compiler) == bp["compiler_sha256"], "Original host compiler identity")
    save(folder/"plan.json", dict(policy=policy(), recorded_directory=str(folder), baseline_sha256=pin,
        sources=M.source_map(folder/"source"), compiler=str(compiler), compiler_sha256=sha(compiler),
        schedules=[schedule_check(i) for i in range(7)]))
    S.command(folder, build_args(compiler, folder), "host-build.log")
    require(sha(compiler) == bp["compiler_sha256"], "Host compiler unchanged")
    O.pinned(prior, pin)
    save(folder/"manifest.json", S.inventory(folder))
    prepared(folder, sha(folder/"manifest.json"))
    print("prepared_manifest_sha256", sha(folder/"manifest.json"), flush=True)


def prepared(folder, pin, current=True):
    O.pinned(folder, pin)
    plan = read(folder/"plan.json")
    require(plan["policy"] == policy() and set(plan["sources"]) == set(SOURCES) and
        plan["sources"] == M.source_map(folder/"source"), "Frozen full blocked protocol and dependencies")
    if current:
        require(all(sha(ROOT/n) == v for n, v in plan["sources"].items()), "Current blocked sources match frozen")
    prior = M.verify(folder/"baseline", plan["baseline_sha256"])
    require(prior["phase"] == "preflight" and prior["controls_passed"], "Reused full preflight and42controls")
    bp = read(folder/"baseline/prepared/plan.json")
    require(plan["compiler"] == bp["compiler"] and plan["compiler_sha256"] == bp["compiler_sha256"], "Same host compiler")
    require(all(sha(folder/"source"/n) == sha(folder/"baseline/prepared/source"/n) for n in M.SOURCES), "Unchanged validated dependencies")
    require(read(folder/"cases.json") == M.cases() and plan["schedules"] == [schedule_check(i) for i in range(7)], "All frozen cases and schedules")
    for name in sorted(set(M.ROLE_FILES)) + ["inputs.bin", "wrong.bin"]:
        require(sha(folder/"inputs"/name) == sha(folder/"baseline/prepared/inputs"/name), "Unchanged actual six libraries and budgets")
    command = read(folder/"host-build.log.command.json")
    require(command["command"] == build_args(plan["compiler"], Path(plan["recorded_directory"])) and command["exit_code"] == 0 and command["pid"] > 0, "Actual blocked host build")
    return plan, M.cases()


def negative(folder, recorded, profile, wrong=True):
    name = "wrong-"+profile+".bin" if wrong else "invalid.bin"
    M.negative_check(folder, recorded, 0, profile, name, wrong)
    if wrong:
        require(b"ENDR0297" not in (folder/name).read_bytes(), "Wrong result refused before blocked success footer")


def analyze(folder):
    plan = read(folder/"plan.json")
    recorded = Path(plan["recorded_directory"])
    require(plan["policy"] == policy() and plan["phase"] in ["preflight", "time"], "Exact prospective blocked phase")
    phase = plan["phase"]
    _, rows = prepared(folder/"prepared", plan["prepared_sha256"], False)
    if phase == "time":
        prior = verify(folder/"preflight", plan["preflight_sha256"])
        require(prior["phase"] == "preflight" and read(folder/"preflight/plan.json")["prepared_sha256"] == plan["prepared_sha256"], "Identical blocked preflight before formal batch")
    inventory = T.input_inventory(folder/"prepared/inputs")
    checks, timed, identities, last = [], [], set(), None
    schedule = [(i, p) for i in range(7) for p in (list(O.PROFILES) if i % 2 == 0 else list(reversed(O.PROFILES)))] if phase == "preflight" else [(i, "guarded") for i in range(7)]
    def collect(index, profile, checking):
        nonlocal last
        name = f"check-{index}-{profile}.bin" if checking else f"time-{index}.bin"
        launch = read(folder/Path(name).with_suffix(".launch.json"))
        begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ["started_utc", "completed_utc"]]
        require((last is None or last <= begin) and launch["inputs_before"] == launch["inputs_after"] == inventory, "Sequential processes and immutable actual inputs")
        last = end
        p = parse(folder/name, launch, recorded, rows, index, profile, checking)
        identity = tuple(p["identity"])
        require(identity not in identities, "Fresh blocked process identity")
        identities.add(identity)
        return p
    for i, p in schedule:
        checks.append(collect(i, p, True))
    for p in (list(O.PROFILES) if phase == "preflight" else ["guarded"]):
        negative(folder, recorded, p)
    if phase == "preflight":
        negative(folder, recorded, "realtime", False)
    else:
        for i in range(7):
            timed.append(collect(i, "guarded", False))
    strip = lambda p: {k: v for k, v in p.items() if k not in ["times", "short_slices", "short_windows"]}
    report = dict(phase=phase, reused_companion_processes=42, new_companion_processes=0, check_processes=len(checks),
        negative_processes=3 if phase == "preflight" else 1, check_slices=sum(p["slices"] for p in checks),
        check_logical_windows=sum(p["logical_windows"] for p in checks), check_results=sum(p["results"] for p in checks),
        all_settings_restored=True, new_language_tests=0, adopted=False, production_change=False, checks=[strip(p) for p in checks])
    if timed:
        family = summarize([p["times"] for p in timed], rows)
        report.update(timed_processes=7, slices=sum(p["slices"] for p in timed), logical_windows=sum(p["logical_windows"] for p in timed),
            results=sum(p["results"] for p in timed), snapshots=sum(p["snapshots"] for p in timed), families=family,
            verdict=verdict(family, [r for p in timed for r in p["short_slices"]], [r for p in timed for r in p["short_windows"]]),
            processes=[strip(p) for p in timed])
    return report


def verify(folder, pin):
    O.pinned(folder, pin)
    report = analyze(folder)
    require(report == read(folder/"report.json"), "Exact read-only blocked replay")
    O.pinned(folder, pin)
    return report


def run(source, folder, pin, timing=False):
    if timing:
        prior = verify(source, pin)
        require(prior["phase"] == "preflight", "Frozen blocked preflight before one formal batch")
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
    inputs = folder/"prepared/inputs"
    schedule = [(i, "guarded") for i in range(7)] if timing else [(i, p) for i in range(7) for p in (list(O.PROFILES) if i % 2 == 0 else list(reversed(O.PROFILES)))]
    for i, p in schedule:
        path = folder/f"check-{i}-{p}.bin"
        launch = M.invoke(inputs, i, p, path)
        parsed = parse(path, launch, folder, M.cases(), i, p, True)
        print("Completed blocked check", i, p, parsed["slices"], flush=True)
    for p in (["guarded"] if timing else list(O.PROFILES)):
        M.invoke(inputs, 0, p, folder/("wrong-"+p+".bin"), True)
    if not timing:
        M.invoke(inputs, 0, "realtime", folder/"invalid.bin")
    else:
        for i in range(7):
            path = folder/f"time-{i}.bin"
            launch = M.invoke(inputs, i, "guarded", path, mode="time")
            parsed = parse(path, launch, folder, M.cases(), i, "guarded", False)
            print("Completed blocked formal process", i, parsed["slices"], flush=True)
    T.snapshot(folder, "after.json")
    prepared(prep, prep_pin)
    save(folder/"report.json", analyze(folder))
    save(folder/"manifest.json", S.inventory(folder))
    print("batch_manifest_sha256", sha(folder/"manifest.json"), flush=True)


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("action", choices=["prepare", "preflight", "time", "verify"])
    p.add_argument("paths", nargs="+", type=Path)
    p.add_argument("--manifest-sha256", required=True)
    a = p.parse_args()
    paths = [path.resolve() for path in a.paths]
    require(len(paths) == (1 if a.action == "verify" else 2), "Source/new directory or one verification directory")
    if a.action == "prepare":
        prepare(*paths, a.manifest_sha256)
    elif a.action in ["preflight", "time"]:
        run(*paths, a.manifest_sha256, timing=a.action == "time")
    else:
        report = verify(paths[0], a.manifest_sha256)
        print(json.dumps({k: v for k, v in report.items() if k not in ["checks", "processes", "families"]}, indent=2))
