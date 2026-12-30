"""Read-only SEQR0294 diagnosis; restore the original archive before historical replay."""
import argparse
import hashlib
import importlib.util
import json
import math
from pathlib import Path
import statistics
import struct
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


def spread(values):
    need(values and all(math.isfinite(v) for v in values), "Nonempty finite observations")
    return dict(count=len(values), minimum=min(values), median=statistics.median(values), maximum=max(values))


def raw_windows(folder, index, saved, audit):
    """Retain the original clocks after the pinned auditor has checked the full batch."""
    rows = []
    with (folder / f"time-{index}.bin").open("rb") as f:
        need(audit.exact(f, 8) == b"SEQR0294", "Original header")
        meta = audit.obj(f)
        for ordinal, expected in enumerate(saved["rows"]):
            case, sample, side, calls, start, end, tc, pc, first, last = struct.unpack("<4i4q2I", audit.exact(f, 56))
            need((case, sample, side, calls) == tuple(expected[k] for k in ["case", "sample", "side", "calls"]), "Exact verified inventory")
            runs, value, count = struct.unpack("<IiI", audit.exact(f, 12))
            need(runs == 1 and count == calls and struct.unpack("<8i", audit.exact(f, 32)) == (0x5A5A5A5A,)*8, "All results and guards")
            before, after = audit.obj(f), audit.obj(f)
            thread = sum(after["thread_times"][i]-before["thread_times"][i] for i in [2, 3])
            process = sum(after["process_times"][i]-before["process_times"][i] for i in [2, 3])
            wall = (end-start)*1000/meta["Frequency"]
            measured = dict(wall_ms=wall, observation_ms=(after["qpc"][1]-before["qpc"][0])*1000/meta["Frequency"],
                thread_ticks=thread, process_ticks=process, signed_wall_minus_thread_ms=wall-thread/10000,
                raw_cycle_delta=after["cycles"]-before["cycles"])
            need((tc, pc) == (thread, process) and all(expected[k] == v for k, v in measured.items()), "Every verified accounting field")
            need(first == last == 2 and before["qpc"][1] <= start < end <= after["qpc"][0], "Observed CPU and window bracket")
            rows.append(dict(ordinal=ordinal, case=case, sample=sample, side=side, calls=calls, value=value,
                position=ordinal % 6, start=start, end=end, before_qpc=before["qpc"], after_qpc=after["qpc"], **measured))
        need(audit.exact(f, 8) == b"ENDR0294", "Success footer")
        count, finish, mask = struct.unpack("<IqQ", audit.exact(f, 20))
        restored = audit.obj(f)
        need(count == len(rows) == 4320 and mask == meta["PreviousAffinity"] and restored["qpc"][1] <= finish and
            restored["settings"] == meta["Execution"]["Original"]["settings"] and not f.read(1), "Actual restoration and EOF")
    return dict(index=index, metadata=meta, rows=rows, finish=finish,
        launch=read(folder / f"time-{index}.launch.json"))


def cell(rows, num, den, frequency):
    need(len(rows) == 24 and len({r["case"] for r in rows}) == 1 and frequency > 0, "Complete comparison cell")
    indexed = {(r["sample"], r["side"]): r for r in rows}
    need(len(indexed) == 24 and set(indexed) == {(s, k) for s in range(12) for k in [num, den]}, "All twelve samples for both roles")
    mirrors = []
    for j in range(6):
        n = [indexed[s, num] for s in [2*j, 2*j+1]]
        d = [indexed[s, den] for s in [2*j, 2*j+1]]
        need(n[0]["position"]+n[1]["position"] == d[0]["position"]+d[1]["position"] == 5 and
            (n[0]["ordinal"] < d[0]["ordinal"]) != (n[1]["ordinal"] < d[1]["ordinal"]), "Exact reversed positions and order")
        logs = [math.log(a["wall_ms"])-math.log(b["wall_ms"]) for a, b in zip(n, d)]
        paired = statistics.mean(logs)
        mirrors.append(dict(pair=j, logs=logs, paired_log=paired, ratio=math.exp(paired),
            mirror_split_log=(logs[0]-logs[1])/2,
            numerator_ordinals=[r["ordinal"] for r in n], denominator_ordinals=[r["ordinal"] for r in d],
            start_lag_ms=[(a["start"]-b["start"])*1000/frequency for a, b in zip(n, d)]))
    middle = sorted(mirrors, key=lambda r: (r["paired_log"], r["pair"]))[2:4]
    log = statistics.median(r["paired_log"] for r in mirrors)
    return dict(log=log, ratio=math.exp(log), central_pairs=[r["pair"] for r in middle], mirrors=mirrors)


def families(processes, cases, original):
    need(len(processes) == 7 and len(cases) == 60, "Original seven-process sixty-case scope")
    indexed = [{(r["case"], r["sample"], r["side"]): r for r in p["rows"]} for p in processes]
    output = {}
    for name, (num, den) in COMPARISONS.items():
        case_rows = []
        for ci, c in enumerate(cases):
            cells = []
            saved = original["families"][name]["cases"][ci]
            need(saved["name"] == c["name"], "Original case identity")
            for pi, p in enumerate(processes):
                selected = [indexed[pi][ci, s, k] for s in range(12) for k in [num, den]]
                result = cell(selected, num, den, p["metadata"]["Frequency"])
                need(math.isclose(result["log"], saved["process_logs"][pi], rel_tol=1e-13, abs_tol=1e-15), "Original process median retained")
                cells.append(dict(process=pi, **result))
            need(math.isclose(math.exp(statistics.mean(r["log"] for r in cells)), saved["ratio"], rel_tol=1e-13), "Original point estimate retained")
            mirrors = [m for r in cells for m in r["mirrors"]]
            case_rows.append(dict(original=saved, cells=cells,
                process_ratios=[r["ratio"] for r in cells], paired_ratios=spread([m["ratio"] for m in mirrors]),
                single_ratios=spread([math.exp(v) for m in mirrors for v in m["logs"]]),
                absolute_mirror_split_log=spread([abs(m["mirror_split_log"]) for m in mirrors]),
                opposite_mirrors=sum(m["logs"][0]*m["logs"][1] < 0 for m in mirrors)))
        output[name] = dict(all=original["families"][name]["all"], cases=case_rows)
    return output


