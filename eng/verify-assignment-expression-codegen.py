"""Verify owned assignment outputs, saved fingerprints, optimized IR and actual PE text."""

import argparse
import hashlib
import json
import re
import struct
from pathlib import Path


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def pe_text(path):
    data = path.read_bytes()
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    machine, count = struct.unpack_from("<HH", data, pe + 4)
    optional_size = struct.unpack_from("<H", data, pe + 20)[0]
    require(data[pe:pe + 4] == b"PE\0\0" and machine == 0x8664
            and struct.unpack_from("<H", data, pe + 24)[0] == 0x20B, f"not PE32+ x64: {path}")
    for index in range(count):
        start = pe + 24 + optional_size + index * 40
        if data[start:start + 8].rstrip(b"\0") == b".text":
            size, _, raw_size, offset = struct.unpack_from("<IIII", data, start + 8)
            require(size <= raw_size, "text virtual size exceeds recorded raw bytes")
            text = data[offset:offset + size]
            return text, {"TextVirtualBytes": size, "TextSHA256": hashlib.sha256(text).hexdigest().upper()}
    raise ValueError(f"missing text: {path}")


def ir_report(path, allocator_pattern):
    ir = path.read_text(encoding="utf-8-sig")
    return {"AllocationSiteBytesInModule": [int(n) for n in re.findall(allocator_pattern, ir)],
            "AllocaInstructionsInModule": len(re.findall(r"^\s+%\S+ = alloca ", ir, re.M)),
            "Functions": re.findall(r"^define[^\n@]*@([^ (]+)\(", ir, re.M),
            "Limits": "Static allocation sites in this single-kernel module; not runtime counts or process memory."}


def verify(directory):
    summary = json.loads((directory / "summary.json").read_text(encoding="utf-8-sig"))
    require(summary["PrimaryBaseline"] == "Rust" and summary["FullAcceptance"] is False, "wrong acceptance scope")
    for name, digest in summary["SHA256"].items():
        path = Path(name)
        if not path.is_absolute():
            path = directory / (name if name == "outputs.json" else "sources/" + name.replace("\\", "/"))
        require(sha(path) == digest, f"fingerprint mismatch: {path}")
    outputs = json.loads((directory / "outputs.json").read_text(encoding="utf-8-sig"))
    require(len(outputs) == summary["ValidatedOutputs"] == 117, "incomplete outputs")
    implementations = {"Sharpest", "SharpestExpanded", "Rust"}
    seeds = {item["Seed"] for item in outputs}
    require(len(seeds) == 39 and {-(2**31), -17, -1, 0, 1, 7, 2**31 - 1} <= seeds, "missing input boundaries")
    actual_cases = {(item["Implementation"], item["Seed"]) for item in outputs}
    require(actual_cases == {(name, seed) for name in implementations for seed in seeds}, "missing implementation/input pair")
    for item in outputs:
        expected = (2 * item["Seed"] + 8 + 2**31) % 2**32 - 2**31
        require(item["Actual"] == item["Expected"] == expected, f"output mismatch: {item}")
    native = Path(summary["NativeDirectory"])
    manifest = json.loads((native / "codegen/manifest.json").read_text(encoding="utf-8-sig"))
    require(manifest["PrimaryBaseline"] == "Rust", "wrong disassembly baseline")
    require({item["Implementation"].lower() for item in manifest["Binaries"]} == {"sharpest", "rust"}, "missing disassembled image")
    for item in manifest["Binaries"]:
        require(sha(Path(item["Path"])) == item["SHA256"], "disassembled binary mismatch")
    texts, images = {}, {}
    for name in ("sharpest", "expanded", "rust"):
        texts[name], images[name] = pe_text(native / f"{name}.dll")
    require(texts["sharpest"] == texts["expanded"], "assignment expression adds machine code versus explicit expansion")
    return {"PrimaryBaseline": "Rust", "FullAcceptance": False, "VerifiedOutputs": len(outputs),
            "VerifiedFingerprints": len(summary["SHA256"]), "Images": images,
            "SharpestMatchesExpandedText": True,
            "OptimizedIR": {
                "Sharpest": ir_report(native / "sharpest.codegen.ll", r"\bcall\b[^\n@]*@sharpest_alloc\(i64 (\d+)\)"),
                "Rust": ir_report(native / "rust.ll", r"\bcall\b[^\n@]*@[^\s(]*___rust_alloc\(i64 noundef(?: range\(i64 [^)]*\))? (\d+),")},
            "VerifierSHA256": sha(Path(__file__)),
            "Limits": "Code generation and output checks only. Whole-DLL text equality isolates expression expansion cost; no timing, RSS or whole-language acceptance."}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--save", action="store_true", help="create a new report; never overwrite evidence")
    args = parser.parse_args()
    report = json.dumps(verify(args.directory.resolve()), ensure_ascii=False, indent=2)
    if args.save:
        with (args.directory / "codegen-verification.json").open("x", encoding="utf-8") as output:
            output.write(report + "\n")
    print(report)
