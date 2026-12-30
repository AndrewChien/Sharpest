"""Read-only byte and relocation checks for a freshly built sequence range study."""
import argparse
import hashlib
import importlib.util
import json
import re
import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


D = load("sequence_range_code", ROOT / "benchmarks/csv-row-scan/index-diagnose.py")
PE = load("sequence_range_pe", ROOT / "eng/verify-stack-probes.py").PE


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def require(value, message):
    if not value:
        raise ValueError(message)


def sharpest(folder, name):
    stem = folder / "libraries" / name
    obj = D.coff(stem.with_suffix(".obj"))
    image = PE(stem.with_suffix(".dll"))
    section = next(s for s in image.sections if s[0] == ".text")
    base = section[2]
    offset = image.offset(base)
    linked = image.data[offset:offset + len(obj["code"])]
    restored = bytearray(linked)
    rvas = {label: base + offset for offset, label in obj["functions"]}
    for relocation in obj["relocations"]:
        at = relocation["offset"]
        target = base + at + 4 + struct.unpack_from("<i", linked, at)[0] - relocation["addend"]
        if relocation["symbol"] in rvas:
            require(target == rvas[relocation["symbol"]], "Actual internal relocation target")
        restored[at:at + 4] = obj["code"][at:at + 4]
    require(bytes(restored) == obj["code"], "All linked object text bytes outside relocation fields")
    instructions = D.disassembly((folder / (name + ".object-disasm.log")).read_text(encoding="utf-8-sig"))
    cursor = 0
    for row in instructions:
        require(row["address"] == cursor and row["code"] == obj["code"][cursor:cursor + len(row["code"])],
                "Complete object disassembly bytes")
        cursor += len(row["code"])
    require(cursor == len(obj["code"]), "Complete object instruction coverage")
    result = {}
    for i, (start, label) in enumerate(obj["functions"]):
        end = obj["functions"][i + 1][0] if i + 1 < len(obj["functions"]) else len(obj["code"])
        rows = [r for r in instructions if start <= r["address"] < end]
        relocations = [r for r in obj["relocations"] if start <= r["offset"] < end]
        normalized, targets = D.normalize(obj["code"][start:end], relocations, start)
        result[label] = dict(rva=base + start, interval_bytes=end - start,
            records=len(rows), normalized=normalized, relocations=targets,
            self_calls=sum(r["asm"] == "call " + label for r in rows),
            saved_register_pushes=[r["asm"] for r in rows if r["asm"].startswith("push ")])
    return dict(object_bytes=stem.with_suffix(".obj").stat().st_size,
                dll_bytes=stem.with_suffix(".dll").stat().st_size, text_bytes=section[1], functions=result)


