"""Replay append outputs, amortized growth and requested heap without loading native binaries."""
import argparse
from collections import Counter
import hashlib
import itertools
import json
from pathlib import Path
import runpy
import xml.etree.ElementTree as ET

EXPORTS = ("append", "concat_loop", "self_append", "dynamic_append")
LENGTHS = (*range(130), 191, 192, 193, 255, 256, 257, 511, 512, 513, 1024, 4096)
SETTINGS = dict(Target="x86_64-pc-windows-msvc", CPU="x86-64", Optimization="O2", SharpestLLVM="20.1.2")
SCOPE = "String append correctness, capacity reuse, native codegen and requested heap; no timing or full memory acceptance"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


PIECES = ("A", "中", "😀", "e\u0301\0")
SELF_COUNTS = (*range(13), 16)


def counts(export):
    return SELF_COUNTS if export == "self_append" else LENGTHS


def heap_counts(export):
    return (0, 1, 8, 16) if export == "self_append" else (0, 1, 257, 4096) if export == "concat_loop" else (0, 1, 257, 65536)


def oracle(export, count, kind):
    repeats = 2**count if export == "self_append" else count+1 if export == "dynamic_append" else count
    data = (PIECES[kind]*repeats).encode("utf-8")
    value = 17
    for byte in data:
        value = ((value*16777619)^byte)&0xFFFFFFFF
    return (value^len(data))&0x7FFFFFFF


def heap_oracle(export, count, kind):
    width = len(PIECES[kind].encode("utf-8"))
    if export == "concat_loop":
        histogram = {f"{i*width}/0": 1 for i in range(1, count+1)}
        return dict(Allocations=count, Frees=count, Reallocations=0,
                    TotalRequestedBytes=count*(count+1)//2*width, TotalResizeRequestedBytes=0,
                    PeakLiveRequestedBytes=max(0, 2*count-1)*width, PeakLiveBlocks=min(count, 2),
                    RemainingBlocks=0, RemainingRequestedBytes=0, AllocationHistogram=histogram)
    initial = export in ("self_append", "dynamic_append")
    length = capacity = width if initial else 0
    allocations, resizes, requested, resized = int(initial), 0, capacity, 0
    histogram = Counter({f"{width}/8": 1}) if initial else Counter()
    for _ in range(count):
        required = length*2 if export == "self_append" else length+width
        if required > capacity:
            grown = max(8, required, capacity*2)
            if capacity:
                resizes += 1
                resized += grown
            else:
                allocations += 1
                requested += grown
                histogram[f"{grown}/0"] += 1
            capacity = grown
        length = required
    return dict(Allocations=allocations, Frees=allocations, Reallocations=resizes,
                TotalRequestedBytes=requested, TotalResizeRequestedBytes=resized,
                PeakLiveRequestedBytes=capacity, PeakLiveBlocks=allocations,
                RemainingBlocks=0, RemainingRequestedBytes=0, AllocationHistogram=dict(histogram))


