"""Read-only blocked sequence diagnosis; restore the pinned historical archive first."""
from collections import Counter
import argparse
import hashlib
import importlib.util
import json
import math
from pathlib import Path
import statistics
import sys

sys.dont_write_bytecode = True
COMPARISONS = {"parent-aa": (1, 0), "candidate-aa": (3, 2), "rust-aa": (5, 4),
    "candidate/parent": (2, 0), "candidate/rust": (2, 4), "parent/rust": (0, 4)}


def need(value, message):
    if not value:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def failed(row):
    return row["lower"] < 1/1.03 or row["upper"] > 1.03


def central(pairs, stages):
    selected = [p for p in pairs if p["stage"] in stages]
    need(len(selected) == len(stages) and len(set(stages)) == len(stages) and len(stages) in [3, 6], "All fixed full or phase stages")
    ranked = sorted(selected, key=lambda p: (p["paired_log"], p["stage"]))
    middle = ranked[1:2] if len(stages) == 3 else ranked[2:4]
    log = statistics.median(p["paired_log"] for p in selected)
    return dict(log=log, ratio=math.exp(log), central_stages=[p["stage"] for p in middle])


def cell(rows, num, den, frequency):
    need(len(rows) == 144 and len({r["case"] for r in rows}) == 1 and frequency > 0, "Complete twelve-sample six-block comparison cell")
    indexed = {(r["sample"], r["block"], r["side"]): r for r in rows}
    need(len(indexed) == 144 and set(indexed) == {(s, b, k) for s in range(12) for b in range(6) for k in [num, den]}, "Every original slice exactly once")
    pairs = []
    for stage in range(6):
        blocks = []
        nt, dt = [0, 0], [0, 0]
        for block in range(6):
            n = [indexed[s, block, num] for s in [2*stage, 2*stage+1]]
            d = [indexed[s, block, den] for s in [2*stage, 2*stage+1]]
            need(n[0]["position"]+n[1]["position"] == d[0]["position"]+d[1]["position"] == 5 and
                (n[0]["ordinal"] < d[0]["ordinal"]) != (n[1]["ordinal"] < d[1]["ordinal"]), "Exact immediate mirror positions and order")
            a = [r["finish"]-r["start"] for r in n]
            b = [r["finish"]-r["start"] for r in d]
            need(min(a+b) > 0 and all(x["calls"] == y["calls"] for x, y in zip(n, d)), "Positive raw slices and equal role budgets")
            nt = [x+y for x, y in zip(nt, a)]
            dt = [x+y for x, y in zip(dt, b)]
            blocks.append(dict(block=block, numerator_ordinals=[r["ordinal"] for r in n], denominator_ordinals=[r["ordinal"] for r in d],
                numerator_ticks=a, denominator_ticks=b, delta_ticks=[x-y for x, y in zip(a, b)],
                descriptive_paired_ratio=math.exp(statistics.mean(math.log(x)-math.log(y) for x, y in zip(a, b))),
                start_lag_ms=[(x["start"]-y["start"])*1000/frequency for x, y in zip(n, d)]))
        logs = [math.log(n/frequency)-math.log(d/frequency) for n, d in zip(nt, dt)]
        for b in blocks:
            b["numerator_shares"] = [x/y for x, y in zip(b["numerator_ticks"], nt)]
            b["denominator_shares"] = [x/y for x, y in zip(b["denominator_ticks"], dt)]
        pairs.append(dict(stage=stage, numerator_ticks=nt, denominator_ticks=dt, logs=logs,
            paired_log=statistics.mean(logs), ratio=math.exp(statistics.mean(logs)),
            mirror_split_log=(logs[0]-logs[1])/2, blocks=blocks))
    return dict(**central(pairs, list(range(6))), pairs=pairs)


