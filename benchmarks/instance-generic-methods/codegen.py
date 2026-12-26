"""Describe actual O2 COFF function ranges beside Rust, including alignment."""
import hashlib
import json
from pathlib import Path
import re
import sys

from verify import coff_functions, require


def inspect(directory):
    sharpest = coff_functions(directory/'sharpest-o2.obj')
    rust = coff_functions(directory/'rust_o2.o')
    metrics = json.loads((directory/'sharpest-o2.timings.json').read_text(encoding='utf-8-sig'))
    patterns = {
        'Selector.Choose<int>': r'Selector6choosel',
        'Selector.Choose<byte>': r'Selector6chooseh',
        'Selector.Choose<char>': r'Selector6chooset',
        'Editor.Swap<int>': r'Editor4swapl',
        'Selector.Choose<Leaf>': r'Selector6chooseI',
        'Slot<char[]>.Replace<bool>': r'Slot.*7replaceb',
    }
    rows = []
    for metric in metrics['GenericInstantiations']:
        matches = [(symbol, body) for symbol, body in rust.items() if re.search(patterns[metric['Instance']], symbol)]
        require(len(matches) == 1, 'Expected one Rust specialization for '+metric['Instance'])
        symbol, body = matches[0]
        actual = sharpest['s'+str(metric['SymbolId'])]
        rows.append(dict(instance=metric['Instance'], rust_symbol=symbol, sharpest_extent=len(actual), rust_extent=len(body),
                         sharpest_bytes=actual.hex(), rust_bytes=body.hex(), sharpest_starts_with_rust=actual.startswith(body)))
    ir = (directory/'sharpest-o2.ll').read_text(encoding='utf-8-sig')
    direct = re.search(r'; DirectSlot.Replace\ndefine [^\n]* @(s\d+)\(', ir)
    require(direct is not None, 'Direct replacement symbol')
    replacement = next(r for r in rows if r['instance'] == 'Slot<char[]>.Replace<bool>')
    return dict(primary_baseline='Rust', scope='Actual COFF symbol ranges include trailing alignment and unlinked relocations; not elapsed time',
                object_sha256={name: hashlib.sha256((directory/name).read_bytes()).hexdigest()
                               for name in ['sharpest-o2.obj', 'rust_o2.o']}, instances=rows,
                generic_and_direct_replacement_bytes_equal=sharpest[direct[1]].hex() == replacement['sharpest_bytes'])


if __name__ == '__main__':
    if len(sys.argv) != 2:
        raise SystemExit('<results-directory>')
    print(json.dumps(inspect(Path(sys.argv[1])), ensure_ascii=False, indent=2))
