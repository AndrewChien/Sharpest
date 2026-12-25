"""Verify frozen Sharpest/Rust multi-source borrow outputs, source hashes and native code."""

import argparse
import json
import re
import runpy
from pathlib import Path


shared = runpy.run_path(str(Path(__file__).with_name("verify-ref-local-codegen.py")))
require = shared["require"]
sha256 = shared["sha256"]


def ir_functions(path, prefix):
    ir = path.read_text(encoding="utf-8-sig")
    functions = {}
    for export in ("scalar", "fields", "owned"):
        match = re.search(r"^define[^\n]*@" + re.escape(prefix + export) + r"\([^\n]*\n(.*?)^\}", ir, re.M | re.S)
        require(match is not None, f"missing optimized function: {export}")
        # Match instruction heads, never opcode-like words in SSA names, labels or comments.
        instructions = re.findall(r"^\s*(?:%[^\n]*?=\s*)?(?:(?:tail|musttail|notail)\s+)?(alloca|load|store|call)[ \t]+([^\n]*)",
                                  match.group(1), re.M)
        calls = [target for opcode, rest in instructions if opcode == "call"
                 for target in re.findall(r"@([^ (]+)\(", rest)]
        functions[export] = {"AllocaInstructions": sum(opcode == "alloca" for opcode, _ in instructions),
                             "LoadInstructions": sum(opcode == "load" for opcode, _ in instructions),
                             "StoreInstructions": sum(opcode == "store" for opcode, _ in instructions),
                             "CallTargets": calls}
    return functions


def verify(directory):
    summary = json.loads((directory / "summary.json").read_text(encoding="utf-8-sig"))
    require(summary["PrimaryBaseline"] == "Rust" and summary["FullAcceptance"] is False, "wrong acceptance scope")
    require(summary["Settings"]["Target"] == "x86_64-pc-windows-msvc" and summary["Settings"]["CPU"] == "x86-64",
            "wrong target or CPU")
    for relative, expected in summary["SHA256"].items():
        relative = relative.replace("\\", "/")
        location = directory / (relative if relative == "outputs.json" or relative.startswith("native/") else "sources/" + relative)
        require(sha256(location.read_bytes()) == expected, f"fingerprint mismatch: {relative}")
    expected_cases = {(implementation, export, rounds, seed)
                      for implementation in ("Sharpest", "Rust")
                      for export in ("scalar", "fields", "owned")
                      for rounds in (-1, 0, 1, 2, 31, 257, 4096)
                      for seed in (-2147483648, -17, 0, 7, 2147483647)}
    outputs = json.loads((directory / "outputs.json").read_text(encoding="utf-8-sig"))
    require(len(outputs) == summary["ValidatedOutputs"] == len(expected_cases), "wrong output count")
    for row in outputs:
        key = (row["Implementation"], row["Export"], row["Rounds"], row["Seed"])
        require(key in expected_cases, f"unexpected or repeated output: {key}")
        expected_cases.remove(key)
        a, b = row["Seed"] % 65536, 3
        for i in range(row["Rounds"]):
            if i % 2 == 0:
                a = (17 * a + i) % 65536
            else:
                b = (17 * b + i) % 65536
        require(row["Actual"] == row["Expected"] == a ^ b, f"wrong output: {key}")
    native = directory / "native"
    manifest = json.loads((native / "codegen/manifest.json").read_text(encoding="utf-8-sig"))
    require(manifest["PrimaryBaseline"] == "Rust", "wrong disassembly baseline")
    require({b["Implementation"] for b in manifest["Binaries"]} == {"sharpest", "rust"}, "missing disassembly")
    for binary in manifest["Binaries"]:
        require(sha256((native / (binary["Implementation"] + ".dll")).read_bytes()) == binary["SHA256"],
                "disassembled binary mismatch")
    images = {name: shared["pe_text"](native / (name + ".dll"))[1] for name in ("sharpest", "rust")}
    ir = {
        "Sharpest": ir_functions(native / "sharpest.codegen.ll", "sharpest_export_"),
        "Rust": ir_functions(native / "rust.ll", ""),
    }
    require("ret ptr" in (native / "sharpest.ll").read_text(encoding="utf-8-sig"), "missing actual pointer returns")
    return {"PrimaryBaseline": "Rust", "FullAcceptance": False, "VerifiedOutputs": len(outputs),
            "VerifiedFingerprints": len(summary["SHA256"]), "Images": images, "OptimizedIR": ir,
            "VerifierSHA256": sha256(Path(__file__).read_bytes()),
            "SharedVerifierSHA256": shared["sha256"](Path(__file__).with_name("verify-ref-local-codegen.py").read_bytes()),
            "Scope": "Runtime-selected ref inputs, field paths and owned handles; no timing, process-memory or full-language claim."}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--save", action="store_true")
    args = parser.parse_args()
    report = json.dumps(verify(args.directory.resolve()), ensure_ascii=False, indent=2)
    if args.save:
        with (args.directory / "codegen-verification.json").open("x", encoding="utf-8") as stream:
            stream.write(report + "\n")
    print(report)
