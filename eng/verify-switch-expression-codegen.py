"""Recheck scalar switch outputs and inspect the actual Rust/Sharpest DLLs."""
import argparse
import hashlib
import itertools
import json
import re
import runpy
import struct
from pathlib import Path


EXPORTS = ['dense', 'ranges', 'guarded', 'owned']
ROUNDS = [-1, 0, 1, 7, 8, 15, 16, 31, 32, 33, 257, 4096, 65536]
SEEDS = [-2147483648, -17, 0, 7, 2147483647, 63, 64, 127, 128, 511, 512, 1023, 1024, 4095, 4096]


def oracle(export, rounds, seed):
    if rounds < 0:
        return -1
    total = marker = 0
    for step in range(rounds):
        value = (seed + 17 * step) % 65536
        if export == 'dense':
            result = [11, 23, 7, 19, 41, 3, 31, 13][value % 8]
        elif export == 'ranges':
            if value < 64:
                result = 3 * value
            elif 128 <= value < 512:
                result = value ^ 85
            elif 1024 <= value <= 4095:
                result = value + 7
            elif value % 2 == 0:
                result = value // 2
            else:
                result = 5 * value
        elif export == 'guarded':
            marker += 1 if value < 4 else 2
            result = marker if value < 4 else value + marker
            marker %= 256
        else:
            assert export == 'owned'
            result = 31 if value % 8 == 0 else (3 * value + 1) % 65536
        total += result
    return total % 65536


def verify(batch, eng):
    read = lambda p: json.loads(p.read_text(encoding='utf-8-sig'))
    PE = runpy.run_path(str(eng / 'verify-stack-probes.py'))['PE']
    rows = read(batch / 'outputs.json')
    keys = set()
    for row in rows:
        key = row['Implementation'], row['Export'], row['Rounds'], row['Seed']
        assert key not in keys, key
        keys.add(key)
        assert row['Actual'] == row['Expected'] == oracle(*key[1:]), key
    assert keys == set(itertools.product(['sharpest', 'rust'], EXPORTS, ROUNDS, SEEDS))
    build = read(batch / 'build.json')
    assert build['PrimaryBaseline'] == 'Rust' and build['FullAcceptance'] is False
    assert build['ValidatedOutputs'] == len(rows)
    report = {}
    range_bytes = {}
    for impl in ['sharpest', 'rust']:
        native = batch / 'native'
        binary = native / f'{impl}.dll'
        pe = PE(binary)
        ir = (native / ('sharpest.codegen.ll' if impl == 'sharpest' else 'rust.ll')).read_text(encoding='utf-8-sig')
        disasm = (native / 'codegen' / f'{impl}.disasm.txt').read_text(encoding='utf-8-sig')
        instructions = [(int(a, 16) - 0x180000000, t.strip()) for a, t in re.findall(r'^  ([0-9A-F]{16}): (.+)$', disasm, re.M)]
        exports = sorted(pe.export(name) for name in EXPORTS)
        # dumpbin can also expose linked symbols beyond the last export (Rust's
        # allocator shim and CRT). Never count them as part of the last kernel.
        symbols = [int(address, 16)-0x180000000 for address in re.findall(
            r'^\S[^\n]*:\s*\n  ([0-9A-F]{16}):', disasm, re.M)]
        table = struct.pack('<8i', 11, 23, 7, 19, 41, 3, 31, 13)
        assert pe.data.count(table) == 1
        functions = {}
        for name in EXPORTS:
            symbol = ('sharpest_export_' if impl == 'sharpest' else '') + name
            body = re.search(r'^define [^\n]* @' + symbol + r'\(.*?^}', ir, re.M | re.S)[0]
            assert 'alloca ' not in body and ' store ' not in body
            # Dense dispatch may load its constant table; other kernels do not
            # retain any intermediate memory reads after optimization.
            assert (' load ' in body) == (name == 'dense')
            targets = re.findall(r'\bcall\b[^\n@]*@([^ (]+)\(', body)
            start = pe.export(name)
            try:
                function_start, code = pe.function(start)
                assert function_start == start
                end = start + len(code)
                boundary = 'PE .pdata'
            except ValueError:
                text = next(section for section in pe.sections if section[0] == '.text')
                limit = min([rva for rva in exports+symbols if rva > start] + [text[2] + text[1]])
                selected = [(at, op) for at, op in instructions if start <= at < limit]
                while selected[-1][1].startswith(('nop', 'int         3', 'CC ')):
                    selected.pop()
                last, opcode = selected[-1]
                assert opcode in ['ret', 'ud2'], (impl, name, selected[-1])
                end = last + (1 if opcode == 'ret' else 2)
                boundary = 'last ret/ud2 before next export/symbol, excluding trailing alignment'
            calls = [(at, opcode) for at, opcode in instructions if start <= at < end and opcode.startswith('call')]
            shims = []
            if impl == 'rust' and name == 'owned':
                assert len(targets) == len(calls) == 1 and '__rust_no_alloc_shim_is_unstable_v2' in targets[0]
                at, _ = calls[0]
                offset = pe.offset(at)
                assert pe.data[offset] == 0xE8
                target = at + 5 + struct.unpack_from('<i', pe.data, offset + 1)[0]
                assert pe.data[pe.offset(target)] == 0xC3
                shims.append(dict(CallRVA=f'0x{at:X}', TargetRVA=f'0x{target:X}', FirstInstruction='ret', FirstByte='C3'))
            else:
                assert not calls
                assert all(target.startswith('llvm.') for target in targets)
            vector = 'llvm.vector.reduce.add.v4i32' in body
            assert vector == (impl == 'sharpest' and name == 'owned')
            if name == 'ranges':
                range_bytes[impl] = pe.data[pe.offset(start):pe.offset(start)+end-start]
            functions[name] = dict(HotFunctionBytes=end-start, Boundary=boundary, VectorReduction=vector,
                                   AllocaInstructions=0, StoreInstructions=0, LoadInstructions=body.count(' load '),
                                   OptimizedIRCalls=targets, ActualShimCalls=shims)
        report[impl] = dict(SHA256=hashlib.sha256(binary.read_bytes()).hexdigest().upper(),
                            ImportDLLs=pe.imports(), TextBytes=next(s[1] for s in pe.sections if s[0] == '.text'),
                            Functions=functions)
    assert range_bytes['sharpest'] == range_bytes['rust']
    return dict(PrimaryBaseline='Rust', FullAcceptance=False, VerifiedOutputs=len(rows), Images=report,
                IdenticalRangeKernelBytes=len(range_bytes['sharpest']), DenseTableValues=[11, 23, 7, 19, 41, 3, 31, 13],
                Scope='Correct outputs and actual code generation; no timing, memory or deployment-closure claim')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    result = verify(args.directory, Path(__file__).resolve().parent)
    text = json.dumps(result, indent=2)
    if args.save:
        with (args.directory / 'verification.json').open('x', encoding='utf-8') as output:
            output.write(text+'\n')
    print(text)
