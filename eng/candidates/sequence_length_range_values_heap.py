"""Joint lossless sequence and module-heap validation; prepare fresh inputs or replay an archive."""
import argparse
import json
from pathlib import Path
import shutil
import struct

import sequence_length_range_values as V

HERE = Path(__file__).resolve().parent
H = V.load("sequence_values_heap_model", HERE/"sequence_length_range_heap.py")
IMPORTS = {"HeapAlloc", "HeapReAlloc", "HeapFree"}


def import_slots(image):
    rva, _ = image.directory(1)
    at = image.offset(rva)
    result = {}
    while any(image.data[at:at+20]):
        lookup, _, _, _, table = struct.unpack_from("<5I", image.data, at)
        V.need(lookup > 0, "Named PE import lookup")
        i = 0
        while True:
            name = struct.unpack_from("<Q", image.data, image.offset(lookup)+8*i)[0]
            if not name:
                break
            if name < 2**63:
                symbol = image.string(name+2)
                if symbol in IMPORTS:
                    result[symbol] = table+8*i
            i += 1
        at += 20
    V.need(set(result) == IMPORTS, "All three actual heap import slots")
    return result


def frame(row, slots, baseline=None):
    before, active, after = [row[k] for k in ["Before", "Active", "After"]]
    V.need(all(set(s) == IMPORTS for s in [before, active, after]), "Exact IAT snapshots")
    for name, slot in slots.items():
        values = [s[name] for s in [before, active, after]]
        V.need(all(type(v) is list and len(v) == 2 and all(type(n) is int and n > 0 for n in v) for v in values), "Typed live IAT addresses")
        V.need(all(v[0] == slot for v in values) and active[name][1] != before[name][1], "Exact PE slots and active callbacks")
    V.need(before == after and (baseline is None or before == baseline), "Every actual IAT restoration and common original pointers")
    return row["Counters"]


def check(row, model, name, count, seed, output, slots, baseline=None):
    actual = frame(row, slots, baseline)
    V.need([actual[k] for k in ["Export", "Count", "Seed"]] == [name, count, seed], "Heap call identity")
    H.check_heap(actual, model, output)
    return actual


def summarize(rows):
    sums = {k: sum(r[k] for r in rows) for k in ["Allocations", "Frees", "Reallocations", "TotalRequestedBytes", "TotalResizeRequestedBytes"]}
    return dict(rows=len(rows), **sums, PeakLiveRequestedBytes=max((r["PeakLiveRequestedBytes"] for r in rows), default=0))


def prepare(folder):
    V.need(not folder.exists(), "New joint-validation directory")
    folder.mkdir(parents=True)
    names = ["eng/candidates/sequence_length_range_values_heap.py", "eng/candidates/test_sequence_length_range_values_heap.py",
        "eng/candidates/sequence_length_range_values.py", "eng/candidates/test_sequence_length_range_values.py",
        "eng/candidates/SequenceLengthRangeValuesHost.cs", "eng/candidates/SequenceLengthRangeValuesHeap.cs",
        "eng/candidates/sequence_length_range_heap.py", "eng/candidates/test_sequence_length_range_heap.py",
        "eng/candidates/build_sequence_length_range.py", "eng/candidates/sequence-length-range.py",
        "benchmarks/sequence-batches/study.py", "benchmarks/retained-objects/host/HeapObservation.cs", "eng/verify-stack-probes.py"]
    names += [f"benchmarks/{kind}/{name}" for kind in V.NAMES for name in ["Kernels.sp", "main.rs"]]
    for name in names:
        target = folder/"source"/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(V.ROOT/name, target)
    built = folder/"built"
    V.prepare(built)
    pin = V.sha(built/"manifest.json")
    V.verify(built, pin)
    host = built/"host/bin/Release/net10.0/Host.dll"
    for level in [0, 2]:
        for side in ["parent", "candidate", "rust"]:
            for kind in V.NAMES:
                library = built/(f"rust_o{level}.dll" if side == "rust" else f"{side}-{kind}-o{level}.dll")
                V.command(folder, ["dotnet", host, library, built/(kind+"-cases.json"), kind, "heap"], f"{side}-{kind}-o{level}.json")
    V.need(V.sha(built/"manifest.json") == pin, "Built manifest unchanged after actual observation")
    V.save(folder/"identity.json", dict(built_manifest_sha256=pin))
    V.save(folder/"manifest.json", {p.relative_to(folder).as_posix(): V.sha(p) for p in sorted(folder.rglob("*")) if p.is_file()})


