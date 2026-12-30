"""Standard-library audit of same-implementation control streams and statistics.

No target execution or main-tool imports. Candidate semantics and the complete
language/resource provenance remain the responsibility of the pinned main tool.
"""
import argparse
from collections import defaultdict
import datetime
import json
import math
from pathlib import Path
import statistics
import struct
import sys

sys.dont_write_bytecode = True
import sequence_length_range_blocks_audit as B

A = B.A
need, read, digest = A.need, A.read, A.digest
IMPLEMENTATIONS = ["parent", "candidate", "rust"]
PAIRS = [(1, 0), (3, 2), (5, 4), (2, 0), (2, 4), (0, 4)]


def definitions():
    return [(f"role-{n}/role-{d}", n, d, list(range(6))) for n, d in PAIRS]+[
        (f"role-{n}/role-{d}:"+phase, n, d, stages) for n, d in PAIRS[:3]
        for phase, stages in [("early", [0, 1, 2]), ("late", [3, 4, 5])]]


def same(actual, expected):
    if isinstance(expected, dict):
        need(isinstance(actual, dict) and set(actual) == set(expected), "Exact independent object fields")
        for key in expected:
            same(actual[key], expected[key])
    elif isinstance(expected, list):
        need(isinstance(actual, list) and len(actual) == len(expected), "Exact independent list population")
        for left, right in zip(actual, expected):
            same(left, right)
    elif isinstance(expected, float):
        need(type(actual) in [int, float] and math.isfinite(actual) and
            math.isclose(actual, expected, rel_tol=1e-13, abs_tol=1e-15), "Independent floating reconstruction")
    else:
        need(type(actual) is type(expected) and actual == expected, "Exact independent discrete value")


def arguments(recorded, name, implementation, index, profile, checking, wrong=False):
    need(implementation in IMPLEMENTATIONS and index in range(7), "Known control implementation and index")
    inputs = recorded/"prepared/inputs"
    files = [implementation+"-"+family+".dll" for _ in range(6) for family in ["lists", "arrays"]]
    return list(map(str, [inputs/"host.exe", *[inputs/n for n in files],
        inputs/("wrong.bin" if wrong else "inputs.bin"), index, "check" if checking else "time", recorded/name, profile]))


