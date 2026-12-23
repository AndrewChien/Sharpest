"""Verify saved two-phase ref outputs, fingerprints and actual PE text sections."""

import argparse
import hashlib
import json
import re
import struct
from pathlib import Path


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha256(data):
    return hashlib.sha256(data).hexdigest().upper()


def oracle(export, rounds, seed):
    # Evaluate the integer recurrence using unbounded integers, independently of native code.
    x, y = seed % 65536, 3
    for step in range(rounds):
        if export == "scalar":
            x = (17 * x + step) % 65536
        else:
            total = (x + y + step) % 65536
            x, y = 17 * total % 65536, (total + 3) % 65536
    return x if export == "scalar" else x ^ y


def pe_text(path):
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
        size, rva, raw_size, raw_offset = struct.unpack_from("<IIII", data, start + 8)
        sections.append((name, size, rva, raw_size, raw_offset))

    def offset(rva):
        for _, size, base, raw_size, raw_offset in sections:
            if base <= rva < base + max(size, raw_size):
                return raw_offset + rva - base
        raise ValueError(f"RVA outside sections: {rva:X}")

    export_rva = struct.unpack_from("<I", data, optional + 112)[0]
    names_count, functions, names, ordinals = struct.unpack_from("<IIII", data, offset(export_rva) + 24)
    exports = {}
    for index in range(names_count):
        name_rva = struct.unpack_from("<I", data, offset(names) + index * 4)[0]
        name = data[offset(name_rva):].split(b"\0", 1)[0].decode("ascii")
        ordinal = struct.unpack_from("<H", data, offset(ordinals) + index * 2)[0]
        exports[name] = struct.unpack_from("<I", data, offset(functions) + ordinal * 4)[0]
    require(set(exports) == {"scalar", "copy", "owned"}, f"unexpected exports: {exports}")
    _, size, _, _, raw_offset = next(section for section in sections if section[0] == ".text")
    text = data[raw_offset:raw_offset + size]
    return text, {"TextVirtualBytes": size, "TextSHA256": sha256(text),
                  "ExportRVAs": {name: f"0x{rva:X}" for name, rva in exports.items()}}


def ir_functions(path, prefix):
    ir = path.read_text(encoding="utf-8-sig")
    functions = {}
    for export in ("scalar", "copy", "owned"):
        match = re.search(r"^define[^\n]*@" + prefix + export + r"\([^\n]*\n(.*?)^\}", ir, re.M | re.S)
        require(match is not None, f"missing optimized function: {export}")
        body = match.group(1)
        calls = re.findall(r"\bcall\b[^\n@]*@([^ (]+)\(", body)
        functions[export] = {"AllocaInstructions": len(re.findall(r"\balloca\b", body)),
                             "LoadInstructions": len(re.findall(r"\bload\b", body)),
                             "StoreInstructions": len(re.findall(r"\bstore\b", body)),
                             "CallTargets": calls}
    return functions


def verify(directory):
    summary = json.loads((directory / "summary.json").read_text(encoding="utf-8-sig"))
    require(summary["PrimaryBaseline"] == "Rust" and summary["FullAcceptance"] is False, "wrong acceptance scope")
    for name, digest in summary["SHA256"].items():
        path = Path(name)
        if not path.is_absolute():
            path = directory / ("sources/" + name if name != "outputs.json" else name)
        require(sha256(path.read_bytes()) == digest, f"fingerprint mismatch: {path}")
    outputs = json.loads((directory / "outputs.json").read_text(encoding="utf-8-sig"))
    expected_cases = {(implementation, export, rounds, seed)
                      for implementation in ("Sharpest", "SharpestExplicitSnapshot", "Rust")
                      for export in ("scalar", "copy", "owned")
                      for rounds in (-1, 0, 1, 2, 31, 257, 4096)
                      for seed in (-2147483648, -17, 0, 7, 2147483647)}
    require(len(outputs) == summary["ValidatedOutputs"] == len(expected_cases), "incomplete output count")
    for output in outputs:
        key = (output["Implementation"], output["Export"], output["Rounds"], output["Seed"])
        require(key in expected_cases, f"unexpected or duplicate case: {key}")
        expected_cases.remove(key)
        require(output["Actual"] == output["Expected"] == oracle(*key[1:]), f"wrong output: {key}")
    native = Path(summary["NativeDirectory"])
    texts, images = {}, {}
    for name in ("sharpest", "explicit", "rust"):
        texts[name], images[name] = pe_text(native / (name + ".dll"))
    manifest = json.loads((native / "codegen/manifest.json").read_text(encoding="utf-8-sig"))
    require(manifest["PrimaryBaseline"] == "Rust", "wrong disassembly baseline")
    for binary in manifest["Binaries"]:
        require(sha256(Path(binary["Path"]).read_bytes()) == binary["SHA256"], "disassembled image mismatch")
    return {"PrimaryBaseline": "Rust", "FullAcceptance": False, "VerifiedOutputs": len(outputs),
            "VerifiedFingerprints": len(summary["SHA256"]), "Images": images,
            "SharpestMatchesExplicitText": texts["sharpest"] == texts["explicit"],
            "SharpestMatchesExplicitExports": images["sharpest"]["ExportRVAs"] == images["explicit"]["ExportRVAs"],
            "OptimizedIR": {"Sharpest": ir_functions(native / "sharpest.codegen.ll", "sharpest_export_"),
                            "Rust": ir_functions(native / "rust.ll", "")},
            "Scope": "Actual PE text equality checks snapshot expansion cost only; no timing, process memory or full language claim."}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--save", action="store_true", help="create a new report; never overwrite existing evidence")
    args = parser.parse_args()
    report = json.dumps(verify(args.directory.resolve()), ensure_ascii=False, indent=2)
    if args.save:
        with (args.directory / "codegen-verification.json").open("x", encoding="utf-8") as output:
            output.write(report + "\n")
    print(report)
