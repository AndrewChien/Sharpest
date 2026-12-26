"""Read actual COFF replacement ranges and decoded instruction boundaries."""
import importlib.util
import json
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('instance_coff', ROOT/'benchmarks/instance-generic-methods/verify.py')
COFF = importlib.util.module_from_spec(spec)
spec.loader.exec_module(COFF)


def instructions(disassembly, symbol, body):
    match = re.search(r'(?m)^'+re.escape(symbol)+r':\r?\n(.*?)(?=^\S|\Z)', disassembly, re.S)
    COFF.require(match is not None, 'Decoded object symbol: '+symbol)
    rows = re.findall(r'(?m)^\s+([0-9A-F]{16}):\s+((?:[0-9A-F]{2} )+)\s+(\S+)[^\r\n]*', match[1])
    COFF.require(rows and any(r[2] == 'ret' for r in rows), 'Decoded return: '+symbol)
    start = int(rows[0][0], 16)
    returns = [int(at, 16)-start+len(bytes.fromhex(raw)) for at, raw, op in rows if op == 'ret']
    COFF.require(len(returns) == 1, 'Expected one straight-line replacement return')
    end = returns[0]
    COFF.require(body[end-1:end] == b'\xc3', 'Object/decoded return agreement')
    return dict(extent_bytes=len(body), through_return_bytes=end, trailing_alignment_bytes=len(body)-end,
                bytes=body.hex(), decoded=match[1].strip())


def inspect(directory):
    rows = {}
    objects = {}
    for label in ['before-o2', 'after-o2', 'rust_o2']:
        suffix = '.o' if label.startswith('rust') else '.obj'
        functions = COFF.coff_functions(directory/(label+suffix))
        objects[label] = functions
        disassembly = (directory/(label+'.object-disasm.txt')).read_text(encoding='utf-8-sig')
        if label.startswith('rust'):
            symbols = {}
            for kind, pattern in [('array', r'Slot.*boxed3Box.*7replace'), ('list', r'Slot.*vec3Vec.*7replace')]:
                found = [n for n in functions if re.search(pattern, n)]
                COFF.require(len(found) == 1, 'One Rust replacement specialization: '+kind)
                symbols[kind] = found[0]
        else:
            ir = (directory/(label+'.ll')).read_text(encoding='utf-8-sig')
            symbols = {}
            for kind, owner in [('array', 'Slot<int[]>'), ('list', 'Slot<List<int>>')]:
                found = re.findall(r'; '+re.escape(owner)+r'\.Replace\r?\ndefine [^\n]* @(s\d+)\(', ir)
                COFF.require(len(found) == 1, 'One concrete Sharpest replacement: '+kind)
                symbols[kind] = found[0]
        rows[label] = {kind: dict(symbol=symbol, **instructions(disassembly, symbol, functions[symbol]))
                       for kind, symbol in symbols.items()}
    return dict(primary_baseline='Rust', scope='Actual object bytes and dumpbin instruction boundaries; excludes elapsed time',
                replacements=rows,
                parent_candidate_function_sets_equal=set(objects['before-o2']) == set(objects['after-o2']),
                changed_object_functions=[n for n, body in objects['before-o2'].items()
                                          if body != objects['after-o2'].get(n)],
                list_candidate_bytes_unchanged=rows['before-o2']['list']['bytes'] == rows['after-o2']['list']['bytes'])


if __name__ == '__main__':
    if len(sys.argv) != 2:
        raise SystemExit('<results-directory>')
    print(json.dumps(inspect(Path(sys.argv[1])), ensure_ascii=False, indent=2))
