"""Prepare/replay complete parent/candidate/Rust list-task module heap observations."""
import argparse
from collections import Counter
import importlib.util
import json
from pathlib import Path
import shutil
import struct

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SPEC = importlib.util.spec_from_file_location("sequence_range_builder", HERE / "build_sequence_length_range.py")
B = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(B)
S = B.S
PE = S.load("sequence_range_heap_pe", ROOT / "eng/verify-stack-probes.py").PE


def matrix(kind="lists"):
    names = ["full", "spare", "entries"] if kind == "into-array" else ["prefix", "grow"]
    return [(name, count, seed) for name in names
            for count in [-1, 0, 1, 2, 3, 4, 7, 8, 9, 15, 16, 17, 31, 257, 4096]
            for seed in [-2**31, -17, -1, 0, 7, 15, 16, 2**31-1]]


def inputs(kind="lists"):
    cases = matrix(kind)
    names = list(dict.fromkeys(name for name, _, _ in cases))
    return struct.pack("<i", len(cases)) + b"".join(struct.pack("<iii", names.index(name), n, s) for name, n, s in cases)


def expected(name, count, seed):
    n = min(max(0, count), seed & 15) if name in ["prefix", "spare", "entries"] else max(0, count)
    if name not in ["grow", "entries"]:
        value = sum((i + 1) * ((seed + 17 * i) & 65535) for i in range(n))
    else:
        value = sum(((seed + 17 * i) & 65535) + 3 * ((seed + 17 * i + 1) & 65535) +
                    ((seed + 17 * i + 2) & 65535) for i in range(n))
    return (512 * value + 83 + n) & 65535


def resource_model(name, count, seed, rust):
    n = max(0, count)
    histogram = Counter()
    if name != "grow":
        initialized = n if name == "full" else min(n, seed & 15)
        stride = 24 if name == "entries" else 8
        leaves = initialized * (2 if name == "entries" else 1)
        if n:
            histogram[f"{stride*n}/0"] += 1
        if leaves:
            histogram["4/0" if rust else "4/8"] += leaves
        blocks = int(n > 0) + leaves
        total = peak = stride * n + 4 * leaves
        resizes = int(name in ["spare", "entries"] and 0 < initialized < n)
        resized = stride * initialized if resizes else 0
    else:
        histogram["24/0"] += 1
        if n:
            histogram["4/0" if rust else "4/8"] += 2 * n
        capacity, resized, resizes = 1, 0, 0
        while capacity < n:
            capacity = max(capacity * 2, 4) if rust else capacity * 2
            resized += 24 * capacity
            resizes += 1
        blocks = 1 + 2 * n
        total, peak = 24 + 8 * n, 24 * capacity + 8 * n
    allocations = sum(histogram.values())
    return dict(Allocations=allocations, Frees=allocations, Reallocations=resizes,
        TotalRequestedBytes=total, TotalResizeRequestedBytes=resized, PeakLiveRequestedBytes=peak,
        PeakLiveBlocks=blocks, RemainingBlocks=0, RemainingRequestedBytes=0, AllocationHistogram=dict(histogram))


def check_heap(actual, model, output):
    S.require(actual["PrimaryBaseline"] == "Rust" and actual["Output"] == output, "Actual complete output")
    for key, value in model.items():
        S.require(type(actual[key]) is type(value) and actual[key] == value, "Actual module heap " + key)
    S.require(actual["PeakLiveHeapBytes"] >= model["PeakLiveRequestedBytes"], "HeapSize extent covers requests")


def prepare(built, folder, kind="lists"):
    S.require(not folder.exists(), "Destination must not exist")
    identities = S.read(built / "actual.json")
    folder.mkdir(parents=True)
    source = folder / "source"
    for name in ["eng/candidates/sequence_length_range_heap.py", "eng/candidates/SequenceLengthRangeHeapHost.cs",
                 "eng/candidates/build_sequence_length_range.py", "eng/candidates/sequence-length-range.py",
                 "benchmarks/sequence-batches/study.py", "eng/verify-stack-probes.py", "benchmarks/retained-objects/host/HeapObservation.cs",
                 "benchmarks/lists/Probe.cs", "benchmarks/lists/Kernels.sp", "benchmarks/lists/main.rs",
                 "benchmarks/into-array/Probe.cs", "benchmarks/into-array/Kernels.sp", "benchmarks/into-array/main.rs"]:
        target = source / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / name, target)
    (folder / "inputs.bin").write_bytes(inputs(kind))
    libraries = folder / "libraries"
    libraries.mkdir()
    for name in ["parent", "candidate", "rust"]:
        original = built / "libraries" / (name + ".dll")
        S.require(S.sha(original) == identities["libraries"][name][".dll"], "Actual O2 input library")
        shutil.copy2(original, libraries / (name + "-o2.dll"))
    S.save(folder / "input-libraries.json", dict(kind=kind, built_directory=str(built), actual_sha256=S.sha(built / "actual.json"),
        libraries={name: dict(sha256=identities["libraries"][name][".dll"],
                             observed_path=str(libraries / (name + "-o2.dll"))) for name in ["parent", "candidate", "rust"]}))
    host = folder / "host"
    host.mkdir()
    for name in ["eng/candidates/SequenceLengthRangeHeapHost.cs", "benchmarks/retained-objects/host/HeapObservation.cs", "benchmarks/lists/Probe.cs", "benchmarks/into-array/Probe.cs"]:
        shutil.copy2(source / name, host / (Path(name).parent.name + "-" + Path(name).name))
    (host / "Host.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
        '<TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>'
        '<RuntimeFrameworkVersion>10.0.10</RuntimeFrameworkVersion><RollForward>Disable</RollForward>'
        '</PropertyGroup></Project>', encoding="utf-8")
    B.run(folder, ["dotnet", "build", host / "Host.csproj", "-c", "Release"], "host-build.log")
    for name in ["parent", "candidate", "rust"]:
        B.run(folder, ["dotnet", host / "bin/Release/net10.0/Host.dll", libraries / (name + "-o2.dll"), folder / "inputs.bin",
                      *([kind] if kind == "into-array" else [])], name + "-o2.json")
    S.save(folder / "prepared.json", S.inventory(folder))