def rust(folder):
    data = (folder / "libraries/rust.o").read_bytes()
    machine, count, _, symbols_at, symbol_count = struct.unpack_from("<HHIII", data)
    require(machine == 0x8664, "Rust x64 COFF object")
    strings = symbols_at + symbol_count * 18
    symbols = {}
    index = 0
    while index < symbol_count:
        at = symbols_at + index * 18
        name = data[at:at + 8]
        if name[:4] == bytes(4):
            start = strings + struct.unpack_from("<I", name, 4)[0]
            label = data[start:data.index(0, start)].decode("ascii")
        else:
            label = name.rstrip(b"\0").decode("ascii")
        value, section, _, _, aux = struct.unpack_from("<IhHBB", data, at + 8)
        symbols[index] = (label, value, section)
        index += 1 + aux
    image = PE(folder / "libraries/rust.dll")
    image_base = struct.unpack_from("<Q", image.data, image.optional + 24)[0]
    instructions = D.disassembly((folder / "rust.disasm.log").read_text(encoding="utf-8-sig"))
    output = {}
    for suffix in ["4read", "12read_entries"]:
        selected = [(index, symbol) for index, symbol in symbols.items() if symbol[0].endswith(suffix)]
        require(len(selected) == 1, "One Rust reading function symbol")
        _, (label, value, section) = selected[0]
        require(0 < section <= count and value == 0, "Whole Rust function COMDAT section")
        at = 20 + (section - 1) * 40
        size, raw, relocations = struct.unpack_from("<III", data, at + 16)
        n = struct.unpack_from("<H", data, at + 32)[0]
        code = data[raw:raw + size]
        entries = []
        for i in range(n):
            offset, target, kind = struct.unpack_from("<IIH", data, relocations + i * 10)
            require(kind == 4 and offset <= len(code) - 4 and symbols[target][0] == label,
                    "Only complete Rust self-call REL32 relocations")
            entries.append(offset)
        parts = []
        cursor = 0
        for offset in sorted(entries):
            parts += [re.escape(code[cursor:offset]), b"[\\s\\S]{4}"]
            cursor = offset + 4
        parts.append(re.escape(code[cursor:]))
        matches = list(re.finditer(b"".join(parts), image.data))
        require(len(matches) == 1, "Unique actual Rust function bytes excluding explicit self-call relocations")
        offset = matches[0].start()
        section = next(s for s in image.sections if s[4] <= offset < s[4] + s[3])
        rva = section[2] + offset - section[4]
        start, actual = image.function(rva)
        require(start == rva and len(actual) == len(code), "Same actual Rust unwind function boundary")
        for at in entries:
            target = rva + at + 4 + struct.unpack_from("<i", actual, at)[0]
            require(target == rva + struct.unpack_from("<i", code, at)[0], "Actual Rust self-call target and addend")
        rows = [r for r in instructions if image_base + rva <= r["address"] < image_base + rva + len(code)]
        cursor = 0
        for row in rows:
            require(row["address"] == image_base + rva + cursor and row["code"] == actual[cursor:cursor + len(row["code"])],
                    "Every actual Rust instruction byte")
            cursor += len(row["code"])
        require(cursor == len(code), "Complete Rust disassembly coverage")
        output[suffix] = dict(symbol=label, rva=rva, bytes=len(code), records=len(rows), self_calls=len(entries))
    return output


def inspect(folder, array_conversion=False):
    fingerprints = json.loads((folder / "actual.json").read_text(encoding="utf-8-sig"))
    for name in ["parent", "candidate", "rust"]:
        for suffix, digest in fingerprints["libraries"][name].items():
            require(sha(folder / "libraries" / (name + suffix)) == digest, "Exact inspected library identity")
        for kind, suffix in [("disassembly", ".disasm.log"), ("object_disassembly", ".object-disasm.log"), ("pe", ".pe.log")]:
            require(sha(folder / (name + suffix)) == fingerprints[kind][name], "Exact inspected disassembly identity")
    before = (folder / "libraries/parent.ll").read_bytes()
    after = (folder / "libraries/candidate.ll").read_bytes()
    expected_ranges = 2 if array_conversion else 4
    require(after.count(b" range(i32 0, -2147483648)") == expected_ranges and
            after.replace(b" range(i32 0, -2147483648)", b"") == before,
            "Only the expected internal sequence parameter range attributes differ in unoptimized IR")
    modules = {name: sharpest(folder, name) for name in ["parent", "candidate"]}
    require(modules["parent"]["functions"].keys() == modules["candidate"]["functions"].keys(), "Same complete Sharpest symbol set")
    unchanged = [name for name, a in modules["parent"]["functions"].items()
        if (a["normalized"], a["relocations"]) == (modules["candidate"]["functions"][name]["normalized"], modules["candidate"]["functions"][name]["relocations"])]
    return dict(kind="sequence-length-range-static", adopted=False, timed=False, production_change=False,
                modules=modules, normalized_unchanged=unchanged, rust=rust(folder),
                scope="Symbol intervals include alignment. Static calls and bytes are not measured runtime or whole-process memory.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--array-conversion", action="store_true", help="Inspect the two array-length ranges of the IntoArray study")
    args = parser.parse_args()
    print(json.dumps(inspect(args.folder.resolve(), args.array_conversion), indent=2))
