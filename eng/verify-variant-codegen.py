"""Verify Option/Result outputs, saved source/native fingerprints and Rust code generation."""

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
    # Pure integer task oracle; no output slots, ownership graph or container simulation.
    if rounds < 0:
        return -1
    total = 0
    for step in range(rounds):
        if export == "owned":
            base = seed + step
            count, fail_at = 3 + base % 8, (base // 16) % 16
            total += 31 if fail_at < count else sum(
                (index + 1) * ((base + 17 * index) % 65536) for index in range(count))
        else:
            value = (seed + 17 * step) % 65536
            if value % (8 if export in ("scalar", "niche", "boolean") else 16) == 0:
                total += 31
            elif export == "boolean":
                total += 17 if value % 2 else 7
            else:
                total += (3 * value + 1) % 65536
                if export in ("fields", "both", "embedded"):
                    total += 3 * ((5 * value + 7) % 65536)
    return total % 65536


def pe_text(path, expected_exports=("scalar", "fields", "owned", "niche", "both", "boolean", "embedded")):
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
    require(set(exports) == set(expected_exports), f"unexpected exports: {exports}")
    _, size, _, _, raw_offset = next(section for section in sections if section[0] == ".text")
    text = data[raw_offset:raw_offset + size]
    return text, {"TextVirtualBytes": size, "TextSHA256": sha256(text),
                  "ExportRVAs": {name: f"0x{rva:X}" for name, rva in exports.items()}}


def ir_functions(path, prefix, exports=("scalar", "fields", "owned", "niche", "both", "boolean", "embedded")):
    ir = path.read_text(encoding="utf-8-sig")
    functions = {}
    for export in exports:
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
        normalized = name.replace(chr(92), "/")
        path = directory / (normalized if normalized == "outputs.json" or normalized.startswith("native/") else "sources/" + normalized)
        require(sha256(path.read_bytes()) == digest, f"fingerprint mismatch: {path}")
    outputs = json.loads((directory / "outputs.json").read_text(encoding="utf-8-sig"))
    expected_cases = {(implementation, export, rounds, seed)
                      for implementation in ("Sharpest", "Rust")
                      for export in ("scalar", "fields", "owned", "niche", "both", "boolean", "embedded")
                      for rounds in (-1, 0, 1, 2, 31, 257, 4096)
                      for seed in (-2147483648, -17, 0, 7, 2147483647)}
    require(len(outputs) == summary["ValidatedOutputs"] == len(expected_cases), "incomplete output count")
    for output in outputs:
        key = (output["Implementation"], output["Export"], output["Rounds"], output["Seed"])
        require(key in expected_cases, f"unexpected or duplicate case: {key}")
        expected_cases.remove(key)
        require(output["Actual"] == output["Expected"] == oracle(*key[1:]), f"wrong output: {key}")
    native = directory / "native"
    images = {}
    for name in ("sharpest", "rust"):
        _, images[name] = pe_text(native / (name + ".dll"))
    _, layout_validation = pe_text(native / "layout-validation.dll", ("scalar",))
    manifest = json.loads((native / "codegen/manifest.json").read_text(encoding="utf-8-sig"))
    require(manifest["PrimaryBaseline"] == "Rust", "wrong disassembly baseline")
    for binary in manifest["Binaries"]:
        require(sha256((native / (binary["Implementation"] + ".dll")).read_bytes()) == binary["SHA256"], "disassembled image mismatch")
    layouts = {}
    for implementation in ("sharpest", "rust"):
        text = (native / "codegen" / (implementation + ".layout.txt")).read_text(encoding="utf-8-sig")
        layouts[implementation] = {name: {"Size": int(size), "Alignment": int(alignment)}
            for name, size, alignment in re.findall(r"(?:variant )?((?:Option|Result)<[^\n:]+>): size=(\d+), align=(\d+)", text)}
    expected_sharpest = {"Option<int>": (8,4), "Option<bool>": (1,1), "Option<Node>": (8,8),
        "Option<Point>": (12,4), "Option<Owner>": (16,8), "Result<Owner,Node>": (16,8),
        "Result<List<Node>,int>": (24,8), "Option<Option<bool>>": (1,1), "Option<Option<Node>>": (16,8),
        "Option<Flags>": (8,4), "Result<Flags,int>": (8,4), "Option<Result<Flags,int>>": (8,4),
        "Option<Result<Node,Node>>": (16,8), "Result<Node,Owner>": (16,8)}
    # Sharpest uses qualified type names in output; normalize this module's prefix.
    layouts["sharpest"] = {key.replace("Sharpest.Variants.", ""): value for key, value in layouts["sharpest"].items()}
    for name, (size, alignment) in expected_sharpest.items():
        require(layouts["sharpest"].get(name) == {"Size": size, "Alignment": alignment}, f"wrong Sharpest layout: {name}")
    require(set(layouts["rust"]) == set(expected_sharpest), "incomplete Rust layouts")
    # The Sharpest closure can also report internal nested payload variants.
    require({name: layouts["sharpest"][name] for name in expected_sharpest} == layouts["rust"],
            "Rust layout size/alignment mismatch")
    return {"Layouts": layouts, "PrimaryBaseline": "Rust", "FullAcceptance": False, "VerifiedOutputs": len(outputs),
            "VerifiedFingerprints": len(summary["SHA256"]), "Images": images, "LayoutValidationImage": layout_validation,
            "OptimizedIR": {"Sharpest": ir_functions(native / "sharpest.codegen.ll", "sharpest_export_"),
                            "Rust": ir_functions(native / "rust.ll", "")},
            "VerifierSHA256": sha256(Path(__file__).read_bytes()),
            "Scope": "Actual DLLs, per-export optimized IR and independent output checks; no timing, process memory or full language claim."}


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
