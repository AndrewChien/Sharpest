"""Match Rust growth COFF bytes/relocations to the actual linked growth path.

Replay requires the independently archived list_add_cold_growth study.
"""
import argparse
import json
from pathlib import Path
import re
import struct

import list_add_cold_growth as C


def body(image, instructions, rva):
    base = struct.unpack_from("<Q", image.data, image.optional+24)[0]
    start, code = image.function(rva)
    C.V.need(start == rva, "Actual function entry equals its unwind start")
    rows = [r for r in instructions if base+rva <= r["address"] < base+rva+len(code)]
    cursor = 0
    for row in rows:
        C.V.need(row["address"] == base+rva+cursor and row["code"] == code[cursor:cursor+len(row["code"])], "Every actual function instruction byte")
        cursor += len(row["code"])
    C.V.need(cursor == len(code), "Complete actual function disassembly coverage")
    return code, rows


def split_codegen(folder, verified):
    result = {}
    for kind in C.V.NAMES:
        raw = (folder/f"candidate-{kind}-o2.ll").read_text(encoding="utf-8-sig")
        optimized = (folder/f"candidate-{kind}-o2.codegen.ll").read_text(encoding="utf-8-sig")
        names = re.findall(r"^define internal \{ ptr, i32 \} @(sharpest_list_grow\d+)\(ptr %data, i32 %capacity\) noinline cold \{$", raw, re.MULTILINE)
        functions = verified["static"][kind]["candidate"]["functions"]
        C.V.need(set(names) == {n for n in functions if n.startswith("sharpest_list_grow")} and len(names) == 2,
            "Exactly the two independent split-growth helpers")
        image = C.I.PE(folder/f"candidate-{kind}-o2.dll")
        instructions = C.I.D.disassembly((folder/f"candidate-{kind}.disasm.log").read_text(encoding="utf-8-sig"))
        helpers = {}
        for name in names:
            helper = re.search(r"^define[^\n]*@"+re.escape(name)+r"\([^\n]*\n.*?^\}", optimized, re.MULTILINE | re.DOTALL)
            C.V.need(helper is not None and "%list" not in helper[0] and "sret(" not in helper[0], "No list location or sret in optimized growth")
            code, rows = body(image, instructions, functions[name]["rva"])
            first_ret = next(i for i, r in enumerate(rows) if r["asm"] == "ret")
            last_call = max(i for i in range(first_ret) if rows[i]["asm"].startswith("call "))
            epilogue = [r["asm"] for r in rows[last_call+1:first_ret+1]]
            C.V.need(sum(r.startswith("mov edx,") for r in epilogue) == 1 and all(
                r.startswith(("mov edx,", "add rsp,", "pop ")) or r == "ret" for r in epilogue),
                "Matched x64 helper returns allocator RAX and capacity EDX without an output-buffer write")
            helpers[name] = dict(rva=functions[name]["rva"], bytes=len(code), records=len(rows), return_epilogue=epilogue)
        result[kind] = dict(helpers=helpers)
        if kind == "lists":
            grow = re.search(r"^define[^\n]*@sharpest_export_grow\([^\n]*\n.*?^\}", optimized, re.MULTILINE | re.DOTALL)
            C.V.need(grow is not None and "alloca " not in grow[0] and "%sharpest.list" not in grow[0],
                "List grow task keeps its handle in SSA without a list stack slot")
            result[kind]["grow_list_stack_slot"] = False
    return result