def verify(directory, worktree=None):
    summary = read(directory/"summary.json")
    require(summary["PrimaryBaseline"] == "Rust" and summary["FullAcceptance"] is False and summary["Scope"] == SCOPE,
            "wrong acceptance scope")
    require(summary["Settings"] == SETTINGS and "release: 1.98.1" in summary["RustVersion"], "wrong toolchain settings")
    fingerprints = summary["SHA256"]
    required = {"verify.py", "reports.json", "heap-observations.json", "native/sharpest.dll", "native/rust.dll",
                "native/sharpest.ll", "native/sharpest.codegen.ll", "native/rust.ll", "native/rust.s",
                "native/codegen/manifest.json", "native/codegen/sharpest.disasm.txt", "native/codegen/rust.disasm.txt",
                "native/codegen/sharpest.pe.txt", "native/codegen/rust.pe.txt", "native/observer/Host.dll",
                "native/observer/Host.exe", "native/observer/Host.deps.json", "native/observer/Host.runtimeconfig.json",
                "sources/benchmarks/strings/AppendKernels.sp", "sources/benchmarks/strings/append.rs",
                "sources/benchmarks/strings/AppendProbe.cs", "sources/src/Sharpest.Compiler/Lir.cs",
                "sources/src/Sharpest.Compiler/Frontend.cs", "sources/src/Sharpest.Compiler/SourceOwnership.cs",
                "sources/src/Sharpest.Compiler/LlvmEmitter.Text.cs", "sources/src/Sharpest.Compiler/Runtime/Text.sp",
                "sources/eng/string-append.ps1", "sources/eng/verify-string-append.py",
                "sources/eng/test-string-append-evidence.py", "sources/eng/verify-stack-probes.py",
                "sources/docs/rfcs/0034-string-append.md", "sources/tests/Sharpest.Compiler.Tests/StringAppendTests.cs"}
    if "Verification" in summary:
        require(summary["Verification"] == dict(Tests=5594, Examples=26, UnchangedOtherExampleText=25,
                PreviousArchive="2026-12-24-string-concat-win-x64"), "wrong regression scope")
        required |= {"verification/tests/full.trx", "verification/example-codegen.json", "verification/full-verification.log"}
    require(required <= fingerprints.keys(), "missing mandatory evidence")
    actual_files = {p.relative_to(directory).as_posix() for p in directory.rglob("*") if p.is_file()}-{"summary.json"}
    require(actual_files == set(fingerprints), "missing or unhashed archive files")
    for name, expected in fingerprints.items():
        relative = Path(name)
        require(not relative.is_absolute() and ".." not in relative.parts, "invalid evidence path")
        require(sha(directory/relative) == expected, f"fingerprint mismatch: {name}")
        if worktree and name.startswith("sources/"):
            require(sha(worktree/name.removeprefix("sources/")) == expected, f"worktree mismatch: {name}")
    require((directory/"verify.py").read_bytes() == (directory/"sources/eng/verify-string-append.py").read_bytes(),
            "bundled verifier mismatch")
    if "Verification" in summary:
        ns = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
        tests = ET.parse(directory/"verification/tests/full.trx")
        counters = tests.find(".//t:ResultSummary/t:Counters", ns).attrib
        require(all(counters[k] == v for k, v in dict(total="5594", executed="5594", passed="5594", failed="0", notExecuted="0").items()),
                "full regression did not pass")
        results = tests.findall(".//t:UnitTestResult", ns)
        require(len(results) == 5594 and all(r.attrib["outcome"] == "Passed" for r in results), "wrong regression results")
    reports = read(directory/"reports.json")
    require(len(reports) == 2 and {r["Implementation"] for r in reports} == {"Sharpest", "Rust"}, "wrong implementations")
    for report in reports:
        expected = {(export, count, kind) for export in EXPORTS for count in counts(export) for kind in range(4)}
        require(len(report["Outputs"]) == len(expected), "wrong output coverage")
        for row in report["Outputs"]:
            key = row["Export"], row["Count"], row["Kind"]
            require(key in expected, "duplicate or unexpected output")
            expected.remove(key)
            require(row["Actual"] == oracle(*key), "wrong append output")
        require(not expected, "missing append output")
    heap = read(directory/"heap-observations.json")
    expected = {(impl, export, count, kind) for impl in ("sharpest", "rust") for export in EXPORTS for count in heap_counts(export) for kind in range(4)}
    require(len(heap) == len(expected), "wrong heap coverage")
    for row in heap:
        key = row["Implementation"], row["Export"], row["Count"], row["Seed"]
        require(key in expected, "duplicate or unexpected heap case")
        expected.remove(key)
        require(row["PrimaryBaseline"] == "Rust" and row["Output"] == oracle(*key[1:]), "wrong heap output")
        wanted = heap_oracle(*key[1:])
        require(all(row[name] == value for name, value in wanted.items()), f"wrong requested heap: {key}")
        require(row["PeakLiveHeapBytes"] >= row["PeakLiveRequestedBytes"], "invalid actual block extent")
    require(not expected, "missing heap case")
    manifest = read(directory/"native/codegen/manifest.json")
    require(manifest["PrimaryBaseline"] == "Rust" and len(manifest["Binaries"]) == 2, "wrong codegen manifest")
    require({b["Implementation"] for b in manifest["Binaries"]} == {"sharpest", "rust"}, "wrong codegen images")
    for binary in manifest["Binaries"]:
        require(binary["SHA256"] == sha(directory/f'native/{binary["Implementation"]}.dll'), "codegen image mismatch")
    pe_api = runpy.run_path(str(directory/"sources/eng/verify-stack-probes.py"))
    codegen = {}
    for implementation in ("sharpest", "rust"):
        pe = pe_api["PE"](directory/f"native/{implementation}.dll")
        functions = {}
        for export in EXPORTS:
            start, code = pe.function(pe.export(export))
            functions[export] = dict(RVA=start, Bytes=len(code), SHA256=hashlib.sha256(code).hexdigest().upper())
        codegen[implementation] = dict(Functions=functions, TextBytes=next(s[1] for s in pe.sections if s[0] == ".text"),
                                       DllBytes=len(pe.data), Imports=pe.imports())
    if "Verification" in summary:
        examples = read(directory/"verification/example-codegen.json")
        require(len(examples) == 26 and len({r["Example"] for r in examples}) == 26, "wrong example coverage")
        for row in examples:
            name = f'verification/examples/{row["Example"]}'
            require(name in fingerprints, "missing example binary")
            pe = pe_api["PE"](directory/name)
            section = next(s for s in pe.sections if s[0] == ".text")
            current = hashlib.sha256(pe.data[section[4]:section[4]+section[1]]).hexdigest().upper()
            require(current == row["CurrentTextSHA256"] and pe.imports() == row["CurrentImportLibraries"], "wrong example codegen")
            if row["Example"] != "strings.exe":
                require(row["TextUnchanged"] is True and current == row["PreviousTextSHA256"] and
                        row["PreviousImportLibraries"] == row["CurrentImportLibraries"], "unrelated example changed")
    ir = (directory/"native/sharpest.ll").read_text(encoding="utf-8-sig")
    require("define internal void @sharpest_append_string" in ir and "@sharpest_realloc" in ir and
            "@llvm.memcpy.p0.p0.i64" in ir and "2147483647" in ir and "%self_source = and i1 %owns, %same_source" in ir,
            "missing append or self-source protection")
    return dict(PrimaryBaseline="Rust", FullAcceptance=False, NativeOutputs=sum(len(r["Outputs"]) for r in reports),
                HeapObservations=len(heap), Fingerprints=len(fingerprints), WorktreeMatched=bool(worktree), Codegen=codegen)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--worktree", type=Path)
    args = parser.parse_args()
    print(json.dumps(verify(args.directory.resolve(), args.worktree.resolve() if args.worktree else None), indent=2))
