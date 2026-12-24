"""Reject corrupt UTF-8 evidence even when its file hashes are recomputed."""
import argparse
import json
from pathlib import Path
import runpy
import shutil
import tempfile

api = runpy.run_path(str(Path(__file__).with_name("verify-utf8-codegen.py")))
read = lambda p: json.loads(p.read_text(encoding="utf-8-sig"))


def write(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def run(source):
    digest = api["expected_digest"]()
    api["verify"](source, digest)
    rejected = []
    for case in ("digest", "coverage", "wrong-output", "duplicate-output", "missing-output", "utf16-count",
                 "heap-bytes", "heap-flags", "duplicate-heap", "missing-runner", "codegen-image"):
        with tempfile.TemporaryDirectory(prefix="sharpest-utf8-evidence-") as temporary:
            target = Path(temporary) / "evidence"
            shutil.copytree(source, target)
            summary = read(target / "summary.json")
            reports = read(target / "reports.json")
            heap = read(target / "heap-observations.json")
            if case == "digest":
                reports[0]["Digest"] = "0000000000000000"
            elif case == "coverage":
                reports[0]["ValidScalars"] -= 1
            elif case == "wrong-output":
                reports[0]["Outputs"][0]["Actual"] += 1
                reports[0]["Outputs"][0]["Expected"] += 1
            elif case == "duplicate-output":
                reports[0]["Outputs"][1] = reports[0]["Outputs"][0]
            elif case == "missing-output":
                reports[0]["Outputs"].pop()
            elif case == "utf16-count":
                next(row for row in reports[0]["Outputs"] if row["Kind"] == 1 and row["Length"] == 3)["Utf16CodeUnits"] = 3
            elif case == "heap-bytes":
                heap[0]["TotalRequestedBytes"] += 1
            elif case == "heap-flags":
                next(row for row in heap if row["Count"] == 257)["AllocationHistogram"] = {"257/0": 1}
            elif case == "duplicate-heap":
                heap[1] = heap[0]
            elif case == "missing-runner":
                del summary["SHA256"]["eng/utf8-codegen.ps1"]
            elif case == "codegen-image":
                path = target / "native/codegen/manifest.json"
                manifest = read(path)
                manifest["Binaries"][0]["SHA256"] = "0" * 64
                write(path, manifest)
                summary["SHA256"]["native/codegen/manifest.json"] = api["sha"](path.read_bytes())
            write(target / "reports.json", reports)
            write(target / "heap-observations.json", heap)
            for name in ("reports.json", "heap-observations.json"):
                summary["SHA256"][name] = api["sha"]((target / name).read_bytes())
            write(target / "summary.json", summary)
            try:
                api["verify"](target, digest)
            except ValueError:
                rejected.append(case)
            else:
                raise ValueError(f"corruption accepted: {case}")
    return dict(Rejected=len(rejected), Cases=rejected)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    print(json.dumps(run(args.directory.resolve()), indent=2))