def binary(folder, recorded, name, implementation, index, profile, checking, cases, saved):
    launch = read(folder/Path(name).with_suffix(".launch.json"))
    inputs = folder/"prepared/inputs"
    need(launch["command"] == arguments(recorded, name, implementation, index, profile, checking) and
        [launch[k] for k in ["index", "profile", "exit_code"]] == [index, profile, 0], "Actual control invocation")
    need(launch["inputs_before"] == launch["inputs_after"] == {p.name: digest(p) for p in inputs.iterdir() if p.is_file()},
        "Exact actual control input identities")
    records, results = [], 0
    with (folder/name).open("rb") as f:
        need(A.exact(f, 8) == b"SEQC0311", "Control stream header")
        m = A.obj(f)
        load = [(index+j) % 6 for j in range(6)] if index < 6 else [5, 4, 3, 2, 1, 0]
        need([m[k] for k in ["Carrier", "Index", "Testing", "Warmups", "Samples", "Blocks", "LoadOrder", "Clr", "Affinity"]] ==
            ["Native", index, checking, 0 if checking else 2, 2 if checking else 12, 6, load, [0, 0, 0], 4], "Exact control native protocol")
        original, applied = [m["Execution"][k] for k in ["Original", "Applied"]]
        need(set(m["Execution"]) == {"Profile", "Original", "Applied"} and m["Execution"]["Profile"] == profile and
            m["PID"] == launch["pid"] == original["pid"] and m["TID"] == original["tid"] and
            m["Creation"] == original["process_times"][0] and m["Frequency"] == launch["frequency"] > 0 and
            m["PreviousAffinity"] == original["settings"]["affinity"]["mask"], "Control metadata identity")
        A.snapshot(original, original, None, launch)
        A.snapshot(applied, original, original, launch, profile, applied)
        need(applied["qpc"][1] <= m["Start"] <= launch["qpc_after"], "Applied before control start")
        need(m["Host"] == launch["command"][0] and m["HostBase"] > 0 and
            any(a <= m["Loop"]-m["HostBase"] < b for a, b in A.pe(inputs/"host.exe")[0]), "Actual common control loop")
        modules = m["Modules"]
        need(len(modules) == 6 and all(len(p) == 2 and p == modules[0] for p in modules) and
            len({v["Base"] for p in modules for v in p}) == 2 and m["Output"] > 0 and m["Output"] % 4 == 0,
            "All six roles share two actual libraries and aligned output")
        for family, module in enumerate(modules[0]):
            file = implementation+("-lists.dll" if family == 0 else "-arrays.dll")
            code, exports = A.pe(inputs/file)
            names = ["prefix", "grow"] if family == 0 else ["full", "spare", "entries"]
            need(module["Base"] > 0 and module["Path"] == str(recorded/"prepared/inputs"/file) and
                [v-module["Base"] for v in module["Exports"]] == [exports[n] for n in names] and
                all(any(a <= v-module["Base"] < b for a, b in code) for v in module["Exports"]), "Exact control PE export RVAs")
        previous, last = applied, m["Start"]
        for ordinal, expected in enumerate(B.schedule(index, checking)):
            ci, sample, block, side, calls, start, finish, tc, pc, first, endcpu = struct.unpack("<5i4q2I", A.exact(f, 60))
            need((ci, sample, block, side) == expected, "Entire independent control schedule")
            need(last <= start <= finish <= launch["qpc_after"] and (checking or start < finish) and first == endcpu == 2,
                "Original control ticks and CPU2")
            need(struct.unpack("<IiI", A.exact(f, 12)) == (1, cases[ci]["expected"], calls) and
                struct.unpack("<8i", A.exact(f, 32)) == (0x5A5A5A5A,)*8, "Every actual control output and guard")
            before, after = A.obj(f), A.obj(f)
            A.snapshot(before, original, previous, launch, profile, applied)
            A.snapshot(after, original, before, launch, profile, applied)
            need(last <= before["qpc"][0] <= before["qpc"][1] <= start <= finish <= after["qpc"][0], "Full control snapshot brackets")
            thread = sum(after["thread_times"][j]-before["thread_times"][j] for j in [2, 3])
            process = sum(after["process_times"][j]-before["process_times"][j] for j in [2, 3])
            need((tc, pc) == (thread, process), "Original control CPU accounting")
            wall = (finish-start)*1000/m["Frequency"]
            records.append(dict(ordinal=ordinal, position=ordinal % 6, case=ci, sample=sample, block=block, side=side, calls=calls,
                start=start, finish=finish, before_qpc=before["qpc"], after_qpc=after["qpc"], wall_ms=wall,
                observation_ms=(after["qpc"][1]-before["qpc"][0])*1000/m["Frequency"], thread_ticks=thread, process_ticks=process,
                signed_wall_minus_thread_ms=wall-thread/10000, raw_cycle_delta=after["cycles"]-before["cycles"]))
            results += calls
            previous, last = after, finish
        need(A.exact(f, 8) == b"ENDC0311", "Control success footer")
        count, finish, mask = struct.unpack("<IqQ", A.exact(f, 20))
        restored = A.obj(f)
        A.snapshot(restored, original, previous, launch)
        need(count == len(records) and mask == m["PreviousAffinity"] and
            last <= restored["qpc"][0] <= restored["qpc"][1] <= finish <= launch["qpc_after"] and
            restored["settings"] == original["settings"] and not f.read(1), "Complete control EOF and actual restoration")
    times = B.logical(records, cases, checking, m["Frequency"])
    stages = [dict(stage=j, per_role_seconds=[sum(r["finish"]-r["start"] for r in records if r["sample"]//2 == j and r["side"] == k)/m["Frequency"]
        for k in range(6)]) for j in range(1 if checking else 6)]
    p = dict(index=index, profile=profile, identity=[m["PID"], m["Creation"]], metadata=m, slices=len(records), logical_windows=len(times),
        results=results, snapshots=2*len(records)+3, rows=records, stages=stages)
    same(saved, p)
    return p, times


def phase_work(processes):
    need(len(processes) == 7, "Seven independent control processes")
    totals = []
    for p in processes:
        need(len(p["rows"]) == 25920 and p["metadata"]["Frequency"] > 0, "Complete positive-frequency control work")
        groups = defaultdict(list)
        for r in p["rows"]:
            need(r["finish"] > r["start"] and r["calls"] > 0, "Positive original control work")
            groups[r["sample"]//2, r["side"]].append(r)
        need(set(groups) == {(s, k) for s in range(6) for k in range(6)} and all(len(v) == 720 for v in groups.values()), "Complete equal-work control stages")
        ticks = [[sum(r["finish"]-r["start"] for r in groups[s, k]) for k in range(6)] for s in range(6)]
        calls = [[sum(r["calls"] for r in groups[s, k]) for k in range(6)] for s in range(6)]
        totals.append((p["metadata"]["Frequency"], ticks, calls))
    budget = totals[0][2][0][0]
    need(budget > 0 and all(f > 0 and all(c == budget for row in calls for c in row) for f, _, calls in totals), "Same original control call budgets")
    reference = [statistics.median(ticks[s][k]/frequency for frequency, ticks, _ in totals for s in range(6)) for k in range(6)]
    output = []
    for i, (frequency, ticks, calls) in enumerate(totals):
        stages = []
        for s in range(6):
            seconds = [t/frequency for t in ticks[s]]
            ratios = [seconds[k]/reference[k] for k in range(6)]
            common = math.exp(sum(math.log(v) for v in ratios)/6)
            stages.append(dict(stage=s, per_role_ticks=ticks[s], per_role_calls=calls[s], per_role_seconds=seconds,
                all_roles_seconds=sum(seconds), descriptive_role_ratios=ratios, descriptive_common_scale=common,
                descriptive_residuals=[v/common for v in ratios]))
        output.append(dict(process=i, frequency=frequency, stages=stages))
    return dict(reference_role_seconds=reference, calls_per_stage_role=budget, processes=output)


def families(processes, cases):
    output, failures = {}, []
    for name, num, den, stages in definitions():
        matrix = [B.process_logs(p, num, den, stages) for p in processes]
        logs = [[p[ci] for p in matrix] for ci in range(60)]+[[statistics.mean(p) for p in matrix]]
        rows = []
        for ci, values in enumerate(logs):
            ratio, lower, upper = B.interval(values)
            row = dict(ratio=ratio, lower=lower, upper=upper, process_logs=values)
            if ci < 60:
                row = dict(name=cases[ci]["name"], **row)
            rows.append(row)
            if lower < 1/1.03 or upper > 1.03:
                failures.append(dict(comparison=name, **row) if ci < 60 else dict(comparison=name, name="all", **row))
        output[name] = dict(cases=rows[:-1], all=rows[-1])
    return output, failures


def audit(folder, pin, commit):
    A.inventory(folder, pin)
    plan, report = read(folder/"plan.json"), read(folder/"report.json")
    p, base = plan["policy"], plan["policy"]["baseline"]
    need(plan["phase"] == "time" and plan["protocol_commit"] == commit and len(commit) == 40 and
        [p[k] for k in ["kind", "format", "footer", "implementations", "roles"]] ==
        ["late-read-cse-same-implementation-control", "SEQC0311", "ENDC0311", IMPLEMENTATIONS, list(range(6))], "Recorded committed control protocol")
    need([base[k] for k in ["candidate_kind", "format", "processes", "cases", "samples", "warmups", "blocks", "comparison_families", "endpoints_per_family", "minimum_slice_ms", "minimum_window_ms", "aa_factor"]] ==
        ["late-read-cse", "SEQR0297", 7, 60, 12, 2, 6, 12, 61, .05, 1, 1.03], "Original control budgets and 732-endpoint statistic")
    A.inventory(folder/"prepared", plan["prepared_sha256"])
    A.inventory(folder/"preflight", plan["preflight_sha256"])
    prior = read(folder/"preflight/plan.json")
    need(prior["phase"] == "preflight" and prior["prepared_sha256"] == plan["prepared_sha256"] and
        prior["policy"] == read(folder/"prepared/plan.json")["policy"] == p, "Same frozen control preflight and preparation")
    cases = A.cases()
    payload = struct.pack("<i", 60)+b"".join(struct.pack("<5i", *[c[k] for k in ["export", "count", "seed", "calls", "expected"]]) for c in cases)
    wrong = bytearray(payload)
    struct.pack_into("<i", wrong, 20, cases[0]["expected"] ^ 1)
    for impl in IMPLEMENTATIONS:
        inputs = folder/impl/"prepared/inputs"
        prepared = folder/"prepared/inputs"/impl
        need(payload == (inputs/"inputs.bin").read_bytes() and wrong == (inputs/"wrong.bin").read_bytes(), "Independent complete input/oracle bundles")
        need({f.name: digest(f) for f in inputs.iterdir()} == {f.name: digest(f) for f in prepared.iterdir()}, "Exact prepared selected implementation")
    need(set(report["implementations"]) == set(IMPLEMENTATIONS) and report["phase"] == "time" and report["kind"] == p["kind"] and report["new_language_tests"] == 0 and
        all(report[k] is False for k in ["candidate_gate", "adopted", "production_change", "whole_language_acceptance"]), "Diagnostic control scope only")
    recorded, identities = Path(plan["recorded_directory"]), set()
    last = max(datetime.datetime.fromisoformat(read(path)["completed_utc"]) for impl in IMPLEMENTATIONS for path in (folder/"preflight"/impl).glob("*.launch.json"))

    def chronology(launch):
        nonlocal last
        begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ["started_utc", "completed_utc"]]
        need(last <= begin < end and launch["elapsed_seconds"] > 0 and 0 < launch["qpc_before"] < launch["qpc_after"] and launch["frequency"] > 0,
            "Actual sequential launches after the frozen prerequisite")
        last = end

    controls, times = {n: [] for n in IMPLEMENTATIONS}, {n: [] for n in IMPLEMENTATIONS}
    for checking in [True, False]:
        if not checking:
            for impl in IMPLEMENTATIONS:
                path = folder/impl/"wrong-guarded.bin"
                launch = read(path.with_suffix(".launch.json"))
                chronology(launch)
                inventory = {f.name: digest(f) for f in (folder/impl/"prepared/inputs").iterdir()}
                need(launch["command"] == arguments(recorded/impl, path.name, impl, 0, "guarded", True, True) and
                    launch["exit_code"] != 0 and launch["pid"] > 0 and launch["profile"] == "guarded" and launch["index"] == 0 and
                    launch["inputs_before"] == launch["inputs_after"] == inventory and b"ENDC0311" not in path.read_bytes() and
                    "Every logical result must match" in path.with_suffix(".log").read_text(encoding="utf-8", errors="replace"), "Actual negative control before success footer")
        for i in range(7):
            order = [2, 1, 0] if i == 6 else [(i+j) % 3 for j in range(3)]
            for at in order:
                impl = IMPLEMENTATIONS[at]
                group = report["implementations"][impl]
                name = f"check-{i}-guarded.bin" if checking else f"time-{i}.bin"
                chronology(read(folder/impl/Path(name).with_suffix(".launch.json")))
                saved = group["checks" if checking else "processes"][i]
                parsed, logical = binary(folder/impl, recorded/impl, name, impl, i, "guarded", checking, cases, saved)
                need(tuple(parsed["identity"]) not in identities, "Fresh independent control identity")
                identities.add(tuple(parsed["identity"]))
                if not checking:
                    controls[impl].append(parsed)
                    times[impl].append(logical)
    summaries = {}
    for impl in IMPLEMENTATIONS:
        group = report["implementations"][impl]
        need(group["check_processes"] == len(group["checks"]) == group["timed_processes"] == len(group["processes"]) == 7 and
            group["negative_processes"] == 1 and group["check_slices"] == 30240 and group["check_results"] == 645120 and
            group["all_settings_restored"] is True, "Complete new control process counts")
        rows, failures = families(times[impl], cases)
        diag = group["diagnostic"]
        same(diag["families"], rows)
        need([(v["comparison"], v["name"]) for v in diag["interval_failures"]] == [(v["comparison"], v["name"]) for v in failures], "Every independent failing endpoint")
        same(diag["interval_failures"], failures)
        short = [dict(process=i, name=cases[r["case"]]["name"], sample=r["sample"], block=r["block"], side=f"role-{r['side']}", ms=r["wall_ms"])
            for i, proc in enumerate(controls[impl]) for r in proc["rows"] if r["wall_ms"] < .05]
        windows = [dict(process=i, name=cases[c]["name"], sample=s, side=f"role-{k}", ms=t*1000)
            for i, proc in enumerate(times[impl]) for (c, s, k), t in proc.items() if t < .001]
        same(diag["short_slices"], short)
        same(diag["short_windows"], windows)
        phases = phase_work(controls[impl])
        need(set(diag["phase_work"]) == set(phases)|{"limitations"} and "descriptive only" in diag["phase_work"]["limitations"], "Descriptive phase-work scope")
        same({k: v for k, v in diag["phase_work"].items() if k != "limitations"}, phases)
        need(all(diag[k] is False for k in ["candidate_gate", "adopted", "production_change", "whole_language_acceptance"]), "No qualification transfer or adoption")
        summaries[impl] = dict(processes=7, slices=sum(v["slices"] for v in controls[impl]), logical_windows=sum(len(v) for v in times[impl]),
            results=sum(v["results"] for v in controls[impl]), snapshots=sum(v["snapshots"] for v in controls[impl]), endpoints=732,
            interval_failures=len(failures), aggregate_failures=sum(v["name"] == "all" for v in failures), short_slices=len(short), short_windows=len(windows))
    A.inventory(folder, pin)
    return dict(phase="time", protocol_commit=commit, implementations=summaries, endpoints=2196,
        fresh_checks=21, negative_controls=3, timed_processes=21, candidate_gate=False, adopted=False,
        scope="Independent carrier, PE, outputs, snapshots, integer budgets, intervals, failures and descriptive phase work. Complete candidate semantic provenance and prior preflight replay remain with the pinned main tool.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--manifest-sha256", required=True)
    parser.add_argument("--protocol-commit", required=True)
    args = parser.parse_args()
    print(json.dumps(audit(args.folder.resolve(), args.manifest_sha256, args.protocol_commit), indent=2))
