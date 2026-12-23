"""Independently verify nested, inline, partially moved and transfer-assigned owned-field evidence."""

import argparse
import hashlib
import json
import math
import re
import statistics
import struct
from pathlib import Path


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def visit(left, right, tag, salt, depth):
    if depth == 0:
        return (left + 3 * right + salt + tag) & 65535
    return (17 * visit(left, right, tag, salt + 1, depth - 1)
            + visit(left, right, tag, salt + 3, depth - 1) + tag) & 65535


# Obtain affine coefficients by evaluating the actual recursive definition on basis inputs.
# This does not reuse the coefficient recurrence in the C# timing probe.
OFFSET = visit(0, 0, 0, 0, 5)
COEFFICIENTS = [(visit(*(int(i == j) for i in range(4)), 5) - OFFSET) & 65535 for j in range(4)]


def oracle(rounds, seed, replace_left=True, transfer_right=False):
    checksum = seed & 65535
    left_factor, right_factor, tag_factor, salt_factor = COEFFICIENTS
    for step in range(rounds):
        right = (3 * checksum + step) & 65535
        left = (checksum + step) & 65535
        if replace_left:
            left = (17 * left + right + 5) & 65535
        visited = left_factor * left + right_factor * right + tag_factor * (step & 7) + salt_factor * step + OFFSET
        if transfer_right:
            visited += (left_factor + right_factor) * right + tag_factor * (step & 7) + salt_factor * step + OFFSET
        checksum = (checksum + visited) & 65535
    return checksum


def pe_info(path, export_name="nested"):
    data = path.read_bytes()
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    machine, count = struct.unpack_from("<HH", data, pe + 4)
    optional_size = struct.unpack_from("<H", data, pe + 20)[0]
    optional = pe + 24
    require(data[pe:pe + 4] == b"PE\0\0" and machine == 0x8664
            and struct.unpack_from("<H", data, optional)[0] == 0x20B, f"not a PE32+ x64 image: {path}")
    sections = []
    for index in range(count):
        start = optional + optional_size + index * 40
        name = data[start:start + 8].rstrip(b"\0").decode("ascii")
        virtual_size, rva, raw_size, raw_offset = struct.unpack_from("<IIII", data, start + 8)
        sections.append((name, virtual_size, rva, raw_size, raw_offset))

    def offset(rva):
        for _, virtual_size, base, raw_size, raw_offset in sections:
            if base <= rva < base + max(virtual_size, raw_size):
                return raw_offset + rva - base
        raise ValueError(f"RVA outside sections: {rva:x}")

    export_rva = struct.unpack_from("<I", data, optional + 112)[0]
    names_count, functions, names, ordinals = struct.unpack_from("<IIII", data, offset(export_rva) + 24)
    exports = {}
    for index in range(names_count):
        name_rva = struct.unpack_from("<I", data, offset(names) + index * 4)[0]
        name = data[offset(name_rva):].split(b"\0", 1)[0].decode("ascii")
        ordinal = struct.unpack_from("<H", data, offset(ordinals) + index * 2)[0]
        exports[name] = struct.unpack_from("<I", data, offset(functions) + ordinal * 4)[0]
    exception_rva, exception_size = struct.unpack_from("<II", data, optional + 112 + 3 * 8)
    ranges = [struct.unpack_from("<III", data, offset(exception_rva) + index)
              for index in range(0, exception_size, 12)]
    nested_start = exports[export_name]
    nested_end = next(end for begin, end, _ in ranges if begin == nested_start)
    text = next(section for section in sections if section[0] == ".text")
    _, virtual_size, _, raw_size, raw_offset = text
    label = {"nested": "Nested", "inline_owned": "InlineOwned", "partial_owned": "PartialOwned", "transfer_owned": "TransferOwned"}[export_name]
    return {f"{label}RVA": f"0x{nested_start:X}", f"{label}EndRVA": f"0x{nested_end:X}",
            f"{label}Bytes": nested_end - nested_start, "TextVirtualBytes": virtual_size,
            "TextRawSHA256": hashlib.sha256(data[raw_offset:raw_offset + raw_size]).hexdigest().upper()}


