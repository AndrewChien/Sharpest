"""Independently replay UTF-8 correctness evidence using the Python strict codec."""
import argparse
import itertools
import json
from pathlib import Path
import runpy

eng = Path(__file__).resolve().parent
shared = runpy.run_path(str(eng / "verify-ref-local-codegen.py"))
PE = runpy.run_path(str(eng / "verify-stack-probes.py"))["PE"]
require, sha = shared["require"], shared["sha256"]
EXPORTS = ("decode4", "count4", "scan", "sum")
LENGTHS = (-1, 0, 1, 2, 3, 4, 7, 8, 11, 12, 13, 31, 32, 33, 257, 65535, 65536, 65538)
COUNTS = dict(ValidScalars=1112064, ShortInputs=65793, BoundaryInputs=276480, RandomInputs=100000,
              DecodeChecks=1554337, CountChecks=1554337)


def decoded(data):
    try:
        return data.decode("utf-8", "strict"), -1
    except UnicodeDecodeError as error:
        return data[:error.start].decode("utf-8", "strict"), error.start


def oracle(data, offset=0):
    if offset < 0 or offset >= len(data):
        first = -1
    else:
        prefix, _ = decoded(data[offset:])
        first = ord(prefix[0]) | (len(prefix[0].encode("utf-8")) << 21) if prefix else -1
    text, error = decoded(data)
    count = ~error if error >= 0 else len(text)
    return first, count


