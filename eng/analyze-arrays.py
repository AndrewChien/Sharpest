"""Verify every timed output and report paired process means against Rust."""
import argparse
import hashlib
import json
import math
import random
import statistics
from pathlib import Path

def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest().upper()

def oracle(export,count,seed):
    if export=="integers": return (count*seed+17*count*(count-1)//2)&65535
    return sum(((seed+17*i)&65535)^((seed-3*i)&65535) for i in range(count))&65535

def analyze(directory):
    sampling=directory/"process-sampling"
    records=[json.loads(path.read_text(encoding="utf-8-sig")) for path in sorted(sampling.glob("[0-9]*-*.json"))]
    indices=sorted({record["ProcessIndex"] for record in records})
    assert indices==list(range(len(indices))) and len(records)==len(indices)*2 and len(indices)>0
    seen=set()
    means={export:{} for export in ("integers","points")}
    validated=0
    for record in records:
        key=(record["ProcessIndex"],record["Implementation"])
        assert key not in seen and key[1] in ("Sharpest","Rust")
        seen.add(key)
        assert record["PrimaryBaseline"]=="Rust" and record["FullAcceptance"] is False
        assert record["BinarySHA256"]==sha(directory/"native"/(key[1].lower()+".dll"))
        assert record["ProbeSHA256"]==sha(directory/"sources/benchmarks/arrays/Probe.cs")
        assert record["CallsPerBatch"]==32 and record["WarmupsPerKernel"]==10 and len(record["Samples"])==30
        cases={(export,7+i*7919) for export in means for i in range(15)}
        samples={export:[] for export in means}
        for sample in record["Samples"]:
            case=(sample["Export"],sample["Seed"])
            assert case in cases
            cases.remove(case)
            expected=oracle(case[0],sample["Count"],case[1])
            assert sample["Count"]==65536 and sample["Expected"]==expected
            assert len(sample["Actual"])==32 and all(value==expected for value in sample["Actual"])
            elapsed=sample["BatchElapsedMs"]
            assert math.isfinite(elapsed) and elapsed>0
            samples[case[0]].append(elapsed/32)
            validated+=32
        for export,values in samples.items(): means[export][key]=statistics.mean(values)
    assert seen=={(i,name) for i in indices for name in ("Sharpest","Rust")}
    result={}
    for export,values in means.items():
        pairs=[(values[(i,"Sharpest")],values[(i,"Rust")]) for i in indices]
        logs=[math.log(s/r) for s,r in pairs]
        rng=random.Random(20261224)
        boot=sorted(math.exp(statistics.mean(rng.choices(logs,k=len(logs)))) for _ in range(10000))
        result[export]={"SharpestProcessMeanMedianMs":statistics.median(s for s,r in pairs),
                        "RustProcessMeanMedianMs":statistics.median(r for s,r in pairs),
                        "PairedGeometricMeanRatio":math.exp(statistics.mean(logs)),
                        "BootstrapOneSidedUpper975":boot[9749],"PairedProcessMeanMs":pairs}
    files={p.name:sha(p) for p in sorted(sampling.iterdir()) if p.is_file() and p.name!="analysis.json"}
    return {"PrimaryBaseline":"Rust","FullAcceptance":False,"ProcessPairs":len(indices),"VerifiedTimedOutputs":validated,
            "Cases":result,"Files":files,"Scope":"Exploratory paired processes; two preselected array kernels, 97.5% one-sided bootstrap per case (Bonferroni for two); no memory claim or full acceptance."}

if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory",type=Path)
    parser.add_argument("--save",action="store_true")
    args=parser.parse_args()
    report=analyze(args.directory.resolve())
    text=json.dumps(report,ensure_ascii=False,indent=2)
    if args.save:
        with (args.directory/"process-sampling/analysis.json").open("x",encoding="utf-8") as file: file.write(text+"\n")
    print(text)
