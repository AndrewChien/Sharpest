"""Reject corrupted string evidence even after its hashes are recomputed."""
import argparse
import json
from pathlib import Path
import runpy
import shutil
import tempfile

api = runpy.run_path(str(Path(__file__).with_name("verify-strings-codegen.py")))
read = lambda path: json.loads(path.read_text(encoding="utf-8-sig"))


def write(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")


def run(source):
    digest = api["expected_digest"]()
    api["verify"](source, digest)
    rejected = []
    for case in ("digest", "coverage", "wrong-output", "duplicate-output", "missing-output", "wrong-layout",
                 "heap-bytes", "heap-flags", "static-allocation", "retained-block", "duplicate-heap", "missing-runner", "codegen-image"):
        with tempfile.TemporaryDirectory(prefix="sharpest-strings-evidence-") as temporary:
            target = Path(temporary) / "batch"
            shutil.copytree(source, target)
            summary, reports = read(target/"summary.json"), read(target/"reports.json")
            heap, layouts = read(target/"heap-observations.json"), read(target/"layouts.json")
            if case == "digest":
                reports[0]["Digest"] = "0"*16
            elif case == "coverage":
                reports[0]["Checks"] -= 1
            elif case == "wrong-output":
                reports[0]["Outputs"][0]["Actual"] += 1
            elif case == "duplicate-output":
                reports[0]["Outputs"][1] = reports[0]["Outputs"][0]
            elif case == "missing-output":
                reports[0]["Outputs"].pop()
            elif case == "wrong-layout":
                layouts["SharpestString"] = 8
            elif case == "heap-bytes":
                heap[0]["TotalRequestedBytes"] += 1
            elif case == "heap-flags":
                next(r for r in heap if r["Count"] == 257)["AllocationHistogram"] = {"257/0": 1}
            elif case == "static-allocation":
                next(r for r in heap if r["Export"] == "literal")["Allocations"] = 1
            elif case == "retained-block":
                heap[0]["RemainingBlocks"] = 1
            elif case == "duplicate-heap":
                heap[1] = heap[0]
            elif case == "missing-runner":
                del summary["SHA256"]["eng/strings-codegen.ps1"]
            else:
                path = target/"native/codegen/manifest.json"
                manifest = read(path)
                manifest["Binaries"][0]["SHA256"] = "0"*64
                write(path, manifest)
                summary["SHA256"]["native/codegen/manifest.json"] = api["sha"](path.read_bytes())
            for name, value in (("reports.json", reports), ("heap-observations.json", heap), ("layouts.json", layouts)):
                write(target/name, value)
                summary["SHA256"][name] = api["sha"]((target/name).read_bytes())
            write(target/"summary.json", summary)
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