def input_bytes(length, kind):
    if kind in (0, 3):
        data = bytes(65 + (i & 15) for i in range(length))
        return data[:-1] + b"\xff" if kind == 3 and length else data
    if kind in (1, 2):
        pattern = ("中" if kind == 1 else "A中😀e\u0301\0").encode("utf-8")
        return (pattern * ((length + len(pattern) - 1) // len(pattern)))[:length]
    return bytes((i * 73 + 19) % 256 for i in range(length))


def scan_oracle(export, length, kind):
    if length < 0:
        return -1, None
    text, error = decoded(input_bytes(length, kind))
    if error >= 0:
        return ~error, None
    return (len(text) if export == "scan" else sum(map(ord, text)) % 65536), len(text.encode("utf-16-le")) // 2


def expected_digest():
    digest = 14695981039346656037
    def add(value):
        nonlocal digest
        digest = ((digest ^ (value & 0xFFFFFFFF)) * 1099511628211) & 0xFFFFFFFFFFFFFFFF
    def check(packed, length, offset=0):
        for value in oracle(packed.to_bytes(4, "little")[:length], offset):
            add(value)
    for scalar in range(0x110000):
        if 0xD800 <= scalar <= 0xDFFF:
            continue
        add(scalar | (len(chr(scalar).encode("utf-8")) << 21))
        add(1)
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
    state = 0x8E227F13
    offsets = (-1, 0, 1, 2, 3, 4, -2147483648, 2147483647)
    for i in range(100000):
        state = (state * 1664525 + 1013904223) & 0xFFFFFFFF
        check(state, i % 5, offsets[i % 8])
    for kind, length, export in itertools.product(range(5), LENGTHS, ("scan", "sum")):
        add(scan_oracle(export, length, kind)[0])
    return f"{digest:016X}"


def verify(directory, digest=None):
    read = lambda path: json.loads(path.read_text(encoding="utf-8-sig"))
    summary = read(directory / "summary.json")
    require(summary["PrimaryBaseline"] == "Rust" and summary["FullAcceptance"] is False, "wrong acceptance scope")
    require("release: 1.98.1" in summary["RustVersion"], "wrong Rust version")
    require(summary["Settings"] == dict(Target="x86_64-pc-windows-msvc", CPU="x86-64", Optimization="O2", SharpestLLVM="20.1.2"), "wrong settings")
    hashes = {name.replace(chr(92), "/"): value for name, value in summary["SHA256"].items()}
    required = {"lib/Sharpest.Text/Utf8.sp", "benchmarks/utf8/Kernels.sp", "benchmarks/utf8/main.rs", "benchmarks/utf8/Probe.cs",
                "eng/utf8-codegen.ps1", "eng/verify-utf8-codegen.py", "reports.json", "heap-observations.json",
                "native/sharpest.dll", "native/rust.dll", "native/codegen/manifest.json", "native/observer/Host.dll"}
    require(required <= hashes.keys(), "missing mandatory fingerprints")
    for name, value in hashes.items():
        path = directory / (name if name.startswith("native/") or name in ("reports.json", "heap-observations.json") else "sources/" + name)
        require(sha(path.read_bytes()) == value, f"fingerprint mismatch: {name}")
    digest = digest or expected_digest()
    reports = read(directory / "reports.json")
    require(len(reports) == 2 and {r["Implementation"] for r in reports} == {"Sharpest", "Rust"}, "wrong implementations")
    for report in reports:
        require(all(report[name] == count for name, count in COUNTS.items()), "missing exhaustive coverage")
        require(report["Digest"] == digest, "wrong exhaustive output digest")
        expected = set(itertools.product(("scan", "sum"), LENGTHS, range(5)))
        require(len(report["Outputs"]) == len(expected), "incomplete scan outputs")
        for row in report["Outputs"]:
            key = row["Export"], row["Length"], row["Kind"]
            require(key in expected, "duplicate or unexpected scan output")
            expected.remove(key)
            value, units = scan_oracle(*key)
            require(row["Actual"] == row["Expected"] == value and row["Utf16CodeUnits"] == units, "wrong scan output or UTF-16 count")
        require(not expected, "missing scan output")
    heap = read(directory / "heap-observations.json")
    expected = set(itertools.product(("sharpest", "rust"), ("scan", "sum"), (0, 257, 65536), range(5)))
    require(len(heap) == len(expected), "incomplete heap observations")
    for row in heap:
        key = row["Implementation"], row["Export"], row["Count"], row["Seed"]
        require(key in expected, "duplicate or unexpected heap case")
        expected.remove(key)
        count, allocations = row["Count"], int(row["Count"] > 0)
        fields = dict(PrimaryBaseline="Rust", Output=scan_oracle(*key[1:])[0], Allocations=allocations, Frees=allocations,
                      Reallocations=0, TotalRequestedBytes=count, TotalResizeRequestedBytes=0, PeakLiveRequestedBytes=count,
                      PeakLiveBlocks=allocations, RemainingBlocks=0, RemainingRequestedBytes=0)
        require(all(row[name] == value for name, value in fields.items()), "wrong heap counters")
        require(row["AllocationHistogram"] == ({f"{count}/8": 1} if count else {}), "wrong requests/flags")
        require(row["PeakLiveHeapBytes"] >= count, "heap extent smaller than request")
    require(not expected, "missing heap case")
    manifest = read(directory / "native/codegen/manifest.json")
    require(manifest["PrimaryBaseline"] == "Rust", "wrong codegen baseline")
    binaries = manifest["Binaries"]
    require(len(binaries) == 2 and {b["Implementation"] for b in binaries} == {"sharpest", "rust"}, "wrong disassembly images")
    images = {}
    for implementation in ("sharpest", "rust"):
        path = directory / "native" / (implementation + ".dll")
        require(next(b["SHA256"] for b in binaries if b["Implementation"] == implementation) == sha(path.read_bytes()), "disassembly image mismatch")
        shared["pe_text"](path, EXPORTS)
        pe = PE(path)
        functions = {}
        for export in EXPORTS:
            rva = pe.export(export)
            start, code = pe.function(rva)
            require(start == rva, "export boundary mismatch")
            functions[export] = dict(RVA=rva, Bytes=len(code), SHA256=sha(code), Boundary="PE .pdata")
        images[implementation] = dict(SHA256=sha(path.read_bytes()), Functions=functions)
    return dict(PrimaryBaseline="Rust", FullAcceptance=False, VerifiedFingerprints=len(hashes), ExpectedDigest=digest,
                ChecksPerImplementation=2 * COUNTS["DecodeChecks"] + 180, ScanOutputs=360, HeapObservations=len(heap), Images=images)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--save", action="store_true")
    args = parser.parse_args()
    report = json.dumps(verify(args.directory.resolve()), ensure_ascii=False, indent=2)
    if args.save:
        with (args.directory / "verification.json").open("x", encoding="utf-8") as output:
            output.write(report + "\n")
    print(report)