def verify(folder, pin):
    V.need(V.sha(folder/"manifest.json") == pin, "Pinned joint-validation archive")
    V.need(V.read(folder/"manifest.json") == {p.relative_to(folder).as_posix(): V.sha(p) for p in folder.rglob("*") if p.is_file() and p != folder/"manifest.json"}, "Exact joint-validation inventory")
    built = folder/"built"
    built_pin = V.read(folder/"identity.json")["built_manifest_sha256"]
    normal = V.verify(built, built_pin)
    observed = V.verify(built, built_pin, folder)
    V.need(normal == observed, "Same complete value/capacity scope with and without module observation")
    pe = V.load("sequence_values_heap_pe", folder/"source/eng/verify-stack-probes.py").PE
    rows = []
    paired_models = {}
    calibration_model = dict(Allocations=1, Frees=1, Reallocations=1, TotalRequestedBytes=17,
        TotalResizeRequestedBytes=31, PeakLiveRequestedBytes=31, PeakLiveBlocks=1,
        RemainingBlocks=0, RemainingRequestedBytes=0, AllocationHistogram={"17/0": 1})
    for level in [0, 2]:
        for side in ["parent", "candidate", "rust"]:
            for kind in V.NAMES:
                report = V.read(folder/f"{side}-{kind}-o{level}.json")
                plain = V.read(built/f"{side}-{kind}-o{level}.json")
                V.need(report["Observed"] is True and plain["Observed"] is False and plain["Calibration"] is None,
                    "Actual normal and observed modes")
                library = built/(f"rust_o{level}.dll" if side == "rust" else f"{side}-{kind}-o{level}.dll")
                slots = {name: report["Base"]+rva for name, rva in import_slots(pe(library)).items()}
                check(report["Calibration"], calibration_model, "iat-alloc-resize-free", 17, 31, 0, slots)
                baseline = report["Calibration"]["Before"]
                success, short, models = [], [], []
                for actual, unobserved in zip(report["Rows"], plain["Rows"]):
                    V.need(actual["Actual"] == unobserved["Actual"] and actual["Buffer"] == unobserved["Buffer"] and unobserved["Heap"] is None,
                        "Actual observed and unobserved complete outputs")
                    name, count, seed = [actual[k] for k in ["Name", "Count", "Seed"]]
                    model = H.resource_model(name, count, seed, side == "rust")
                    heap = check(actual["Heap"], model, name, count, seed, actual["Actual"], slots, baseline)
                    (short if actual["Actual"] == -1 else success).append(heap)
                    models.append({k: heap[k] for k in model})
                if side == "parent":
                    paired_models[level, kind] = models
                elif side == "candidate":
                    V.need(models == paired_models[level, kind], "Parent/candidate every complete heap request model identical")
                rows.append(dict(level=level, side=side, kind=kind, success=summarize(success), short=summarize(short)))
    return dict(primary="Rust", full_values=observed, unobserved_calls=normal["calls"], observed_calls=observed["calls"],
        calibration_processes=12, calibration_operations=36, restored_calls=observed["calls"]+12, implementations=rows,
        adopted=False, timed=False, scope="Target-module IAT allocation/free/resize counts, request peaks and extent bounds paired with complete outputs. "
            "Excludes CLR allocations, allocator metadata/transient internal resize peaks, ordered per-allocation events, stack and whole-process memory. "
            "Old timing qualification and non-adoption remain unchanged.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["prepare", "verify"])
    parser.add_argument("folder", type=Path)
    parser.add_argument("--manifest-sha256")
    args = parser.parse_args()
    if args.mode == "prepare":
        prepare(args.folder.resolve())
    else:
        V.need(args.manifest_sha256, "Explicit manifest SHA-256 required")
        print(json.dumps(verify(args.folder.resolve(), args.manifest_sha256), ensure_ascii=False, indent=2))
