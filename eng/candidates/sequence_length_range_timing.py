"""Frozen complete-list/conversion timing; restore the validated input archive for historical use."""
import argparse
from collections import Counter
import datetime
import importlib.util
import json
import math
import os
from pathlib import Path
import shutil
import statistics
import struct
import subprocess
import sys
import time
import xml.etree.ElementTree as ET

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SPEC = importlib.util.spec_from_file_location("range_timing_guard", ROOT / "benchmarks/sequence-batches/guarded.py")
G = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(G)
S, O, T = G.S, G.O, G.T.T
H = S.load("range_timing_heap", HERE / "sequence_length_range_heap.py")
PE = S.load("range_timing_pe", ROOT / "benchmarks/writable-exports/hot_timing.py")
require, sha, read, save = S.require, S.sha, S.read, S.save
SOURCES = ["eng/candidates/" + name for name in ["sequence_length_range_timing.py", "SequenceLengthRangeTimingHost.rs",
    "test_sequence_length_range_timing.py", "sequence_length_range_heap.py", "build_sequence_length_range.py", "sequence-length-range.py"]]
SOURCES += ["benchmarks/sequence-batches/" + name for name in ["guarded.py", "candidate-timing.py", "timing.py", "study.py"]]
SOURCES += ["benchmarks/fastenshtein/execution-observer/" + name for name in O.SOURCES]
SOURCES += ["eng/verify-stack-probes.py", "benchmarks/writable-exports/hot_timing.py"]
NAMES = ["prefix", "grow", "full", "spare", "entries"]
MODULES = ["parent", "candidate", "rust"]
SIDES = [name + "-" + role for name in MODULES for role in ["a", "b"]]
ROLE_FILES = [name + "-" + family + ".dll" for name in MODULES for _ in range(2) for family in ["lists", "arrays"]]
LOADS = [[(i+j) % 6 for j in range(6)] for i in range(6)] + [[5, 4, 3, 2, 1, 0]]
SEED, COUNT = 0x2940AA10, 60
ROW = struct.Struct("<4i4q2I")
COMPARISONS = {"parent-aa": (1, 0), "candidate-aa": (3, 2), "rust-aa": (5, 4),
    "candidate/parent": (2, 0), "candidate/rust": (2, 4), "parent/rust": (0, 4)}


def policy():
    return dict(revision=1, format="SEQR0294", footer="ENDR0294", primary="Rust", processes=7,
        cases=COUNT, samples=12, warmups=2, endpoints_per_family=61, comparison_families=6, seed=SEED,
        load_orders=LOADS, minimum_window_ms=1, aa_factor=1.03,
        calls="max(64,262144//(initialized+1)); initialized=count for grow/full, min(count,seed&15) otherwise. Fixed before timing; no adaptive budgets or retries.",
        tasks="Five complete exports x counts[0,1,2,17,257,4096] x seeds[0,15], all60 equally weighted, including zero/early-return cases.",
        roles="Parent/candidate/Rust, each with list and array DLLs. A/B uses identical paths, HMODULEs and all five export addresses. One common indirect native loop; six actual DLLs remain distinct.",
        schedule="Six relabeled/reordered/reversed rotations of [0,1,5,2,4,3], each mirrored. Every role/position and directed adjacency twice. Seventh loading order reversed; all seven loads are not fully balanced.",
        checks="42 unchanged busy/sleep/competition companions;14 full checks normal/guarded,2 wrong expected,1 invalid profile. Before one formal7process batch,7 fresh guarded checks and1 wrong expected. Checks128calls,2samples,0warmups.",
        statistic="Per process/case median of six mirrored log ratios, then geometric mean across seven independent processes; aggregate equally weights all60cases.",
        uncertainty="1716 exact multinomial compositions, total weight7^7. Each tail .05/(2*61*6); nominal bootstrap Bonferroni allocation, not guaranteed exact coverage.",
        qualification="All windows>=1ms; every case and aggregate interval of all three A/A families within[1/1.03,1.03]. Any failure makes every speed comparison diagnostic only.",
        candidate_gate="Qualified; candidate/Rust aggregate upper<=1.10; candidate/parent aggregate upper<=1 and each case upper<=1.05. Disclose every Rust case upper>1.25. No automatic adoption.",
        storage="Every actual integer result and eight guards checked, lossless RLE outside windows. Results are original16bit folds, not full element arrays. One result buffer<=64MiB; input reread after work.",
        execution="Unchanged execution.rs; CPU2, own process/thread only. Raw settings/counters before and after every window; actual restoration before success footer. Signed CPU gaps retained without correction.",
        scope="Complete calls include allocation, initialization, recursion, conversion, drops, free and output writes. Reset,warmup,validation,snapshots,RLE,I/O excluded. Prior correctness/resources reused by identity. No new GC,process-memory,compile-speed or whole-language acceptance.")


