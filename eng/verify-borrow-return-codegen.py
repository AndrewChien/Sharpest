"""Verify borrowed-result code generation against Rust and the independent recurrence oracle."""

import argparse
import json
import runpy
from pathlib import Path


# These kernels intentionally use the ref-local experiment's same C ABI, inputs and recurrence.
# Reuse its PE, fingerprint and arbitrary-precision output checks without duplicating them.
shared = runpy.run_path(str(Path(__file__).with_name("verify-ref-local-codegen.py")))
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("directory", type=Path)
parser.add_argument("--save", action="store_true", help="create a report; never overwrite existing evidence")
args = parser.parse_args()
directory = args.directory.resolve()
report = shared["verify"](directory)
shared["require"]("ret ptr" in (directory / "native/sharpest.ll").read_text(encoding="utf-8-sig"),
                  "missing real pointer returns before optimization")
for implementation, functions in report["OptimizedIR"].items():
    for export, facts in functions.items():
        shared["require"](all(facts[key] == 0 for key in ("AllocaInstructions", "LoadInstructions", "StoreInstructions")),
                          f"unexpected residual storage: {implementation}/{export}")
        shared["require"](all("alloc" not in call.lower() or "no_alloc_shim" in call for call in facts["CallTargets"]),
                          f"unexpected residual allocation: {implementation}/{export}")
report["SharedVerifierSHA256"] = report["VerifierSHA256"]
report["VerifierSHA256"] = shared["sha256"](Path(__file__).read_bytes())
report["Scope"] = "Fixed-source borrowed returns, including auxiliary borrowed inputs; no timing, process memory or full language claim."
text = json.dumps(report, ensure_ascii=False, indent=2)
if args.save:
    with (directory / "codegen-verification.json").open("x", encoding="utf-8") as output:
        output.write(text + "\n")
print(text)
