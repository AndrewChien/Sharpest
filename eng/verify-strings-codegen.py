"""Independently replay owning UTF-8 string outputs, codegen and heap evidence."""
import argparse
import itertools
import json
from pathlib import Path
import runpy

eng = Path(__file__).resolve().parent
utf8 = runpy.run_path(str(eng / "verify-utf8-codegen.py"))
require, sha, PE = utf8["require"], utf8["sha"], utf8["PE"]
EXPORTS = ("construct4", "scan", "equal", "literal")
LENGTHS = (0, 1, 2, 3, 4, 7, 8, 11, 12, 31, 32, 33, 255, 256, 257, 1024, 4096, 65536)
TEXTS = ("", "中", "A中😀e\u0301\0", "\0", "é")


def oracle(export, length, kind):
    if export == "literal":
        text = TEXTS[length]
        return len(text.encode("utf-8"))*8 + len(text)
    if export == "equal":
        return int(length == 0 or kind & 1 == 0)
    return utf8["scan_oracle"]("scan", length, kind)[0]


def expected_digest():
    digest = 14695981039346656037
    def add(value):
        nonlocal digest
        digest = ((digest ^ (value & 0xFFFFFFFF)) * 1099511628211) & 0xFFFFFFFFFFFFFFFF
    def check(packed, length):
        data = packed.to_bytes(4, "little")[:length]
        text, error = utf8["decoded"](data)
        add(~error if error >= 0 else length*8 + len(text))
    for scalar in range(0x110000):
        if not 0xD800 <= scalar <= 0xDFFF:
            add(len(chr(scalar).encode("utf-8"))*8+1)
    check(0, 0)
    for value in range(256):
        check(value, 1)
    for value in range(65536):
        check(value, 2)
    tails = (0, 127, 128, 143, 159, 160, 191, 192, 255)
    for lead, second, third in itertools.product((0x80, 0xC0, 0xC1, 0xC2, 0xDF, 0xE0, 0xED, 0xEF, 0xF0, 0xF4, 0xF5, 0xFF), range(256), tails):
        packed = lead | second << 8 | third << 16
        check(packed, 3)
        for fourth in tails:
            check(packed | fourth << 24, 4)
    state = 0xC0FFEE
    for i in range(100000):
        state = (state * 1664525 + 1013904223) & 0xFFFFFFFF
        check(state, i % 5)
    return f"{digest:016X}"