def verify(folder):
    for name, digest in S.read(folder / "prepared.json").items():
        S.require(S.sha(folder / name) == digest, "Frozen observed input " + name)
    reports = {}
    provenance = S.read(folder / "input-libraries.json")
    kind = provenance.get("kind", "lists")
    S.require(kind in ["lists", "into-array"], "Declared task family")
    cases = matrix(kind)
    names = list(dict.fromkeys(name for name, _, _ in cases))
    S.require((folder / "inputs.bin").read_bytes() == inputs(kind), "Complete declared matrix")
    for name in ["parent", "candidate", "rust"]:
        report = S.read(folder / (name + "-o2.json"))
        S.require(report["Runtime"] == "10.0.10" and report["PrimaryBaseline"] == "Rust", "Actual runtime and primary reference")
        S.require(report["LibrarySha256"] == S.sha(folder / "libraries" / (name + "-o2.dll")), "Observed library identity")
        S.require(report["LibrarySha256"] == provenance["libraries"][name]["sha256"] and
                  Path(report["Path"]).resolve() == Path(provenance["libraries"][name]["observed_path"]).resolve(), "Original observed path and library")
        image = PE(folder / "libraries" / (name + "-o2.dll"))
        S.require(report["Base"] > 0 and [(r["Name"], r["Address"] - report["Base"]) for r in report["Exports"]] ==
                  [(label, image.export(label)) for label in names], "Actual loaded export RVAs")
        S.require(tuple(report["Calibration"][key] for key in ["Export", "Count", "Seed"]) ==
                  ("iat-control", 17, 0), "Actual IAT positive-control identity")
        check_heap(report["Calibration"], dict(Allocations=1, Frees=1, Reallocations=0, TotalRequestedBytes=17,
            TotalResizeRequestedBytes=0, PeakLiveRequestedBytes=17, PeakLiveBlocks=1, RemainingBlocks=0,
            RemainingRequestedBytes=0, AllocationHistogram={"17/0": 1}), 0)
        S.require(len(report["Rows"]) == len(cases), "Complete observation matrix")
        for index, (row, (export, n, seed)) in enumerate(zip(report["Rows"], cases)):
            S.require((row["Case"], row["Export"], row["Count"], row["Seed"]) == (index, export, n, seed), "Case identity")
            output = expected(export, n, seed)
            S.require(row["Unobserved"] == output, "Uninstrumented complete result")
            S.require(tuple(row["Heap"][key] for key in ["Export", "Count", "Seed"]) ==
                      (export, n, seed), "Actual heap call identity")
            check_heap(row["Heap"], resource_model(export, n, seed, name == "rust"), output)
        reports[name] = dict(rows=len(report["Rows"]),
            allocations=sum(r["Heap"]["Allocations"] for r in report["Rows"]),
            reallocations=sum(r["Heap"]["Reallocations"] for r in report["Rows"]),
            requested_bytes=sum(r["Heap"]["TotalRequestedBytes"] for r in report["Rows"]),
            resize_requested_bytes=sum(r["Heap"]["TotalResizeRequestedBytes"] for r in report["Rows"]),
            peak_requested_bytes=max(r["Heap"]["PeakLiveRequestedBytes"] for r in report["Rows"]))
    return dict(primary="Rust", task=kind, adopted=False, timed=False, implementations=reports,
        scope="Complete list tasks and calibrated target-module HeapAlloc/HeapFree/HeapReAlloc requests. Excludes CLR allocations, allocator metadata/transient internal peaks, stack and whole-process memory.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["prepare", "verify"])
    parser.add_argument("--kind", choices=["lists", "into-array"], default="lists")
    parser.add_argument("paths", nargs="+", type=Path)
    args = parser.parse_args()
    paths = [path.resolve() for path in args.paths]
    if args.mode == "prepare":
        S.require(len(paths) == 2, "prepare <fresh-built-study> <new-dir>")
        prepare(*paths, kind=args.kind)
    else:
        S.require(len(paths) == 1, "verify <prepared-dir>")
        print(json.dumps(verify(paths[0]), indent=2))