def function(ir, name_pattern):
    match = re.search(r"^define[^\n]*@" + name_pattern + r"\([^\n]*\n(.*?)^\}", ir, re.M | re.S)
    require(match is not None, f"missing IR function: {name_pattern}")
    return match.group(1)


def verify(directory, kernel="Nested"):
    inline = kernel == "InlineOwned"
    partial = kernel == "PartialOwned"
    transfer = kernel == "TransferOwned"
    export = {"Nested": "nested", "InlineOwned": "inline_owned", "PartialOwned": "partial_owned", "TransferOwned": "transfer_owned"}[kernel]
    summary = json.loads((directory / "summary.json").read_text(encoding="utf-8-sig"))
    require(summary["PrimaryBaseline"] == "Rust" and summary["FullAcceptance"] is False, "wrong acceptance scope")
    for name, expected in summary["SHA256"].items():
        path = Path(name) if Path(name).is_absolute() else directory / "sources" / name
        require(sha256(path) == expected, f"fingerprint mismatch: {path}")

    probe = summary[kernel]["Probe"]
    samples = probe["Samples"]
    require(probe["ValidatedOutputs"] == 100 and len(samples) == 30, "wrong probe/sample count")
    require(sorted({s["Block"] for s in samples}) == list(range(15)), "missing timing block")
    for block in range(15):
        pair = [s for s in samples if s["Block"] == block]
        require(len(pair) == 2 and sorted(s["Implementation"] for s in pair) == ["Rust", "Sharpest"], "invalid pair")
        require(sorted(s["Order"] for s in pair) == [0, 1], "wrong execution order")
        require(pair[0]["Rounds"] == pair[1]["Rounds"] == 100000 and pair[0]["Seed"] == pair[1]["Seed"], "unpaired input")
        expected = oracle(pair[0]["Rounds"], pair[0]["Seed"], replace_left=not (partial or transfer), transfer_right=transfer)
        for sample in pair:
            require(sample["Output"] == expected, f"oracle mismatch in block {block}")
            require(math.isfinite(sample["ElapsedMs"]) and sample["ElapsedMs"] > 0, "invalid timing")
    medians = {name: statistics.median(s["ElapsedMs"] for s in samples if s["Implementation"] == name)
               for name in ("Sharpest", "Rust")}
    for name, value in medians.items():
        require(math.isclose(value, summary[kernel]["MediansMs"][name], rel_tol=1e-12), "median mismatch")
    ratio = medians["Sharpest"] / medians["Rust"]
    require(math.isclose(ratio, summary[kernel]["SharpestOverRustMedian"], rel_tol=1e-12), "ratio mismatch")

    native = Path(summary["NativeDirectory"])
    manifest = json.loads((native / "codegen" / "manifest.json").read_text(encoding="utf-8-sig"))
    for binary in manifest["Binaries"]:
        require(sha256(Path(binary["Path"])) == binary["SHA256"], "disassembled DLL mismatch")
    sharpest = (native / "sharpest.codegen.ll").read_text(encoding="utf-8-sig")
    rust = (native / "rust.ll").read_text(encoding="utf-8-sig")
    sharpest_body = function(sharpest, "sharpest_export_" + export)
    rust_body = function(rust, export)
    sharpest_sizes = [int(size) for size in re.findall(r"@sharpest_alloc\(i64 (\d+)\)", sharpest_body)]
    rust_sizes = [int(size) for size in re.findall(
        r"@[^\s(]*___rust_alloc\(i64 noundef(?: range\(i64 [^)]*\))? (\d+),", rust_body)]
    expected_sizes = [4, 4] if partial or transfer else [4, 4, 4] if inline else [4, 4, 4, 24]
    require(sorted(sharpest_sizes) == sorted(rust_sizes) == expected_sizes, "unexpected retained allocations")
    sharpest_visitors = set(re.findall(r"call fastcc i32 @(s\d+)\(", sharpest_body))
    rust_visitors = set(re.findall(r"\bcall\b[^\n@]*@([^\s(]*visit_(?:inline|pair|split))\(", rust_body))
    require(len(sharpest_visitors) == len(rust_visitors) == 1, "missing unique visitor call")
    require(all("alloca " not in function(ir, visitor) for ir, visitors in
                ((sharpest, sharpest_visitors), (rust, rust_visitors)) for visitor in visitors), "visitor retains stack slots")
    rust_layout = (native / "codegen" / "rust.layout.txt").read_text(encoding="utf-8-sig")
    require("Leaf payload size=4 align=4 value=0" in rust_layout
            and "Pair payload size=24 align=8 left=0 right=8 tag=16" in rust_layout, "Rust layout mismatch")
    sharpest_layout = (native / "codegen" / "sharpest.layout.txt").read_text(encoding="utf-8-sig")
    require("Leaf: size=4, align=4" in sharpest_layout and "Pair: size=24, align=8" in sharpest_layout
            and "+0 Sharpest.OwnedObjects.Leaf Left" in sharpest_layout
            and "+8 Sharpest.OwnedObjects.Leaf Right" in sharpest_layout
            and "+16 int Tag" in sharpest_layout, "Sharpest layout mismatch")
    if inline or partial or transfer:
        require("InlinePair size=24 align=8 left=0 right=8 tag=16" in rust_layout, "Rust inline layout mismatch")
        require(re.search(r"struct Sharpest\.OwnedObjects\.InlinePair: size=24, align=8, Copy=False, default=False\s+"
                          r"\+0 Sharpest\.OwnedObjects\.Leaf Left\s+\+8 Sharpest\.OwnedObjects\.Leaf Right\s+\+16 int Tag",
                          sharpest_layout) is not None, "Sharpest inline layout mismatch")
    if inline:
        require(len(re.findall(r"^\s+%\S+ = alloca ", sharpest_body, re.M)) == 1
                and len(re.findall(r"^\s+%\S+ = alloca \[24 x i8\], align 8", rust_body, re.M)) == 1,
                "inline aggregate stack storage mismatch")
    if partial or transfer:
        require("alloca " not in sharpest_body and "alloca " not in rust_body, "partial aggregate storage not eliminated")
    return {"PrimaryBaseline": "Rust", "FullAcceptance": False, "FingerprintsVerified": len(summary["SHA256"]),
            f"{kernel}RecordedOutputsIndependentlyVerified": len(samples), "MediansMs": medians, "SharpestOverRustMedian": ratio,
            "SharpestAllocationSiteBytes": sharpest_sizes, "RustAllocationSiteBytes": rust_sizes,
            f"SharpestPointerNullComparisonsIn{kernel}IR": len(re.findall(r"icmp eq ptr [^\n]*, null", sharpest_body)),
            "SharpestVisitor": sorted(sharpest_visitors), "RustVisitor": sorted(rust_visitors),
            "SharpestPE": pe_info(native / "sharpest.dll", export), "RustPE": pe_info(native / "rust.dll", export),
            "VerifierSHA256": sha256(Path(__file__)),
            "Limits": "Single-process smoke. Checks retained allocation sites and requested layouts, not allocator overhead or RSS. "
                      "The 70 edge outputs are validated by the C# probe, not recorded for independent replay here."}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directories", type=Path, nargs="+")
    parser.add_argument("--kernel", choices=("Nested", "InlineOwned", "PartialOwned", "TransferOwned"), default="Nested")
    parser.add_argument("--save", action="store_true", help="save a new evidence report; default is read-only verification")
    args = parser.parse_args()
    require(oracle(4, 7) == 53985, "small independent oracle mismatch")
    reports = [(path, verify(path, args.kernel)) for path in args.directories]
    output_name = {"Nested": "nested", "InlineOwned": "inline-owned", "PartialOwned": "partial-owned", "TransferOwned": "transfer-owned"}[args.kernel] + "-evidence-verification.json"
    if args.save:
        for path, report in reports:
            output = path / output_name
            require(not output.exists(), f"preserve existing evidence: {output}")
    for path, report in reports:
        if args.save:
            (path / output_name).write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
        print(json.dumps({"Directory": str(path), **report}, indent=2))