def verify(directory, digest=None):
    read = lambda p: json.loads(p.read_text(encoding="utf-8-sig"))
    summary = read(directory / "summary.json")
    require(summary["PrimaryBaseline"] == "Rust" and summary["FullAcceptance"] is False, "wrong acceptance scope")
    require("release: 1.98.1" in summary["RustVersion"], "wrong Rust version")
    require(summary["Settings"] == dict(Target="x86_64-pc-windows-msvc", CPU="x86-64", Optimization="O2", SharpestLLVM="20.1.2"), "wrong settings")
    hashes = {k.replace(chr(92), "/"): v for k, v in summary["SHA256"].items()}
    required = {"benchmarks/strings/Kernels.sp", "benchmarks/strings/main.rs", "benchmarks/strings/Probe.cs", "benchmarks/utf8/Probe.cs",
                "eng/strings-codegen.ps1", "eng/verify-strings-codegen.py", "src/Sharpest.Compiler/Frontend.cs", "src/Sharpest.Compiler/Sharpest.Compiler.csproj",
                "src/Sharpest.Compiler/Runtime/Text.sp", "lib/Sharpest.Text/Utf8.sp", "src/Sharpest.Compiler/LlvmEmitter.Text.cs",
                "reports.json", "layouts.json", "heap-observations.json", "native/sharpest.dll", "native/rust.dll", "native/codegen/manifest.json"}
    require(required <= hashes.keys(), "missing mandatory fingerprints")
    for name, fingerprint in hashes.items():
        path = directory / (name if name.startswith("native/") or name in ("reports.json", "layouts.json", "heap-observations.json") else "sources/"+name)
        require(sha(path.read_bytes()) == fingerprint, f"fingerprint mismatch: {name}")
    digest = digest or expected_digest()
    reports = read(directory / "reports.json")
    require(len(reports) == 2 and {r["Implementation"] for r in reports} == {"Sharpest", "Rust"}, "wrong implementations")
    for report in reports:
        require(report["Checks"] == 1554337 and report["Digest"] == digest, "wrong exhaustive construction results")
        expected = set(itertools.product(("scan", "equal"), LENGTHS, range(5))) | {("literal", i, 0) for i in range(5)}
        require(len(report["Outputs"]) == len(expected), "incomplete string outputs")
        for row in report["Outputs"]:
            key = row["Export"], row["Length"], row["Kind"]
            require(key in expected, "duplicate or unexpected string output")
            expected.remove(key)
            require(row["Actual"] == oracle(*key), "wrong string output")
        require(not expected, "missing string output")
    require(read(directory / "layouts.json") == dict(SharpestString=16, RustString=24, RustStr=16, RustCow=24), "wrong layouts")
    expected = set(itertools.product(("sharpest", "rust"), ("scan", "equal"), (0, 257, 65536), range(5)))
    expected |= {(impl, "literal", i, 0) for impl in ("sharpest", "rust") for i in range(5)}
    heap = read(directory / "heap-observations.json")
    require(len(heap) == len(expected), "incomplete heap observations")
    for row in heap:
        key = row["Implementation"], row["Export"], row["Count"], row["Seed"]
        require(key in expected, "duplicate or unexpected heap case")
        expected.remove(key)
        count = row["Count"] if row["Export"] != "literal" else 0
        blocks = (2 if row["Export"] == "equal" else 1) if count else 0
        fields = dict(PrimaryBaseline="Rust", Output=oracle(*key[1:]), Allocations=blocks, Frees=blocks, Reallocations=0,
                      TotalRequestedBytes=count*blocks, TotalResizeRequestedBytes=0, PeakLiveRequestedBytes=count*blocks,
                      PeakLiveBlocks=blocks, RemainingBlocks=0, RemainingRequestedBytes=0)
        require(all(row[k] == v for k, v in fields.items()), "wrong heap counters")
        require(row["AllocationHistogram"] == ({f"{count}/8": blocks} if count else {}), "wrong requests/flags")
        require(row["PeakLiveHeapBytes"] >= count*blocks, "heap extent below requests")
    manifest = read(directory / "native/codegen/manifest.json")
    require(manifest["PrimaryBaseline"] == "Rust", "wrong codegen baseline")
    require(len(manifest["Binaries"]) == 2 and {b["Implementation"] for b in manifest["Binaries"]} == {"sharpest", "rust"}, "wrong codegen images")
    images = {}
    for impl in ("sharpest", "rust"):
        path = directory / "native" / (impl+".dll")
        require(next(b["SHA256"] for b in manifest["Binaries"] if b["Implementation"] == impl) == sha(path.read_bytes()), "codegen image mismatch")
        _, info = utf8["shared"]["pe_text"](path, EXPORTS + (("layout",) if impl == "rust" else ()))
        pe, functions = PE(path), {}
        for export in EXPORTS:
            rva = pe.export(export)
            try:
                start, code = pe.function(rva)
                require(start == rva, "export boundary mismatch")
                functions[export] = dict(Bytes=len(code), SHA256=sha(code), Boundary="PE .pdata")
            except ValueError:
                # Small leaf functions may have no unwind range. Do not invent a size.
                require(export == "literal", "missing unwind function")
                functions[export] = dict(RVA=rva, Boundary="leaf; size not inferred")
        images[impl] = dict(**info, Functions=functions)
    return dict(PrimaryBaseline="Rust", FullAcceptance=False, ChecksPerImplementation=1554337+185,
                ExpectedDigest=digest, HeapObservations=len(heap), VerifiedFingerprints=len(hashes), Images=images)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--save", action="store_true")
    args = parser.parse_args()
    report = json.dumps(verify(args.directory.resolve()), ensure_ascii=False, indent=2)
    if args.save:
        with (args.directory / "verification.json").open("x", encoding="utf-8") as output:
            output.write(report+"\n")
    print(report)
