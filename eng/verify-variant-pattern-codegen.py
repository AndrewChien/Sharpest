"""Independently check Option/Result pattern outputs and actual Rust/Sharpest images."""
import argparse
import hashlib
import itertools
import json
import re
import runpy
import struct
from pathlib import Path


EXPORTS = ['scalar', 'fields', 'guarded', 'retained']
ROUNDS = [-1, 0, 1, 7, 8, 15, 16, 31, 32, 33, 257, 4096, 65536]
SEEDS = [-2147483648, -17, 0, 7, 2147483647, 63, 64, 127, 128, 511, 512, 1023, 1024, 4095, 4096]


def oracle(export, rounds, seed):
    if rounds < 0:
        return -1
    total = 0
    for step in range(rounds):
        value = (seed+17*step) % 65536
        payload = (3*value+1) % 65536
        if export == 'scalar':
            total += 31 if value % 8 == 0 else payload
        elif export == 'fields':
            total += 31 if value % 16 == 0 else payload+3*((5*value+7) % 65536)
        elif export == 'guarded':
            total += 31 if value % 8 == 0 else payload+value if payload % 2 == 0 else payload ^ value
        else:
            assert export == 'retained'
            for item in ((value+13*j) % 65536 for j in range(3+value % 8)):
                total += item+7 if item % 8 == 0 else (3*item+1) % 65536
    return total % 65536


def verify(batch, eng):
    read = lambda p: json.loads(p.read_text(encoding='utf-8-sig'))
    sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest().upper()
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
    assert 'release: 1.98.1' in build['RustVersion']
    assert build['Settings']['CPU'] == 'x86-64' and build['Settings']['Target'] == 'x86_64-pc-windows-msvc'
    manifest = read(batch / 'native/codegen/manifest.json')
    assert manifest['PrimaryBaseline'] == 'Rust'
    assert {b['Implementation'] for b in manifest['Binaries']} == {'sharpest', 'rust'}
    images = {}
    machine_code = {}
    for impl in ['sharpest', 'rust']:
        native = batch / 'native'
        binary = native / f'{impl}.dll'
        assert next(b['SHA256'] for b in manifest['Binaries'] if b['Implementation'] == impl) == sha(binary)
        pe = PE(binary)
        base = struct.unpack_from('<Q', pe.data, pe.optional+24)[0]
        ir = (native / ('sharpest.codegen.ll' if impl == 'sharpest' else 'rust.ll')).read_text(encoding='utf-8-sig')
        disasm = (native / 'codegen' / f'{impl}.disasm.txt').read_text(encoding='utf-8-sig')
        instructions = [(int(a, 16)-base, t.strip()) for a, t in re.findall(r'^  ([0-9A-F]{16}): (.+)$', disasm, re.M)]
        symbols = [int(a, 16)-base for a in re.findall(r'^\S[^\n]*:\s*\n  ([0-9A-F]{16}):', disasm, re.M)]
        exports = [pe.export(name) for name in EXPORTS]
        functions = {}
        for name in EXPORTS:
            symbol = ('sharpest_export_' if impl == 'sharpest' else '')+name
            body = re.search(r'^define [^\n]* @'+symbol+r'\(.*?^}', ir, re.M | re.S)[0]
            start = pe.export(name)
            try:
                function_start, code = pe.function(start)
                assert function_start == start
                end = start+len(code)
                boundary = 'PE .pdata'
            except ValueError:
                text = next(s for s in pe.sections if s[0] == '.text')
                limit = min([rva for rva in exports+symbols if rva > start]+[text[2]+text[1]])
                selected = [(at, op) for at, op in instructions if start <= at < limit]
                while selected[-1][1].startswith(('nop', 'int         3', 'CC ')):
                    selected.pop()
                last, opcode = selected[-1]
                assert opcode in ['ret', 'ud2'], (impl, name, selected[-1])
                end = last+(1 if opcode == 'ret' else 2)
                boundary = 'last ret/ud2 before next export/symbol, excluding trailing alignment'
            selected = [(at, op) for at, op in instructions if start <= at < end]
            assert selected and selected[0][0] == start
            targets = re.findall(r'\bcall\b[^\n@]*@([^ (]+)\(', body)
            calls = [(at, op) for at, op in selected if op.startswith('call')]
            if name in ['scalar', 'fields'] or impl == 'sharpest' and name == 'guarded':
                assert not calls and all(t.startswith('llvm.') for t in targets)
                assert 'alloca ' not in body and ' load ' not in body and ' store ' not in body
            elif name == 'guarded':
                assert len(targets) == len(calls) == 1 and '__rust_no_alloc_shim_is_unstable_v2' in targets[0]
                at = calls[0][0]
                offset = pe.offset(at)
                assert pe.data[offset] == 0xE8
                target = at+5+struct.unpack_from('<i', pe.data, offset+1)[0]
                assert pe.data[pe.offset(target)] == 0xC3
            else:
                assert any('alloc' in t for t in targets) and any('drop' in t or 'dealloc' in t for t in targets)
                assert len(calls) > 1
            machine_code[impl, name] = pe.data[pe.offset(start):pe.offset(start)+end-start]
            functions[name] = dict(HotFunctionBytes=end-start, Boundary=boundary, MachineCalls=len(calls),
                VectorReduction='llvm.vector.reduce.add.v4i32' in body, AllocaInstructions=body.count('alloca '),
                LoadInstructions=body.count(' load '), StoreInstructions=body.count(' store '), OptimizedIRCalls=targets)
        images[impl] = dict(SHA256=sha(binary), ImportDLLs=pe.imports(),
            TextBytes=next(s[1] for s in pe.sections if s[0] == '.text'), Functions=functions)
    identical = {name: len(machine_code['sharpest', name]) for name in EXPORTS
                 if machine_code['sharpest', name] == machine_code['rust', name]}
    return dict(PrimaryBaseline='Rust', FullAcceptance=False, VerifiedOutputs=len(rows), Images=images,
                IdenticalKernels=identical, Scope='Correct outputs and actual code generation; no timing, process-memory or deployment-closure claim')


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
