"""Build/replay actual array conversions and unchanged real-module controls for length ranges."""
import argparse
import json
from pathlib import Path
import shutil

from sequence_length_range_heap import B, S, PE, ROOT

TASKS = {
    "into-array": (["benchmarks/into-array/Kernels.sp"],
        ["full=Sharpest.IntoArray.Kernels.Full", "spare=Sharpest.IntoArray.Kernels.Spare", "entries=Sharpest.IntoArray.Kernels.Entries"]),
    "fastenshtein": (["modules/Fastenshtein/StaticLevenshtein.sp"], ["distance=Fastenshtein.Levenshtein.Distance"]),
    "reusable": (["modules/Fastenshtein/ReusableLevenshtein.sp", "benchmarks/fastenshtein/reusable/Api.sp"], ["check=ReusableApi.Check"]),
    "csv": (["lib/Sharpest.Text/Utf16String.sp", *["modules/TinyCsvParser/" + name + ".sp" for name in
        ["CsvMappingError", "CsvFieldRange", "CsvOptions", "CsvTokenizer", "CsvBufferReader", "CsvRow"]], "benchmarks/csv-row-scan/Kernels.sp"], ["csv_scan=CsvRowScan.Scan"]),
    "utf-buffer": (["examples/utf-transcode-buffer/Api.sp", "lib/Sharpest.Text/UtfTranscoder.sp", "lib/Sharpest.Text/Utf8.sp"],
        ["decode=Sharpest.Text.Native.Api.Decode", "encode=Sharpest.Text.Native.Api.Encode"]),
}


def text(path):
    pe = PE(path)
    _, size, rva, _, _ = next(section for section in pe.sections if section[0] == ".text")
    offset = pe.offset(rva)
    return pe.data[offset:offset + size]


def prepare(built, folder):
    S.require(not folder.exists(), "Destination must not exist")
    folder.mkdir(parents=True)
    source = folder / "source"
    sources = sorted({name for files, _ in TASKS.values() for name in files} |
        {"benchmarks/into-array/main.rs", "eng/candidates/sequence_length_range_modules.py",
         "eng/candidates/sequence_length_range_heap.py", "eng/candidates/SequenceLengthRangeHeapHost.cs",
         "eng/candidates/build_sequence_length_range.py", "eng/candidates/sequence-length-range.py",
         "benchmarks/sequence-batches/study.py", "eng/verify-stack-probes.py"})
    for name in sources:
        target = source / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / name, target)
    compilers = {"parent": ROOT / "src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll",
                 "candidate": built / "workspace/src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll"}
    compiler_identity = {name: S.sha(cli.parent / "Sharpest.Compiler.dll") for name, cli in compilers.items()}
    S.save(folder / "compiler.json", dict(paths={name: str(cli) for name, cli in compilers.items()}, sha256=compiler_identity))
    for name, (files, exports) in TASKS.items():
        for profile in ["dev", "release"]:
            native = folder / name / profile / "libraries"
            native.mkdir(parents=True)
            for side, cli in compilers.items():
                args = ["dotnet", cli, "build-library", *[source / f for f in files], "--profile", profile]
                for export in exports:
                    args += ["--export", export]
                B.run(folder, [*args, "-o", native / (side + ".dll")], name + "-" + profile + "-" + side + ".log",
                    {"SHARPEST_TARGET_CPU": "x86-64", "SHARPEST_TARGET_FEATURES": "+cx16,+sse,+sse2,+sse3,+sahf"})
    arrays = folder / "into-array/release"
    B.run(arrays, ["rustc", source / "benchmarks/into-array/main.rs", "--edition=2024", "--crate-type=cdylib",
        "--crate-name=rust", "-C", "opt-level=2", "-C", "panic=abort", "-C", "codegen-units=1", "-C", "target-cpu=x86-64",
        "-C", "target-feature=+cmpxchg16b,+sse,+sse2,+sse3", "--emit=link,obj,llvm-ir,asm", "-o", arrays / "libraries/rust.dll"], "rust.log")
    S.save(arrays / "actual.json", dict(libraries={name: {suffix: S.sha(arrays / "libraries" / (name + suffix))
        for suffix in [".dll", ".ll", ".obj", ".o"] if (arrays / "libraries" / (name + suffix)).is_file()}
        for name in ["parent", "candidate", "rust"]}))
    S.require(all(S.sha(cli.parent / "Sharpest.Compiler.dll") == compiler_identity[name] for name, cli in compilers.items()), "Actual compiler identities remain fixed")
    S.save(folder / "prepared.json", S.inventory(folder))


def verify(folder):
    for name, digest in S.read(folder / "prepared.json").items():
        S.require(S.sha(folder / name) == digest, "Exact module input " + name)
    results = []
    for name in TASKS:
        for profile in ["dev", "release"]:
            native = folder / name / profile / "libraries"
            before, after = (native / "parent.ll").read_bytes(), (native / "candidate.ll").read_bytes()
            attributes = after.count(b" range(i32 0, -2147483648)")
            S.require(after.replace(b" range(i32 0, -2147483648)", b"") == before, "Only internal parameter ranges may differ")
            comparisons = {suffix: (native / ("parent" + suffix)).read_bytes() == (native / ("candidate" + suffix)).read_bytes()
                           for suffix in [".ll", ".codegen.ll", ".obj"]}
            same_text = text(native / "parent.dll") == text(native / "candidate.dll")
            if name == "into-array":
                S.require(attributes == 2, "The two recursive array length parameters carry ranges")
            else:
                S.require(attributes == 0 and all(comparisons.values()) and same_text, "Unchanged real-module compilation control")
            results.append(dict(task=name, profile=profile, range_parameters=attributes, identical=comparisons,
                linked_text_identical=same_text, objects={side: (native / (side + ".obj")).stat().st_size for side in ["parent", "candidate"]},
                text_bytes={side: len(text(native / (side + ".dll"))) for side in ["parent", "candidate"]}))
    return dict(primary="Rust", adopted=False, timed=False, modules=results,
        scope="Actual paired compilation and complete linked text for four real-module controls; isolated array-conversion range effects. Runtime validation is separate. No timing or process-memory claim.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["prepare", "verify"])
    parser.add_argument("paths", nargs="+", type=Path)
    args = parser.parse_args()
    paths = [path.resolve() for path in args.paths]
    if args.mode == "prepare":
        S.require(len(paths) == 2, "prepare <built-study> <new-dir>")
        prepare(*paths)
    else:
        S.require(len(paths) == 1, "verify <prepared-dir>")
        print(json.dumps(verify(paths[0]), indent=2))