def families(processes, cases, original):
    need(len(processes) == 7 and len(cases) == 60, "Complete original seven-process sixty-case scope")
    indices = [{(r["case"], r["sample"], r["block"], r["side"]): r for r in p["rows"]} for p in processes]
    output = {}
    for name, (num, den) in COMPARISONS.items():
        cells = []
        for ci, case in enumerate(cases):
            observations = []
            for pi, p in enumerate(processes):
                selected = [indices[pi][ci, s, b, k] for s in range(12) for b in range(6) for k in [num, den]]
                observations.append(dict(process=pi, **cell(selected, num, den, p["metadata"]["Frequency"])))
            saved = original["families"][name]["cases"][ci]
            need(saved["name"] == case["name"], "Original case identity")
            cells.append(dict(original=saved, cells=observations))
        output[name] = dict(all=original["families"][name]["all"], cases=cells)
    for name in ["parent-aa", "candidate-aa", "rust-aa"]:
        for phase, stages in [("early", [0, 1, 2]), ("late", [3, 4, 5])]:
            key = name+":"+phase
            output[key] = dict(all=original["families"][key]["all"], cases=[dict(original=saved, cells=[dict(process=p["process"],
                **central(p["pairs"], stages)) for p in output[name]["cases"][ci]["cells"]]) for ci, saved in enumerate(original["families"][key]["cases"])])
    need(set(output) == set(original["families"]), "Every full and phase family retained")
    for family in output.values():
        for row in family["cases"]:
            need(len(row["cells"]) == len(row["original"]["process_logs"]) == 7 and all(math.isclose(p["log"], v, rel_tol=1e-13, abs_tol=1e-15)
                for p, v in zip(row["cells"], row["original"]["process_logs"])), "Every original full and phase process median retained")
            need(math.isclose(math.exp(statistics.mean(p["log"] for p in row["cells"])), row["original"]["ratio"], rel_tol=1e-13), "Every original point estimate retained")
    return output


def relationships(output):
    rows = []
    for name in ["parent-aa", "candidate-aa", "rust-aa"]:
        for ci, full in enumerate(output[name]["cases"]):
            early, late = [output[name+":"+phase]["cases"][ci] for phase in ["early", "late"]]
            flags = [failed(r["original"]) for r in [full, early, late]]
            rows.append(dict(comparison=name, case=ci, name=full["original"]["name"], full_failed=flags[0], early_failed=flags[1], late_failed=flags[2],
                phase_pattern="both" if flags[1] and flags[2] else "early" if flags[1] else "late" if flags[2] else "neither",
                full_process_ratios=[p["ratio"] for p in full["cells"]], early_process_ratios=[p["ratio"] for p in early["cells"]],
                late_process_ratios=[p["ratio"] for p in late["cells"]],
                opposite_phase_points=[i for i, (a, b) in enumerate(zip(early["cells"], late["cells"])) if a["log"]*b["log"] < 0]))
    counts = Counter((r["full_failed"], r["phase_pattern"]) for r in rows)
    return dict(cases=rows, counts=[dict(full_failed=f, phase_pattern=p, count=counts[f, p])
        for f in [False, True] for p in ["neither", "early", "late", "both"]])


def phase_work(processes):
    need(len(processes) == 7, "Seven complete processes for equal-work diagnosis")
    grouped = []
    for p in processes:
        frequency = p["metadata"]["Frequency"]
        need(frequency > 0 and len(p["rows"]) == 25920, "Complete positive-frequency raw work")
        ticks = [[0]*6 for _ in range(6)]
        calls = [[0]*6 for _ in range(6)]
        counts = [[0]*6 for _ in range(6)]
        for r in p["rows"]:
            sample, side = r["sample"], r["side"]
            need(sample in range(12) and side in range(6) and r["finish"] > r["start"] and r["calls"] > 0,
                "Positive original work and legal roles")
            stage = sample//2
            ticks[stage][side] += r["finish"]-r["start"]
            calls[stage][side] += r["calls"]
            counts[stage][side] += 1
        need(all(n == 720 for row in counts for n in row), "Every stage/role has all original blocks")
        grouped.append(dict(frequency=frequency, ticks=ticks, calls=calls))
    budget = grouped[0]["calls"][0][0]
    need(all(n == budget for p in grouped for row in p["calls"] for n in row), "Same original call budget for every stage/role/process")
    reference = [statistics.median(p["ticks"][stage][side]/p["frequency"] for p in grouped for stage in range(6)) for side in range(6)]
    output = []
    for i, p in enumerate(grouped):
        stages = []
        for stage in range(6):
            seconds = [v/p["frequency"] for v in p["ticks"][stage]]
            ratios = [v/b for v, b in zip(seconds, reference)]
            common = math.exp(statistics.mean(math.log(v) for v in ratios))
            stages.append(dict(stage=stage, per_role_ticks=p["ticks"][stage], per_role_calls=p["calls"][stage],
                per_role_seconds=seconds, all_roles_seconds=sum(seconds), descriptive_role_ratios=ratios,
                descriptive_common_scale=common, descriptive_residuals=[v/common for v in ratios]))
        output.append(dict(process=i, frequency=p["frequency"], stages=stages))
    return dict(reference_role_seconds=reference, calls_per_stage_role=budget, processes=output,
        limitations="Same audited tasks and call budgets; sum original integer QPC ticks before converting with each process frequency. "
            "References are per-role medians of all 42 process/stage totals. Equal-weight geometric common scales and residuals are descriptive only; "
            "they do not identify frequency, scheduling, cache or allocator causes, correct clocks, remove observations, or alter any original gate.")


