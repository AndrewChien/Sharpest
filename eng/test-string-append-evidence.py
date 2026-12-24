"""Exercise semantic rejection after tampered evidence has been rehashed."""
import argparse
import copy
import json
from pathlib import Path
import runpy
import shutil
import tempfile

api = runpy.run_path(str(Path(__file__).with_name("verify-string-append.py")))


def write(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")


def run(source):
    api["verify"](source)
    rejected = []
    with tempfile.TemporaryDirectory(prefix="sharpest-append-evidence-") as temporary:
        target = Path(temporary)/"batch"
        shutil.copytree(source, target)
        original = api["read"](source/"summary.json")
        cases = ("scope", "settings", "missing-source", "wrong-output", "duplicate-output", "missing-output",
                 "wrong-heap-output", "wrong-allocation", "wrong-flags", "retained-block", "duplicate-heap",
                 "wrong-peak", "wrong-image", "extra-file", "wrong-realloc")
        if "Verification" in original:
            cases += ("regression-count", "missing-trx", "example-codegen")
        for case in cases:
            summary = copy.deepcopy(original)
            changed = None
            if case == "scope":
                summary["FullAcceptance"] = True
            elif case == "settings":
                summary["Settings"]["Optimization"] = "O0"
            elif case == "missing-source":
                del summary["SHA256"]["sources/eng/string-append.ps1"]
            elif case == "regression-count":
                summary["Verification"]["Tests"] -= 1
            elif case == "missing-trx":
                del summary["SHA256"]["verification/tests/full.trx"]
            elif case == "example-codegen":
                changed = "verification/example-codegen.json"
                value = api["read"](source/changed)
                value[0]["CurrentTextSHA256"] = "0"*64
            elif case in ("wrong-output", "duplicate-output", "missing-output"):
                changed = "reports.json"
                value = api["read"](source/changed)
                rows = value[0]["Outputs"]
                if case == "wrong-output": rows[0]["Actual"] += 1
                elif case == "duplicate-output": rows[1] = rows[0]
                else: rows.pop()
            elif case == "wrong-image":
                changed = "native/codegen/manifest.json"
                value = api["read"](source/changed)
                value["Binaries"][0]["SHA256"] = "0"*64
            elif case == "extra-file":
                (target/"unhashed.txt").write_text("unexpected", encoding="utf-8")
            else:
                changed = "heap-observations.json"
                value = api["read"](source/changed)
                row = next(r for r in value if r["Export"] == "append" and r["Count"] == 257 and r["Seed"] == 0)
                if case == "wrong-heap-output": row["Output"] += 1
                elif case == "wrong-allocation": row["TotalRequestedBytes"] += 1
                elif case == "wrong-realloc": row["TotalResizeRequestedBytes"] += 1
                elif case == "wrong-flags": row["AllocationHistogram"] = {"769/8": 1}
                elif case == "retained-block": row["RemainingBlocks"] = 1
                elif case == "duplicate-heap": value[1] = value[0]
                elif case == "wrong-peak": row["PeakLiveRequestedBytes"] -= 1
                else: raise ValueError(case)
            if changed:
                write(target/changed, value)
                summary["SHA256"][changed] = api["sha"](target/changed)
            write(target/"summary.json", summary)
            try:
                api["verify"](target)
            except ValueError:
                rejected.append(case)
            else:
                raise ValueError(f"corruption accepted: {case}")
            if changed: shutil.copyfile(source/changed, target/changed)
            if case == "extra-file": (target/"unhashed.txt").unlink()
    return dict(Rejected=len(rejected), Cases=rejected)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    print(json.dumps(run(parser.parse_args().directory.resolve()), indent=2))
