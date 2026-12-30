"""Build original-ABI growth inputs from a pinned, validated split-growth study.

First run list_add_cold_growth.py prepare --split-growth (optionally --full-gate).
Historical prepare requires restoring that study. Replay needs this input archive.
No timers, execution-setting changes, performance qualification or adoption.
"""
import argparse
import json
from pathlib import Path
import shutil

import inspect_list_add_cold_growth as I

C = I.C
H = C.H.H


def prepare(origin, pin, folder):
    validated = I.inspect(origin, pin)
    C.V.need(validated["verified"].get("growth_variant") == "split" and not folder.exists(), "Validated split candidate and new input directory")
    folder.mkdir(parents=True)
    work = origin/"workspace"
    identity = C.V.read(origin/"identity.json")
    sources = folder/"source"
    for name in [*C.OWN, *C.SPLIT, "eng/candidates/inspect_list_add_cold_growth.py", "eng/candidates/list_add_growth_inputs.py"]:
        target = sources/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(C.ROOT/name, target)
    for side, path in [("parent", origin/"parent-cli"), ("candidate", work/"src/Sharpest.Cli/bin/Release/net10.0")]:
        target = folder/"compilers"/side
        target.mkdir(parents=True)
        for name in ["Sharpest.Compiler.dll", "Sharpest.Ownership.dll"]:
            shutil.copy2(path/name, target/name)
    clis = {"parent": origin/"parent-cli/sharpest.dll", "candidate": work/"src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll"}
    env = dict(SHARPEST_TARGET_CPU="x86-64", SHARPEST_TARGET_FEATURES="+cx16,+sse,+sse2,+sse3,+sahf")
    for kind in C.V.NAMES:
        built = folder/kind
        libraries = built/"libraries"
        libraries.mkdir(parents=True)
        for name in ["Kernels.sp", "main.rs"]:
            target = sources/f"benchmarks/{kind}/{name}"
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(work/f"benchmarks/{kind}/{name}", target)
        for side, cli in clis.items():
            args = ["dotnet", "exec", "--fx-version", "10.0.10", cli, "build-library", sources/f"benchmarks/{kind}/Kernels.sp",
                    "--profile", "release", "-o", libraries/(side+".dll")]
            ns = "Sharpest.Lists" if kind == "lists" else "Sharpest.IntoArray"
            for name in C.V.NAMES[kind]:
                args += ["--export", name+"="+ns+".Kernels."+name.title()]
            C.V.command(built, args, side+"-build.log", env)
        C.V.command(built, ["rustc", sources/f"benchmarks/{kind}/main.rs", "--edition=2024", "--crate-type=cdylib", "--crate-name", "rust",
            "-C", "opt-level=2", "-C", "panic=abort", "-C", "codegen-units=1", "-C", "target-cpu=x86-64",
            "-C", "target-feature=+cmpxchg16b,+sse,+sse2,+sse3", "--emit=link,obj,llvm-ir,asm", "--out-dir", libraries], "rust-build.log")
        for side in ["parent", "candidate", "rust"]:
            C.V.command(built, [C.dumpbin(), "/nologo", "/disasm", libraries/(side+".dll")], side+".disasm.log")
            if side != "rust":
                C.V.command(built, [C.dumpbin(), "/nologo", "/disasm", libraries/(side+".obj")], side+".object-disasm.log")
        C.V.save(built/"actual.json", dict(libraries={side: {suffix: C.V.sha(libraries/(side+suffix))
            for suffix in ([".dll", ".o", ".ll"] if side == "rust" else [".dll", ".obj", ".ll"])} for side in ["parent", "candidate", "rust"]}))
        H.prepare(built, folder/(kind+"-heap"), kind)
    C.V.need(all(C.V.sha(path.parent/"Sharpest.Compiler.dll") == identity["compilers"][side] for side, path in clis.items()), "Validated actual compilers remain unchanged")
    C.V.save(folder/"identity.json", dict(origin_manifest_sha256=pin, origin_identity_sha256=C.V.sha(origin/"identity.json"),
        compilers=identity["compilers"], growth_variant="split", complete_gate=identity.get("complete_gate", False), primary="Rust"))
    C.V.save(folder/"manifest.json", {p.relative_to(folder).as_posix(): C.V.sha(p) for p in sorted(folder.rglob("*")) if p.is_file()})


def verify(folder, pin):
    C.V.need(C.V.sha(folder/"manifest.json") == pin and C.V.read(folder/"manifest.json") == {
        p.relative_to(folder).as_posix(): C.V.sha(p) for p in folder.rglob("*") if p.is_file() and p != folder/"manifest.json"}, "Pinned complete normal-ABI archive")
    identity = C.V.read(folder/"identity.json")
    C.V.need(identity["growth_variant"] == "split" and identity["primary"] == "Rust", "Declared split-growth inputs")
    for side, digest in identity["compilers"].items():
        C.V.need(C.V.sha(folder/"compilers"/side/"Sharpest.Compiler.dll") == digest, "Actual normal-ABI compiler identity")
    resources = {kind: H.verify(folder/(kind+"-heap")) for kind in C.V.NAMES}
    modules = {}
    exports = {}
    for kind in C.V.NAMES:
        built = folder/kind
        modules[kind] = {side: C.I.sharpest(built, side) for side in ["parent", "candidate"]}
        exports[kind] = {}
        for side in ["parent", "candidate", "rust"]:
            image = C.I.PE(built/"libraries"/(side+".dll"))
            rows = C.I.D.disassembly((built/(side+".disasm.log")).read_text(encoding="utf-8-sig"))
            exports[kind][side] = {}
            for name in C.V.NAMES[kind]:
                rva = image.export(name)
                code, instructions = I.body(image, rows, rva)
                exports[kind][side][name] = dict(rva=rva, bytes=len(code), records=len(instructions))
    return dict(primary="Rust", abi="Original two-int exports; no full-value output parameter", timed=False, adopted=False,
        resources=resources, modules=modules, exports=exports,
        scope="Fresh original-source six DLLs, complete folded returns and calibrated target-module heap requests. Full fields are checked separately by the originating study; no timing or whole-process memory qualification.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["prepare", "verify"])
    parser.add_argument("paths", nargs="+", type=Path)
    parser.add_argument("--manifest-sha256", required=True)
    args = parser.parse_args()
    paths = [p.resolve() for p in args.paths]
    if args.mode == "prepare":
        C.V.need(len(paths) == 2, "prepare <validated-study> <new-input-dir>")
        prepare(*paths[:1], args.manifest_sha256, paths[1])
    else:
        C.V.need(len(paths) == 1, "verify <normal-input-dir>")
        print(json.dumps(verify(paths[0], args.manifest_sha256), ensure_ascii=False, indent=2))
