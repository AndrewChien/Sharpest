"""Build a fresh isolated length-range compiler and run the complete language/example gate."""
import argparse
from collections import Counter
import importlib.util
import json
from pathlib import Path
import xml.etree.ElementTree as ET

HERE = Path(__file__).resolve().parent
SPEC = importlib.util.spec_from_file_location("sequence_range_build", HERE / "build_sequence_length_range.py")
BUILD = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(BUILD)
S = BUILD.S


def main(destination):
    BUILD.main(destination)
    work = destination / "workspace"
    verify = work / "eng/verify.ps1"
    names = ["Sharpest.Compiler.dll", "Sharpest.Ownership.dll"]
    cli = work / "src/Sharpest.Cli/bin/Release/net10.0"
    before = {name: S.sha(cli / name) for name in names}
    BUILD.run(destination, ["pwsh", "-NoProfile", "-File", verify], "full-gate.log")
    after = {name: S.sha(cli / name) for name in names}
    S.require(before == after, "Rebuild keeps the actual compiler/ownership assemblies")
    result = work / "tests/Sharpest.Compiler.Tests/TestResults/sharpest.trx"
    tree = ET.parse(result)
    ns = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
    counters = tree.find("t:ResultSummary/t:Counters", ns).attrib
    S.require(counters["total"] == counters["executed"] == counters["passed"], "Every full-gate case executed and passed")
    S.require(all(int(v) == 0 for k, v in counters.items() if k not in {"total", "executed", "passed"}), "No skip or other incomplete outcome")
    rows = tree.findall("t:Results/t:UnitTestResult", ns)
    S.require(len(rows) == int(counters["total"]) and all(r.attrib["outcome"] == "Passed" for r in rows), "Full TRX results")
    stdout = tree.find("t:ResultSummary/t:Output/t:StdOut", ns).text
    S.require("64-bit .NET 10.0.10" in stdout, "Actual language-test runtime")
    test_bin = result.parents[1] / "bin/Release/net10.0"
    S.require(all(S.sha(test_bin / name) == after[name] for name in names), "CLI and test output assembly identities")
    report = dict(kind="sequence-length-range-full-gate", adopted=False, timed=False,
        verify_source_sha256=S.sha(verify), counters=counters, trx_sha256=S.sha(result),
        runtime="10.0.10", compiler_assemblies=after, rebuild_keeps_assemblies=True,
        test_classes=dict(sorted(Counter(row.attrib["testName"].split(".")[3] for row in rows).items())),
        examples=[p.name for p in sorted((work / "artifacts/verify").glob("*.exe"))],
        external_libraries=[p.name for p in sorted((work / "artifacts/verify").glob("*.dll"))],
        scope="Unmodified complete verify.ps1, production test cases plus isolated candidate tests and signature assertion adaptation. No timing or whole-process memory acceptance.")
    S.save(destination / "full-gate-report.json", report)
    print(json.dumps(report, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("destination", type=Path)
    main(parser.parse_args().destination.resolve())