def accounting(processes):
    rows = [r for p in processes for r in p["rows"]]
    fields = ["wall_ms", "observation_ms", "thread_ticks", "process_ticks", "signed_wall_minus_thread_ms", "raw_cycle_delta"]
    totals = {k: spread([r[k] for r in rows]) for k in fields}
    totals.update(thread_tick_gcd=math.gcd(*(r["thread_ticks"] for r in rows)),
        zero_thread_windows=sum(r["thread_ticks"] == 0 for r in rows),
        negative_signed_gap_windows=sum(r["signed_wall_minus_thread_ms"] < 0 for r in rows),
        observation_overhead_ms=spread([r["observation_ms"]-r["wall_ms"] for r in rows]))
    # Normalize the same case/role median to its seven-process median only to
    # describe process-wide variation. Never feed these values into a gate.
    medians = [{(ci, side): statistics.median(r["wall_ms"] for r in p["rows"] if r["case"] == ci and r["side"] == side)
        for ci in range(60) for side in range(6)} for p in processes]
    baseline = {key: statistics.median(m[key] for m in medians) for key in medians[0]}
    stage = []
    for pi, p in enumerate(processes):
        meta = p["metadata"]
        inside = sum(r["wall_ms"] for r in p["rows"])/1000
        span = (p["finish"]-meta["Start"])/meta["Frequency"]
        ratios = [medians[pi][key]/baseline[key] for key in baseline]
        stage.append(dict(process=pi, launch_elapsed_seconds=p["launch"]["elapsed_seconds"],
            start_to_footer_seconds=span, windows_seconds=inside, outside_windows_seconds=span-inside,
            pair_windows_seconds=[sum(r["wall_ms"] for r in p["rows"] if r["sample"]//2 == j)/1000 for j in range(6)],
            normalized_case_role_medians=spread(ratios),
            case_roles_above_1_03=sum(v > 1.03 for v in ratios), case_roles_below_inverse_1_03=sum(v < 1/1.03 for v in ratios)))
    return dict(all_windows=totals, process_stages=stage)


def analyze(folder, pin, audit_source, audit_pin):
    need(digest(audit_source) == audit_pin, "Explicit frozen auditor identity before import")
    spec = importlib.util.spec_from_file_location("sequence_diagnostic_frozen_audit", audit_source)
    audit = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(audit)
    checked = audit.audit(folder, pin)
    need(checked["phase"] == "time", "Completed formal batch required")
    original = read(folder / "report.json")
    cases = read(folder / "prepared/cases.json")
    processes = [raw_windows(folder, i, saved, audit) for i, saved in enumerate(original["processes"])]
    output = families(processes, cases, original)
    failed = []
    for name in ["parent-aa", "candidate-aa", "rust-aa"]:
        for ci, row in enumerate(output[name]["cases"]):
            saved = row["original"]
            if saved["lower"] < 1/1.03 or saved["upper"] > 1.03:
                failed.append(dict(comparison=name, case=ci, name=saved["name"],
                    process_ratios=row["process_ratios"],
                    outside_band_processes=[i for i, v in enumerate(row["process_ratios"]) if v < 1/1.03 or v > 1.03],
                    original=saved))
    need([(r["comparison"], r["name"]) for r in failed] ==
        [(r["comparison"], r["name"]) for r in original["verdict"]["aa_failed"]], "All original case failures retained")
    addresses = [dict(host=p["metadata"]["HostBase"], loop=p["metadata"]["Loop"],
        modules=p["metadata"]["Modules"], output_mod64=p["metadata"]["Output"] % 64) for p in processes]
    report = dict(format="SEQR0294", batch_manifest_sha256=pin, auditor_sha256=audit_pin,
        original_report_sha256=digest(folder / "report.json"), original_audit=checked, original_verdict=original["verdict"],
        cases=cases, families=output, aa_case_failures=failed, processes=processes, accounting=accounting(processes),
        addresses=dict(processes=addresses, common_host_loop=len({(a["host"], a["loop"]) for a in addresses}) == 1,
            common_modules=all(a["modules"] == addresses[0]["modules"] for a in addresses)),
        limitations="Descriptive replay only. Original intervals, qualification and adoption stay unchanged. "
            "No new timing, alternate-role substitution, outlier deletion or QPC correction. CPU/cycles bracket wider intervals; "
            "they do not identify scheduling, frequency, cache or allocator causes. No new language, heap, process-memory, GC or compile-speed acceptance.")
    audit.inventory(folder, pin)
    need(digest(audit_source) == audit_pin, "Frozen auditor unchanged after replay")
    return report


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("folder", type=Path)
    p.add_argument("--manifest-sha256", required=True)
    p.add_argument("--audit-source", required=True, type=Path)
    p.add_argument("--audit-sha256", required=True)
    a = p.parse_args()
    print(json.dumps(analyze(a.folder.resolve(), a.manifest_sha256, a.audit_source.resolve(), a.audit_sha256), ensure_ascii=False, indent=2))