def cases():
    rows = []
    for export, name in enumerate(NAMES):
        for count in [0, 1, 2, 17, 257, 4096]:
            for seed in [0, 15]:
                initialized = count if name in ["grow", "full"] else min(count, seed & 15)
                rows.append(dict(name=f"{name}-{count}-{seed}", export=export, count=count, seed=seed,
                    calls=max(64, 262144 // (initialized+1)), expected=H.expected(name, count, seed)))
    require(len(rows) == COUNT, "All five complete task families")
    return rows


def bundle(wrong=False):
    data = bytearray(struct.pack("<i", COUNT) + b"".join(struct.pack("<5i", *[c[key] for key in
        ["export", "count", "seed", "calls", "expected"]]) for c in cases()))
    if wrong:
        struct.pack_into("<i", data, 20, cases()[0]["expected"] ^ 1)
    return bytes(data)


def orders(index, case):
    basis = [tuple((v+r) % 6 for v in [0, 1, 5, 2, 4, 3]) for r in range(6)]
    labels, state = T.shuffled(6, (SEED+index*COUNT+case) ^ 0x9E3779B9)
    pairs, state = T.shuffled(6, state)
    rows = []
    for pair in pairs:
        state = (1664525*state+1013904223) & 0xffffffff
        values = tuple(labels[r] for r in basis[pair])
        rows.append(values[::-1] if state >> 31 else values)
    return rows


def sequence(index, checking=False):
    require(index in range(7), "Seven independent process indices")
    state = SEED+index
    for pair in range(1 if checking else 6):
        rows, state = T.shuffled(COUNT, state)
        for case in rows:
            sides = orders(index, case)[pair]
            for mirror in range(2):
                for side in sides if mirror == 0 else sides[::-1]:
                    yield case, 2*pair+mirror, side


def schedule_check(index):
    rows = list(sequence(index))
    require(len(rows) == len(set(rows)) == COUNT*12*6, "Complete60x12x6 inventory")
    groups = {}
    for case, sample, side in rows:
        groups.setdefault((case, sample), []).append(side)
    for case in range(COUNT):
        sets = [tuple(groups[case, sample]) for sample in range(12)]
        require(len(set(sets)) == 6 and all(sets.count(v) == 2 for v in set(sets)) and
            all(sets[s] == sets[s+1][::-1] for s in range(0, 12, 2)), "Six orders twice, exact mirrors")
        positions, adjacency = Counter(), Counter()
        for roles in sets:
            positions.update((role, pos) for pos, role in enumerate(roles))
            adjacency.update(zip(roles, roles[1:]))
        require(len(positions) == 36 and set(positions.values()) == {2} and
            len(adjacency) == 30 and set(adjacency.values()) == {2}, "Balanced positions and directed adjacency")
    return dict(windows=len(rows), role_position_count=2, directed_adjacency_count=2)


def bounds(logs):
    require(len(logs) == 7 and all(math.isfinite(v) for v in logs), "Seven finite process log ratios")
    values = sorted((math.exp(sum(n*v for n, v in zip(p, logs))/7), w) for p, w in T.weights())
    def quantile(rank):
        total = 0
        for value, weight in values:
            total += weight
            if total > rank:
                return value
        raise ValueError("Bootstrap rank")
    tail = .05/(2*61*6)
    return dict(ratio=math.exp(statistics.mean(logs)), lower=quantile(math.floor(tail*7**7)),
        upper=quantile(math.ceil((1-tail)*7**7)-1), process_logs=logs)


def summarize(processes, rows):
    families = {}
    for name, (n, d) in COMPARISONS.items():
        logs = [[statistics.median([(math.log(p[c, 2*j, n])-math.log(p[c, 2*j, d])+
            math.log(p[c, 2*j+1, n])-math.log(p[c, 2*j+1, d]))/2 for j in range(6)])
            for c in range(COUNT)] for p in processes]
        families[name] = dict(cases=[dict(name=c["name"], **bounds([p[i] for p in logs]))
            for i, c in enumerate(rows)], all=bounds([statistics.mean(p) for p in logs]))
    return families


def verdict(families, short):
    aa = [dict(comparison=k, **row) for k, f in families.items() if k.endswith("-aa")
        for row in f["cases"]+[dict(name="all", **f["all"])] if row["lower"] < 1/1.03 or row["upper"] > 1.03]
    regression = [row for row in families["candidate/parent"]["cases"] if row["upper"] > 1.05]
    qualified = not aa and not short
    rust = families["candidate/rust"]["all"]["upper"] <= 1.10
    parent = families["candidate/parent"]["all"]["upper"] <= 1 and not regression
    return dict(qualified=qualified, aa_failed=aa, short_windows=short, parent_regressions=regression,
        rust_case_exceedances={k: [r for r in families[k]["cases"] if r["upper"] > 1.25]
            for k in ["candidate/rust", "parent/rust"]}, diagnostic_rust_gate=rust,
        diagnostic_parent_gate=parent, candidate_gate=qualified and rust and parent,
        adopted=False, production_change=False, whole_language_acceptance=False)


def arguments(inputs, index, mode, output, profile, negative=False):
    return list(map(str, [inputs/"host.exe", *[inputs/n for n in ROLE_FILES],
        inputs/("wrong.bin" if negative else "inputs.bin"), index, mode, output, profile]))


def results(stream, case, calls):
    require(struct.unpack("<I", G.exact(stream, 4))[0] == 1 and
        struct.unpack("<iI", G.exact(stream, 8)) == (case["expected"], calls), "Every actual result in canonical lossless RLE")
    require(struct.unpack("<8i", G.exact(stream, 32)) == (0x5A5A5A5A,)*8, "All eight guards")


def parse(path, launch, recorded, rows, index, profile, checking):
    inputs = path.parent/"prepared/inputs"
    args = arguments(recorded/"prepared/inputs", index, "check" if checking else "time", recorded/path.name, profile)
    require([launch[k] for k in ["index", "profile", "command", "exit_code"]] == [index, profile, args, 0], "Actual native invocation")
    begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ["started_utc", "completed_utc"]]
    require(begin < end and launch["elapsed_seconds"] > 0 and 0 < launch["qpc_before"] < launch["qpc_after"] and launch["frequency"] > 0, "Actual launch clocks")
    images = {name: PE.image(inputs/name) for name in set(ROLE_FILES)}
    host = PE.image(inputs/"host.exe")[0]
    records, times, short, total = [], {}, [], 0
    with path.open("rb") as stream:
        require(G.exact(stream, 8) == b"SEQR0294", "Sequence range binary magic")
        meta = G.object_record(stream)
        require([meta[k] for k in ["Carrier", "Index", "Testing", "Warmups", "Samples", "LoadOrder"]] ==
            ["Native", index, checking, 0 if checking else 2, 2 if checking else 12, LOADS[index]], "Exact native protocol")
        require(meta["PID"] == launch["pid"] > 0 and meta["TID"] > 0 and meta["Frequency"] == launch["frequency"] and
            meta["Affinity"] == 4 and meta["Clr"] == [0, 0, 0], "Actual native identity/frequency/affinity")
        execution = meta["Execution"]
        require(set(execution) == {"Profile", "Original", "Applied"} and execution["Profile"] == profile, "Exact execution metadata")
        original, applied = execution["Original"], execution["Applied"]
        G.snapshot(original, original, None, launch)
        G.snapshot(applied, original, original, launch, profile, applied)
        require(meta["Creation"] == original["process_times"][0] and meta["TID"] == original["tid"] and
            meta["PreviousAffinity"] == original["settings"]["affinity"]["mask"] and
            applied["qpc"][1] <= meta["Start"] <= launch["qpc_after"], "Original identity and applied-before-start")
        require(meta["Host"] == args[0] and meta["HostBase"] > 0 and
            any(a <= meta["Loop"]-meta["HostBase"] < b for a, b in host), "Actual common host loop")
        modules = meta["Modules"]
        require(len(modules) == 6 and all(len(m) == 2 for m in modules) and
            len({library["Base"] for m in modules for library in m}) == 6 and
            meta["Output"] > 0 and meta["Output"] % 4 == 0, "Six roles,six actual libraries,aligned output")
        require(all(modules[i] == modules[i+1] for i in [0, 2, 4]), "Each A/A shares paths,HMODULEs,exports")
        for side, pair in enumerate(modules):
            for family, library in enumerate(pair):
                image = images[ROLE_FILES[2*side+family]]
                names = NAMES[:2] if family == 0 else NAMES[2:]
                addresses = library["Exports"]
                require(library["Base"] > 0 and library["Path"] == str(recorded/"prepared/inputs"/ROLE_FILES[2*side+family]) and
                    [address-library["Base"] for address in addresses] == [image[1][name] for name in names] and
                    all(any(a <= address-library["Base"] < b for a, b in image[0]) for address in addresses), "Actual loaded DLL and all export RVAs")
        previous, last = applied, meta["Start"]
        for ci, si, ki in sequence(index, checking):
            case, sample, side, calls, start, finish, tc, pc, first, last_cpu = ROW.unpack(G.exact(stream, ROW.size))
            c = rows[ci]
            require((case, sample, side, calls) == (ci, si, ki, 128 if checking else c["calls"]), "Exact inventory/order/budget")
            require(last <= start <= finish <= launch["qpc_after"] and (checking or start < finish) and
                min(tc, pc) >= 0 and first == last_cpu == 2, "Pinned monotonic complete window")
            results(stream, c, calls)
            before, after = G.object_record(stream), G.object_record(stream)
            G.snapshot(before, original, previous, launch, profile, applied)
            G.snapshot(after, original, before, launch, profile, applied)
            require(last <= before["qpc"][0] <= before["qpc"][1] <= start <= finish <= after["qpc"][0], "Observations outside window")
            row = G.accounting(start, finish, before, after, meta["Frequency"])
            require((tc, pc) == (row["thread_ticks"], row["process_ticks"]) and
                max(tc, pc)/1e7 <= launch["elapsed_seconds"]+.1, "Raw CPU counters match wider snapshot bracket")
            records.append(dict(case=case, sample=sample, side=side, calls=calls, **row))
            times[case, sample, side] = (finish-start)/meta["Frequency"]
            total += calls
            if not checking and row["wall_ms"] < 1:
                short.append(dict(process=index, name=c["name"], sample=sample, side=SIDES[side], ms=row["wall_ms"]))
            previous, last = after, finish
        require(G.exact(stream, 8) == b"ENDR0294", "Completed footer")
        count, finish, mask = struct.unpack("<IqQ", G.exact(stream, 20))
        restored = G.object_record(stream)
        G.snapshot(restored, original, previous, launch)
        require(count == len(records) and last <= restored["qpc"][0] <= restored["qpc"][1] <= finish <= launch["qpc_after"] and
            mask == meta["PreviousAffinity"] and restored["settings"] == original["settings"] and not stream.read(1), "Complete inventory,actual restoration,EOF")
    return dict(index=index, profile=profile, identity=[meta["PID"], meta["Creation"]], windows=len(records), results=total,
        snapshots=2*len(records)+3, rows=records, times=times, short=short)


def source_map(folder):
    return {p.relative_to(folder).as_posix(): sha(p) for p in sorted(folder.rglob("*")) if p.is_file()}


def build_args(compiler, folder):
    return list(map(str, [compiler, folder/"source/eng/candidates/SequenceLengthRangeTimingHost.rs", "--edition=2024",
        "--target", "x86_64-pc-windows-msvc", "-D", "warnings", "-C", "opt-level=2", "-C", "panic=abort",
        "-C", "codegen-units=1", "-C", "target-cpu=x86-64", "--emit=link,asm", "--crate-name", "sequence_range_host", "-o", folder/"inputs/host.exe"]))


def original_gate(folder):
    gate = read(folder/"gate-01/full-gate-report.json")
    trx = folder/"gate-01/workspace/tests/Sharpest.Compiler.Tests/TestResults/sharpest.trx"
    require(sha(trx) == gate["trx_sha256"], "Original complete language TRX identity")
    tree = ET.parse(trx)
    ns = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
    results = tree.findall("t:Results/t:UnitTestResult", ns)
    baseline = read(folder/"validation/baseline-tests.json")
    production = Counter(row.attrib["testName"] for row in results if row.attrib["testName"].split(".")[3] != "SequenceLengthRangeCandidateTests")
    require(production == Counter(baseline["production_tests"]) and sum(production.values()) == 17127 and
        len(results) == 17132 and all(row.attrib["outcome"] == "Passed" for row in results), "Complete prior production and candidate cases")
    require(gate["runtime"] == "10.0.10" and len(gate["examples"]) == 81 and
        read(folder/"gate-01/full-gate.log.command.json")["exit_code"] == 0, "Prior full gate runtime,examples,terminal success")
    return gate


def prepare(origin, folder, digest):
    require(os.name == "nt", "Windows native protocol")
    O.pinned(origin, digest)
    gate = original_gate(origin)
    resources = {kind: H.verify(origin/name) for kind, name in [("lists", "list-heap-02"), ("arrays", "array-heap-02")]}
    baseline = read(origin/"validation/baseline-tests.json")
    require(all(sha(ROOT/name) == value for name, value in baseline["production_source"].items()), "Production source/test unchanged from validated parent")
    require(all(sha(ROOT/name) == value for name, value in read(origin/"validation/source-identity.json").items()), "Validated candidate tools unchanged")
    folder.mkdir(parents=True, exist_ok=False)
    (folder/"inputs").mkdir()
    source = folder/"source"
    for name in SOURCES:
        target = source/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT/name, target)
    selected = ["manifest.json", "gate-01/full-gate-report.json", "gate-01/full-gate.log.command.json", "gate-01/origin.json",
        "gate-01/actual.json", "modules-01/compiler.json", "modules-01/into-array/release/actual.json",
        "gate-01/workspace/tests/Sharpest.Compiler.Tests/TestResults/sharpest.trx",
        "validation/baseline-tests.json", "validation/source-identity.json", "validation/full-gate-audit.json"]
    selected += [p.relative_to(origin).as_posix() for name in ["list-heap-02", "array-heap-02"] for p in (origin/name).rglob("*") if p.is_file()]
    for name in selected:
        target = folder/"origin"/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(origin/name, target)
    for kind, name in [("lists", "list-heap-02"), ("arrays", "array-heap-02")]:
        for module in MODULES:
            shutil.copy2(origin/name/"libraries"/(module+"-o2.dll"), folder/"inputs"/(module+"-"+kind+".dll"))
    save(folder/"cases.json", cases())
    for wrong, name in [(False, "inputs.bin"), (True, "wrong.bin")]:
        (folder/"inputs"/name).write_bytes(bundle(wrong))
    compiler = Path(subprocess.check_output(["rustup", "which", "rustc"], text=True).strip())
    version = subprocess.check_output([compiler, "-vV"], text=True)
    require("host: x86_64-pc-windows-msvc" in version, "Explicit Win64 Rust compiler")
    O.prepare(folder/"controls-prepared")
    save(folder/"plan.json", dict(policy=policy(), recorded_directory=str(folder), sources=source_map(source), origin=str(origin),
        origin_sha256=digest, origin_selection=sorted(selected), resources=resources, compiler=str(compiler), compiler_sha256=sha(compiler),
        rustc_version=version, controls_sha256=sha(folder/"controls-prepared/manifest.json"), schedules=[schedule_check(i) for i in range(7)],
        reused_language_trx_sha256=gate["trx_sha256"]))
    S.command(folder, build_args(compiler, folder), "host-build.log")
    require(sha(compiler) == read(folder/"plan.json")["compiler_sha256"], "Stable host compiler")
    O.pinned(origin, digest)
    save(folder/"manifest.json", S.inventory(folder))
    prepared(folder, sha(folder/"manifest.json"))
    print("prepared_manifest_sha256", sha(folder/"manifest.json"), flush=True)


def prepared(folder, digest, current=True):
    O.pinned(folder, digest)
    plan = read(folder/"plan.json")
    require(plan["policy"] == policy() and plan["sources"] == source_map(folder/"source") and set(plan["sources"]) == set(SOURCES), "Full frozen prospective protocol and dependencies")
    if current:
        require(all(sha(ROOT/name) == value for name, value in plan["sources"].items()), "Current sources match frozen protocol")
    require(plan["schedules"] == [schedule_check(i) for i in range(7)] and read(folder/"cases.json") == cases(), "Frozen complete schedules and cases")
    require(all((folder/"inputs"/name).read_bytes() == bundle(wrong) for name, wrong in [("inputs.bin", False), ("wrong.bin", True)]), "Exact valid and wrong-result inputs")
    evidence = folder/"origin"
    require(sha(evidence/"manifest.json") == plan["origin_sha256"] and set(source_map(evidence)) == set(plan["origin_selection"]), "Pinned original selected inventory")
    manifest = read(evidence/"manifest.json")
    require(all(sha(evidence/name) == manifest[name] for name in plan["origin_selection"] if name != "manifest.json"), "Selected original bytes")
    gate = original_gate(evidence)
    require(gate["trx_sha256"] == plan["reused_language_trx_sha256"] and
        read(evidence/"modules-01/compiler.json")["sha256"]["candidate"] == gate["compiler_assemblies"]["Sharpest.Compiler.dll"], "Same candidate compiler for lists and arrays")
    for kind, name, actual in [("lists", "list-heap-02", "gate-01/actual.json"), ("arrays", "array-heap-02", "modules-01/into-array/release/actual.json")]:
        require(H.verify(evidence/name) == plan["resources"][kind], "Prior complete calibrated heap observations")
        provenance = read(evidence/name/"input-libraries.json")
        require(provenance["actual_sha256"] == sha(evidence/actual), "Observed libraries came from the declared builds")
        for module in MODULES:
            require(sha(folder/"inputs"/(module+"-"+kind+".dll")) == sha(evidence/name/"libraries"/(module+"-o2.dll")) ==
                read(evidence/actual)["libraries"][module][".dll"], "Actual validated six binary identities")
    recorded = Path(plan["recorded_directory"])
    build = read(folder/"host-build.log.command.json")
    require(build["command"] == build_args(plan["compiler"], recorded) and build["exit_code"] == 0 and build["pid"] > 0, "Actual native host build")
    O.prepared(folder/"controls-prepared", plan["controls_sha256"], current)
    require(all(sha(folder/"source/benchmarks/fastenshtein/execution-observer"/name) == sha(folder/"controls-prepared/source"/name)
        for name in O.SOURCES), "Identical guard and observer dependencies")
    return plan, cases()


def invoke(inputs,index,profile,path,negative=False,mode='check'):
    args=arguments(inputs,index,mode,path,profile,negative);before=T.input_inventory(inputs)
    started=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter();qpc=T.qpc()
    with path.with_suffix('.log').open('xb') as log:
        process=subprocess.Popen(args,stdout=log,stderr=subprocess.STDOUT,cwd=S.ROOT);code=process.wait()
    record=dict(index=index,profile=profile,command=args,pid=process.pid,exit_code=code,started_utc=started,
        completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick,
        qpc_before=qpc,qpc_after=T.qpc(),frequency=T.frequency(),inputs_before=before,inputs_after=T.input_inventory(inputs))
    save(path.with_suffix('.launch.json'),record);require(before==record['inputs_after'],'Stable actual input inventory')
    require(code!=0 if negative or profile not in O.PROFILES else code==0,'Native failure; preserve batch without retry');return record


def negative_check(folder,recorded,index,profile,name,wrong=True):
    path=folder/name;launch=read(path.with_suffix('.launch.json'));inputs=folder/'prepared/inputs';inventory=T.input_inventory(inputs)
    require(launch['command']==arguments(recorded/'prepared/inputs',index,'check',recorded/name,profile,wrong) and launch['index']==index and
            launch['profile']==profile and launch['pid']>0 and launch['exit_code']!=0 and launch['inputs_before']==launch['inputs_after']==inventory,'Actual negative invocation')
    message='Every logical result must match' if wrong else 'Expected normal or guarded profile'
    require(message in path.with_suffix('.log').read_text(encoding='utf-8',errors='replace'),'Actual refusal reason')
    if wrong:require(path.exists() and b'ENDR0294' not in path.read_bytes(),'Wrong result refused before success footer')
    else:require(not path.exists(),'Invalid profile refused before output creation')


def analyze(folder):
    plan=read(folder/'plan.json');recorded=Path(plan['recorded_directory']);phase=plan['phase']
    prep,rows=prepared(folder/'prepared',plan['prepared_sha256'],False)
    require(plan['policy']==policy() and phase in ['preflight','time'],'Exact prospective run policy')
    if phase=='preflight':
        control_digest=read(folder/'controls-link.json')['manifest_sha256'];controls=O.verify(folder/'controls',control_digest)
        require(read(folder/'controls/plan.json')['prepared_sha256']==prep['controls_sha256'] and controls['controls_passed'],'Complete unchanged companion controls')
        schedule=[(i,p) for i in range(7) for p in (list(O.PROFILES) if i%2==0 else list(reversed(O.PROFILES)))]
    else:
        preflight=verify(folder/'preflight',plan['preflight_sha256'])
        require(preflight['controls_passed'] and read(folder/'preflight/plan.json')['prepared_sha256']==plan['prepared_sha256'],'Same complete preflight prerequisite')
        schedule=[(i,'guarded') for i in range(7)]
    checks=[];timed=[];identities=set();last=None;inventory=T.input_inventory(folder/'prepared/inputs')
    def collect(index,profile,checking):
        nonlocal last
        path=folder/(f'check-{index}-{profile}.bin' if checking else f'time-{index}.bin');launch=read(path.with_suffix('.launch.json'))
        begin,end=[datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']]
        require((last is None or last<=begin) and launch['inputs_before']==launch['inputs_after']==inventory,'Sequential actual processes and immutable inputs');last=end
        parsed=parse(path,launch,recorded,rows,index,profile,checking);identity=tuple(parsed['identity'])
        require(identity not in identities,'Independent native process identity');identities.add(identity);return parsed
    for i,p in schedule:checks.append(collect(i,p,True))
    for p in (list(O.PROFILES) if phase=='preflight' else ['guarded']):negative_check(folder,recorded,0,p,'wrong-'+p+'.bin')
    if phase=='preflight':negative_check(folder,recorded,0,'realtime','invalid.bin',False)
    else:
        for i in range(7):timed.append(collect(i,'guarded',False))
    report=dict(phase=phase,controls_passed=True,companion_processes=42,check_processes=len(checks),negative_processes=3 if phase=='preflight' else 1,
                check_windows=sum(p['windows'] for p in checks),check_results=sum(p['results'] for p in checks),all_settings_restored=True,
                prior_language_tests_reused=17132,new_language_tests=0,adopted=False,production_change=False)
    report['checks']=[{k:v for k,v in p.items() if k not in ['times','short']} for p in checks]
    if timed:
        families=summarize([p['times'] for p in timed],rows);short=[r for p in timed for r in p['short']]
        report.update(timed_processes=7,windows=sum(p['windows'] for p in timed),results=sum(p['results'] for p in timed),
                      snapshots=sum(p['snapshots'] for p in timed),families=families,verdict=verdict(families,short),
                      processes=[{k:v for k,v in p.items() if k not in ['times','short']} for p in timed])
    return report


def verify(folder,digest):
    O.pinned(folder,digest);report=analyze(folder);require(report==read(folder/'report.json'),'Exact read-only replay report');O.pinned(folder,digest);return report


def run(preparation,folder,digest,timing=False):
    if timing:
        prior=verify(preparation,digest);require(prior['phase']=='preflight' and prior['controls_passed'],'Complete successful preflight before one formal batch')
        prepared_path=preparation/'prepared';prepared_digest=read(preparation/'plan.json')['prepared_sha256']
    else:prepared_path=preparation;prepared_digest=digest
    prep,rows=prepared(prepared_path,prepared_digest);folder.mkdir(parents=True,exist_ok=False)
    shutil.copytree(prepared_path,folder/'prepared')
    plan=dict(phase='time' if timing else 'preflight',policy=policy(),prepared_sha256=prepared_digest,recorded_directory=str(folder))
    if timing:shutil.copytree(preparation,folder/'preflight');plan['preflight_sha256']=digest
    save(folder/'plan.json',plan);T.snapshot(folder,'before.json')
    if not timing:
        O.run(folder/'prepared/controls-prepared',folder/'controls',prep['controls_sha256'])
        controls_digest=sha(folder/'controls/manifest.json');save(folder/'controls-link.json',dict(manifest_sha256=controls_digest))
        require(O.verify(folder/'controls',controls_digest)['controls_passed'],'Companion controls failed; preserve batch,no retry')
    schedule=[(i,'guarded') for i in range(7)] if timing else [(i,p) for i in range(7) for p in (list(O.PROFILES) if i%2==0 else list(reversed(O.PROFILES)))]
    inputs=folder/'prepared/inputs'
    for i,p in schedule:
        path=folder/f'check-{i}-{p}.bin';launch=invoke(inputs,i,p,path);parsed=parse(path,launch,folder,rows,i,p,True)
        print('Completed sequence check',i,p,parsed['windows'],flush=True)
    for p in (['guarded'] if timing else list(O.PROFILES)):invoke(inputs,0,p,folder/('wrong-'+p+'.bin'),True)
    if not timing:invoke(inputs,0,'realtime',folder/'invalid.bin')
    else:
        for i in range(7):
            path=folder/f'time-{i}.bin';launch=invoke(inputs,i,'guarded',path,mode='time');parsed=parse(path,launch,folder,rows,i,'guarded',False)
            print('Completed formal sequence process',i,parsed['windows'],'windows',flush=True)
    T.snapshot(folder,'after.json');prepared(prepared_path,prepared_digest)
    save(folder/'report.json',analyze(folder));save(folder/'manifest.json',S.inventory(folder));print('batch_manifest_sha256',sha(folder/'manifest.json'),flush=True)




if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["prepare", "preflight", "time", "verify"])
    parser.add_argument("paths", nargs="+", type=Path)
    parser.add_argument("--manifest-sha256", required=True)
    args = parser.parse_args()
    paths = [path.resolve() for path in args.paths]
    require(len(paths) == (1 if args.action == "verify" else 2), "Source/new directory or one verify directory")
    if args.action == "prepare":
        prepare(*paths, args.manifest_sha256)
    elif args.action in ["preflight", "time"]:
        run(*paths, args.manifest_sha256, timing=args.action == "time")
    else:
        value = verify(paths[0], args.manifest_sha256)
        print(json.dumps({k: v for k, v in value.items() if k not in ["processes", "checks", "families"]}, ensure_ascii=False, indent=2))
