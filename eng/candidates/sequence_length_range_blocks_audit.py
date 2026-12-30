"""Independent standard-library audit of SEQR0297; no compiler or target execution."""
from collections import defaultdict
import argparse
import datetime
import itertools
import json
import math
from pathlib import Path
import statistics
import struct

import sequence_length_range_audit as A


def schedule(index, checking):
    A.need(index in range(7), "Seven formal process indices")
    state = 0x2940AA10+index
    for stage in range(1 if checking else 6):
        cases, state = A.permutation(60, state)
        for ci in cases:
            labels, initial = A.permutation(6, (0x2940AA10+60*index+ci)^0x9E3779B9)
            rotations, initial = A.permutation(6, initial)
            for block in range(6):
                at = (stage+block) % 6
                other = initial
                for _ in range(at+1):
                    other = (other*1664525+1013904223) % 2**32
                forward = [labels[(v+rotations[at]) % 6] for v in [0, 1, 5, 2, 4, 3]]
                if other >= 2**31:
                    forward.reverse()
                for mirror, sides in enumerate([forward, forward[::-1]]):
                    for side in sides:
                        yield ci, 2*stage+mirror, block, side


def logical(records, cases, checking, frequency):
    A.need(len(records) == (4320 if checking else 25920) and frequency > 0, "Complete slice population")
    groups = defaultdict(dict)
    for r in records:
        ci, sample, block, side = [r[k] for k in ["case", "sample", "block", "side"]]
        A.need(ci in range(60) and sample in range(2 if checking else 12) and block in range(6) and side in range(6), "Legal slice identity")
        total = 128 if checking else cases[ci]["calls"]
        quotient, remainder = divmod(total, 6)
        expected = quotient+((block+1)*remainder//6-block*remainder//6)
        A.need(r["calls"] == expected and r["start"] <= r["finish"] and (checking or r["start"] < r["finish"]), "Independent quotient budget and raw QPC")
        key = ci, sample, side
        A.need(block not in groups[key], "No duplicate block")
        groups[key][block] = r
    A.need(len(groups) == (720 if checking else 4320), "Every logical sample")
    result = {}
    for key, blocks in groups.items():
        A.need(set(blocks) == set(range(6)), "Every block of each logical sample")
        A.need(sum(r["calls"] for r in blocks.values()) == (128 if checking else cases[key[0]]["calls"]), "Original full call budget")
        result[key] = sum(r["finish"]-r["start"] for r in blocks.values())/frequency
    return result


def binary(folder, name, index, profile, checking, cases, saved):
    launch = A.read(folder/Path(name).with_suffix(".launch.json"))
    root = Path(A.read(folder/"plan.json")["recorded_directory"])
    inputs = folder/"prepared/inputs"
    files = [n+"-"+family+".dll" for n in ["parent", "candidate", "rust"] for _ in range(2) for family in ["lists", "arrays"]]
    A.need(launch["command"] == list(map(str, [root/"prepared/inputs/host.exe", *[root/"prepared/inputs"/n for n in files],
        root/"prepared/inputs/inputs.bin", index, "check" if checking else "time", root/name, profile])) and launch["exit_code"] == 0, "Actual blocked invocation")
    A.need(launch["index"] == index and launch["profile"] == profile and launch["inputs_before"] == launch["inputs_after"] ==
        {p.name: A.digest(p) for p in inputs.iterdir() if p.is_file()}, "All actual input identities")
    records, results = [], 0
    with (folder/name).open("rb") as f:
        A.need(A.exact(f, 8) == b"SEQR0297", "Blocked stream header")
        m = A.obj(f)
        load = [(index+j) % 6 for j in range(6)] if index < 6 else [5, 4, 3, 2, 1, 0]
        A.need([m[k] for k in ["Carrier", "Index", "Testing", "Warmups", "Samples", "Blocks", "LoadOrder", "Clr", "Affinity"]] ==
            ["Native", index, checking, 0 if checking else 2, 2 if checking else 12, 6, load, [0, 0, 0], 4], "Exact blocked native protocol")
        original, applied = [m["Execution"][k] for k in ["Original", "Applied"]]
        A.need(m["Execution"]["Profile"] == profile and m["PID"] == launch["pid"] == original["pid"] and m["TID"] == original["tid"] and
            m["Creation"] == original["process_times"][0] and m["Frequency"] == launch["frequency"] > 0 and
            m["PreviousAffinity"] == original["settings"]["affinity"]["mask"], "Metadata identity")
        A.snapshot(original, original, None, launch)
        A.snapshot(applied, original, original, launch, profile, applied)
        A.need(applied["qpc"][1] <= m["Start"] <= launch["qpc_after"], "Applied before blocked start")
        A.need(m["Host"] == launch["command"][0] and m["HostBase"] > 0 and
            any(a <= m["Loop"]-m["HostBase"] < b for a, b in A.pe(inputs/"host.exe")[0]), "Actual common loop address")
        modules = m["Modules"]
        A.need(len(modules) == 6 and all(len(p) == 2 for p in modules) and len({v["Base"] for p in modules for v in p}) == 6 and
            m["Output"] > 0 and m["Output"] % 4 == 0, "Six actual libraries and aligned output")
        for side, pair in enumerate(modules):
            if side % 2:
                A.need(pair == modules[side-1], "Same A/A modules and addresses")
            for family, module in enumerate(pair):
                code, exports = A.pe(inputs/files[2*side+family])
                names = ["prefix", "grow"] if family == 0 else ["full", "spare", "entries"]
                A.need(module["Base"] > 0 and module["Path"] == str(root/"prepared/inputs"/files[2*side+family]) and
                    [v-module["Base"] for v in module["Exports"]] == [exports[n] for n in names] and
                    all(any(a <= v-module["Base"] < b for a, b in code) for v in module["Exports"]), "Exact loaded exports")
        previous, last = applied, m["Start"]
        for ordinal, expected in enumerate(schedule(index, checking)):
            ci, sample, block, side, calls, start, finish, tc, pc, first, endcpu = struct.unpack("<5i4q2I", A.exact(f, 60))
            A.need((ci, sample, block, side) == expected, "Entire blocked schedule")
            A.need(last <= start <= finish <= launch["qpc_after"] and (checking or start < finish) and first == endcpu == 2, "Ordered raw slice and CPU2")
            A.need(struct.unpack("<IiI", A.exact(f, 12)) == (1, cases[ci]["expected"], calls) and
                struct.unpack("<8i", A.exact(f, 32)) == (0x5A5A5A5A,)*8, "Every actual output and guard")
            before, after = A.obj(f), A.obj(f)
            A.snapshot(before, original, previous, launch, profile, applied)
            A.snapshot(after, original, before, launch, profile, applied)
            A.need(last <= before["qpc"][0] <= before["qpc"][1] <= start <= finish <= after["qpc"][0], "Snapshots bracket raw QPC")
            thread = sum(after["thread_times"][j]-before["thread_times"][j] for j in [2, 3])
            process = sum(after["process_times"][j]-before["process_times"][j] for j in [2, 3])
            A.need((tc, pc) == (thread, process), "Original CPU deltas")
            wall = (finish-start)*1000/m["Frequency"]
            records.append(dict(ordinal=ordinal, position=ordinal % 6, case=ci, sample=sample, block=block, side=side, calls=calls,
                start=start, finish=finish, before_qpc=before["qpc"], after_qpc=after["qpc"], wall_ms=wall,
                observation_ms=(after["qpc"][1]-before["qpc"][0])*1000/m["Frequency"], thread_ticks=thread, process_ticks=process,
                signed_wall_minus_thread_ms=wall-thread/10000, raw_cycle_delta=after["cycles"]-before["cycles"]))
            results += calls
            previous, last = after, finish
        A.need(A.exact(f, 8) == b"ENDR0297", "Blocked success footer")
        count, finish, mask = struct.unpack("<IqQ", A.exact(f, 20))
        restored = A.obj(f)
        A.snapshot(restored, original, previous, launch)
        A.need(count == len(records) and mask == m["PreviousAffinity"] and last <= restored["qpc"][0] <= restored["qpc"][1] <= finish <= launch["qpc_after"] and
            restored["settings"] == original["settings"] and not f.read(1), "Complete blocked EOF and actual restoration")
    times = logical(records, cases, checking, m["Frequency"])
    stages = [dict(stage=j, per_role_seconds=[sum(r["finish"]-r["start"] for r in records if r["sample"]//2 == j and r["side"] == k)/m["Frequency"]
        for k in range(6)]) for j in range(1 if checking else 6)]
    A.need(saved == dict(index=index, profile=profile, identity=[m["PID"], m["Creation"]], metadata=m, slices=len(records), logical_windows=len(times),
        results=results, snapshots=2*len(records)+3, rows=records, stages=stages), "Entire independent blocked reconstruction")
    return times, (m["PID"], m["Creation"]), records


def interval(logs):
    A.need(len(logs) == 7 and all(math.isfinite(v) for v in logs), "Seven finite independent process logs")
    distribution = []
    for indices in itertools.combinations_with_replacement(range(7), 7):
        counts = [indices.count(i) for i in range(7)]
        weight = 5040//math.prod(math.factorial(n) for n in counts)
        distribution.append((math.exp(sum(counts[i]*logs[i] for i in range(7))/7), weight))
    A.need(len(distribution) == 1716 and sum(w for _, w in distribution) == 823543, "Exact resample mass")
    distribution.sort()
    tail = .05/1464
    ranks = [math.floor(tail*823543), math.ceil((1-tail)*823543)-1]
    limits = []
    for rank in ranks:
        count = 0
        for value, weight in distribution:
            count += weight
            if count > rank:
                limits.append(value)
                break
    return math.exp(statistics.mean(logs)), *limits


def process_logs(times, num, den, stages):
    return [statistics.median([statistics.mean([math.log(times[ci, s, num])-math.log(times[ci, s, den])
        for s in [2*j, 2*j+1]]) for j in stages]) for ci in range(60)]


def audit(folder, pin):
    A.inventory(folder, pin)
    plan, report = A.read(folder/"plan.json"), A.read(folder/"report.json")
    p = plan["policy"]
    A.need(plan["phase"] in ["preflight", "time"] and [p[k] for k in
        ["format", "footer", "processes", "cases", "samples", "warmups", "blocks", "comparison_families", "endpoints_per_family", "minimum_slice_ms", "minimum_window_ms", "aa_factor"]] ==
        ["SEQR0297", "ENDR0297", 7, 60, 12, 2, 6, 12, 61, .05, 1, 1.03], "Frozen732endpoint blocked protocol")
    A.inventory(folder/"prepared", plan["prepared_sha256"])
    cases = A.cases()
    A.need(A.read(folder/"prepared/cases.json") == cases, "Independent complete tasks and oracle")
    payload = struct.pack("<i", 60)+b"".join(struct.pack("<5i", *[c[k] for k in ["export", "count", "seed", "calls", "expected"]]) for c in cases)
    A.need(payload == (folder/"prepared/inputs/inputs.bin").read_bytes(), "Exact original input and budgets")
    checking = [(i, p) for i in range(7) for p in (["normal", "guarded"] if i % 2 == 0 else ["guarded", "normal"])] if plan["phase"] == "preflight" else [(i, "guarded") for i in range(7)]
    A.need(len(report["checks"]) == len(checking), "Every actual precheck")
    identities, last = set(), None
    def collect(name, i, profile, check, saved):
        nonlocal last
        launch = A.read(folder/Path(name).with_suffix(".launch.json"))
        begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ["started_utc", "completed_utc"]]
        A.need(begin < end and (last is None or last <= begin), "Sequential independent process launches")
        last = end
        times, identity, raw = binary(folder, name, i, profile, check, cases, saved)
        A.need(identity not in identities, "Fresh process identity")
        identities.add(identity)
        return times, raw
    for (i, profile), saved in zip(checking, report["checks"]):
        collect(f"check-{i}-{profile}.bin", i, profile, True, saved)
    A.need((report["check_processes"], report["check_slices"], report["check_logical_windows"], report["check_results"] ) ==
        (len(checking), len(checking)*4320, len(checking)*720, len(checking)*720*128) and report["all_settings_restored"], "Complete check totals")
    A.need([report[k] for k in ["reused_companion_processes", "new_companion_processes", "negative_processes", "new_language_tests", "adopted", "production_change"]] ==
        [42, 0, 3 if plan["phase"] == "preflight" else 1, 0, False, False], "Reported verification scope and unchanged production")
    if plan["phase"] == "preflight":
        return dict(phase="preflight", processes=len(checking), slices=len(checking)*4320)
    prior = audit(folder/"preflight", plan["preflight_sha256"])
    A.need(prior["phase"] == "preflight" and A.read(folder/"preflight/plan.json")["prepared_sha256"] == plan["prepared_sha256"], "Same blocked prerequisite")
    A.need(len(report["processes"]) == report["timed_processes"] == 7, "Exactly seven formal processes")
    processes, short_slices, short_windows = [], [], []
    roles = [n+"-"+r for n in ["parent", "candidate", "rust"] for r in ["a", "b"]]
    for i, saved in enumerate(report["processes"]):
        times, raw = collect(f"time-{i}.bin", i, "guarded", False, saved)
        processes.append(times)
        short_slices += [dict(process=i, name=cases[r["case"]]["name"], sample=r["sample"], block=r["block"], side=roles[r["side"]], ms=r["wall_ms"])
            for r in raw if r["wall_ms"] < .05]
        short_windows += [dict(process=i, name=cases[ci]["name"], sample=s, side=roles[k], ms=t*1000)
            for (ci, s, k), t in times.items() if t < .001]
    A.need([report[k] for k in ["slices", "logical_windows", "results", "snapshots"]] ==
        [181440, 30240, sum(c["calls"] for c in cases)*12*6*7, 362901], "Complete formal work totals")
    comparisons = {"parent-aa": (1, 0), "candidate-aa": (3, 2), "rust-aa": (5, 4), "candidate/parent": (2, 0), "candidate/rust": (2, 4), "parent/rust": (0, 4)}
    definitions = [(n, a, b, list(range(6))) for n, (a, b) in comparisons.items()]
    definitions += [(n+":"+phase, a, b, stages) for n, (a, b) in comparisons.items() if n.endswith("-aa")
        for phase, stages in [("early", [0, 1, 2]), ("late", [3, 4, 5])]]
    A.need(set(report["families"]) == {v[0] for v in definitions}, "Exactly twelve full and phase families")
    failures, regressions, exceed, aggregate = [], [], {}, {}
    for name, num, den, stages in definitions:
        matrix = [process_logs(t, num, den, stages) for t in processes]
        logs = [[p[ci] for p in matrix] for ci in range(60)]+[[statistics.mean(p) for p in matrix]]
        family = report["families"][name]
        A.need([c["name"] for c in family["cases"]] == [c["name"] for c in cases], "Every named endpoint")
        exceed[name] = []
        for ci, (values, saved) in enumerate(zip(logs, family["cases"]+[family["all"]])):
            ratio, lower, upper = interval(values)
            A.need(len(saved["process_logs"]) == 7 and all(math.isclose(a, b, rel_tol=1e-13, abs_tol=1e-15) for a, b in zip(values, saved["process_logs"])) and
                all(math.isclose(a, saved[k], rel_tol=1e-13, abs_tol=1e-15) for a, k in zip([ratio, lower, upper], ["ratio", "lower", "upper"])), "Independent blocked statistics and weighted intervals")
            if "-aa" in name and (lower < 1/1.03 or upper > 1.03):
                failures.append(dict(comparison=name, **saved) if ci < 60 else dict(comparison=name, name="all", **saved))
            if ci < 60 and name == "candidate/parent" and upper > 1.05:
                regressions.append(saved)
            if ci < 60 and name.endswith("/rust") and upper > 1.25:
                exceed[name].append(saved)
            if ci == 60:
                aggregate[name] = (ratio, lower, upper)
    qualified = not failures and not short_slices and not short_windows
    rust = aggregate["candidate/rust"][2] <= 1.10
    parent = aggregate["candidate/parent"][2] <= 1 and not regressions
    v = report["verdict"]
    A.need([v[k] for k in ["qualified", "diagnostic_rust_gate", "diagnostic_parent_gate", "candidate_gate"]] ==
        [qualified, rust, parent, qualified and rust and parent], "All blocked decisions")
    A.need(v["aa_failed"] == failures and v["parent_regressions"] == regressions,
        "All named qualification failures and parent regressions")
    A.need(v["short_slices"] == short_slices and v["short_windows"] == short_windows, "Every short slice and logical window")
    for name in ["candidate/rust", "parent/rust"]:
        A.need(v["rust_case_exceedances"][name] == exceed[name], "All Rust exceedances")
    A.need(not any(v[k] for k in ["adopted", "production_change", "whole_language_acceptance"]) and not report["adopted"] and not report["production_change"], "No automatic or whole-language adoption")
    A.inventory(folder, pin)
    return dict(phase="time", processes=7, slices=181440, logical_windows=30240, endpoints=732,
        qualified=qualified, aa_failed=len(failures), short_slices=len(short_slices), short_windows=len(short_windows),
        parent_regressions=len(regressions), candidate_gate=v["candidate_gate"], aggregate=aggregate)


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("folder", type=Path)
    p.add_argument("--manifest-sha256", required=True)
    a = p.parse_args()
    print(json.dumps(audit(a.folder.resolve(), a.manifest_sha256), indent=2))