def pinned_auditor(path, pin, helper_pin):
    helper = path.with_name("sequence_length_range_audit.py")
    need(digest(path) == pin and digest(helper) == helper_pin, "Explicit frozen auditor and helper identities before import")
    def load(name, source):
        spec = importlib.util.spec_from_file_location(name, source)
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        return module
    module = load("blocked_diagnostic_helper", helper)
    previous = sys.modules.get("sequence_length_range_audit")
    sys.modules["sequence_length_range_audit"] = module
    try:
        return load("blocked_diagnostic_auditor", path)
    finally:
        if previous is None:
            del sys.modules["sequence_length_range_audit"]
        else:
            sys.modules["sequence_length_range_audit"] = previous


def analyze(folder, pin, audit_source, audit_pin, helper_pin):
    audit = pinned_auditor(audit_source, audit_pin, helper_pin)
    checked = audit.audit(folder, pin)
    need(checked["phase"] == "time", "Completed formal blocked batch required")
    original = read(folder/"report.json")
    cases = read(folder/"prepared/cases.json")
    # The pinned independent audit has reconstructed every saved row from the
    # actual binary stream, including raw clocks, ordinals, positions and counters.
    processes = original["processes"]
    output = families(processes, cases, original)
    relation = relationships(output)
    failures = [dict(comparison=name, case=ci, original=row["original"],
        outside_band_processes=[p["process"] for p in row["cells"] if p["ratio"] < 1/1.03 or p["ratio"] > 1.03])
        for name, family in output.items() if "-aa" in name for ci, row in enumerate(family["cases"]) if failed(row["original"])]
    need([(r["comparison"], r["original"]["name"]) for r in failures] == [(r["comparison"], r["name"]) for r in original["verdict"]["aa_failed"]], "Every original case qualification failure retained")
    central_ordinals = [set() for _ in processes]
    for f in failures:
        name, ci = f["comparison"], f["case"]
        base = name.split(":")[0]
        for pi, p in enumerate(output[name]["cases"][ci]["cells"]):
            for stage in p["central_stages"]:
                pair = output[base]["cases"][ci]["cells"][pi]["pairs"][stage]
                for b in pair["blocks"]:
                    central_ordinals[pi].update(b["numerator_ordinals"]+b["denominator_ordinals"])
    references = {pi: {v for family in output.values() for row in family["cases"] for p in row["cells"] if p["process"] == pi
        for pair in p.get("pairs", []) for b in pair["blocks"] for k in ["numerator_ordinals", "denominator_ordinals"] for v in b[k]} for pi in range(7)}
    need(all(refs == set(range(25920)) for refs in references.values()), "All original raw slices referenced")
    report = dict(format="SEQR0297", batch_manifest_sha256=pin, original_report_sha256=digest(folder/"report.json"),
        auditor_sha256=audit_pin, helper_sha256=helper_pin, original_audit=checked, original_verdict=original["verdict"],
        cases=cases, families=output, relationships=relation, aa_case_failures=failures, phase_work=phase_work(processes),
        processes=[dict(process=i, metadata=p["metadata"], stages=p["stages"],
            source_stream=f"time-{i}.bin", source_stream_sha256=digest(folder/f"time-{i}.bin"),
            central_failure_slices=[p["rows"][n] for n in sorted(central_ordinals[i])]) for i, p in enumerate(processes)],
        raw_slices_referenced=sum(len(v) for v in references.values()), central_failure_slices=sum(len(v) for v in central_ordinals),
        limitations="Descriptive replay only; original intervals, gates and non-adoption retained. "
            "Full/phase central references use sums of six raw block ticks, never the mean of block ratios. "
            "Block shares, differences and opposite phase point signs do not identify causality. "
            "No new timing, deletion, QPC correction, alternate roles, language, memory, GC or compile-speed acceptance.")
    audit.A.inventory(folder, pin)
    need(digest(audit_source) == audit_pin and digest(audit_source.with_name("sequence_length_range_audit.py")) == helper_pin, "Frozen audit sources unchanged")
    return report


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("folder", type=Path)
    p.add_argument("--manifest-sha256", required=True)
    p.add_argument("--audit-source", required=True, type=Path)
    p.add_argument("--audit-sha256", required=True)
    p.add_argument("--helper-sha256", required=True)
    a = p.parse_args()
    print(json.dumps(analyze(a.folder.resolve(), a.manifest_sha256, a.audit_source.resolve(), a.audit_sha256, a.helper_sha256), ensure_ascii=False, indent=2))