def inspect(folder, pin):
    # Complete semantic replay also fixes every source, image and disassembly.
    verified = C.verify(folder, pin)
    sharpest = {}
    for kind in C.V.NAMES:
        sharpest[kind] = {}
        for side in ["parent", "candidate"]:
            image = C.I.PE(folder/f"{side}-{kind}-o2.dll")
            instructions = C.I.D.disassembly((folder/f"{side}-{kind}.disasm.log").read_text(encoding="utf-8-sig"))
            sharpest[kind][side] = {}
            for name in C.V.NAMES[kind]:
                rva = image.export(name)
                code, rows = body(image, instructions, rva)
                sharpest[kind][side][name] = dict(rva=rva, bytes=len(code), records=len(rows),
                    pushes=[r["asm"] for r in rows if r["asm"].startswith("push ")])
    image = C.I.PE(folder/"rust_o2.dll")
    data = (folder/"rust_o2.o").read_bytes()
    machine, section_count, _, table, number = struct.unpack_from("<HHIII", data)
    C.V.need(machine == 0x8664, "Rust x64 COFF")
    strings = table+18*number
    symbols = {}
    i = 0
    while i < number:
        at = table+18*i
        raw = data[at:at+8]
        label = (data[strings+struct.unpack_from("<I", raw, 4)[0]:].split(b"\0", 1)[0]
                 if raw[:4] == bytes(4) else raw.rstrip(b"\0")).decode("ascii")
        value, section, kind, _, aux = struct.unpack_from("<IhHBB", data, at+8)
        symbols[i] = (label, value, section, kind)
        i += 1+aux
    selected = {"grow_one": [(index, s) for index, s in symbols.items() if "grow_one" in s[0] and "5lists5EntryE" in s[0]],
                **{key: [(index, s) for index, s in symbols.items() if key in s[0] and s[3] == 32]
                   for key in ["grow_amortized", "finish_grow"]}}
    base = struct.unpack_from("<Q", image.data, image.optional+24)[0]
    instructions = C.I.D.disassembly((folder/"rust-lists.disasm.log").read_text(encoding="utf-8-sig"))
    output = {}
    targets = {}
    text = next(s for s in image.sections if s[0] == ".text")
    linked = image.data[text[4]:text[4]+text[1]]
    for key, found in selected.items():
        C.V.need(len(found) == 1, "One Rust "+key+" symbol")
        _, (label, value, section, _) = found[0]
        C.V.need(value == 0 and 0 < section <= section_count, "Whole Rust growth COMDAT")
        header = 20+40*(section-1)
        size, raw, reloc = struct.unpack_from("<III", data, header+16)
        n = struct.unpack_from("<H", data, header+32)[0]
        code = data[raw:raw+size]
        entries = []
        for j in range(n):
            offset, symbol, kind = struct.unpack_from("<IIH", data, reloc+10*j)
            C.V.need(kind == 4 and offset <= len(code)-4 and symbol in symbols, "Rust REL32 growth relocation")
            entries.append((offset, symbols[symbol][0]))
        cursor = 0
        parts = []
        for offset, _ in sorted(entries):
            parts += [re.escape(code[cursor:offset]), b"[\\s\\S]{4}"]
            cursor = offset+4
        parts.append(re.escape(code[cursor:]))
        matches = list(re.finditer(b"".join(parts), linked))
        C.V.need(len(matches) == 1, "Unique complete linked Rust "+key+" bytes")
        rva = text[2]+matches[0].start()
        actual, rows = body(image, instructions, rva)
        C.V.need(len(actual) == len(code), "Actual Rust growth unwind boundary")
        targets[key] = {name: rva+offset+4+struct.unpack_from("<i", actual, offset)[0] for offset, name in entries}
        output[key] = dict(symbol=label, rva=rva, bytes=len(code), records=len(rows), relocations=targets[key])
    for caller, callee in [("grow_one", "grow_amortized"), ("grow_amortized", "finish_grow")]:
        C.V.need(targets[caller][output[callee]["symbol"]] == output[callee]["rva"], "Actual Rust growth helper target")
    start, code = image.function(image.export("grow"))
    grow_calls = [r for r in instructions if base+start <= r["address"] < base+start+len(code) and r["code"][:1] == b"\xe8"]
    C.V.need(any(r["address"]-base+5+struct.unpack_from("<i", r["code"], 1)[0] == output["grow_one"]["rva"] for r in grow_calls), "Actual Rust grow export calls the matched Entry growth helper")
    result = dict(verified=verified, sharpest_exports=sharpest, rust_growth=output, timed=False, adopted=False)
    if verified.get("growth_variant") == "split":
        result["split_codegen"] = split_codegen(folder, verified)
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--manifest-sha256", required=True)
    args = parser.parse_args()
    print(json.dumps(inspect(args.folder.resolve(), args.manifest_sha256), ensure_ascii=False, indent=2))
