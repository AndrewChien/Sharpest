"""Independent buffer-swap values and calibrated request accounting."""
import hashlib
import json
from pathlib import Path
import random
import struct
import sys

EXPORTS = ['array_swap', 'list_swap', 'array_control', 'list_control']


def require(ok, message):
    if not ok:
        raise ValueError(message)


def i32(n):
    return (n+2**31) % 2**32-2**31


def oracle(rounds, seed):
    state = seed
    for _ in range(max(0, rounds)):
        state = i32((state*31) ^ 2)
    a, b = [seed], [i32(seed*17+3), 7, 11]
    if rounds > 0 and rounds % 2:
        a, b = b, a
    for v in a+b:
        state = i32(state*17 ^ v)
    return state


def matrix():
    rows = [(n, seed) for n in [-1, 0, 1, 2, 3, 7, 17, 257, 4096, 65536]
            for seed in [-2**31, -65536, -1, 0, 1, 7, 65535, 65536, 2**31-1]]
    rng = random.Random(181)
    return rows+[(rng.randrange(258), rng.randrange(-2**31, 2**31)) for _ in range(32)]


def bundle():
    rows = matrix()
    return struct.pack('<i', len(rows))+b''.join(struct.pack('<ii', *r) for r in rows)


def verify(directory):
    require((directory/'inputs.bin').read_bytes() == bundle(), 'Input matrix')
    reports = []
    for name in ['before-o0', 'after-o0', 'rust_o0', 'before-o2', 'after-o2', 'rust_o2']:
        d = json.loads((directory/(name+'.json')).read_text(encoding='utf-8-sig'))
        require(d['PrimaryBaseline'] == 'Rust' and d['Runtime'] == '10.0.10', name+' baseline/runtime')
        require(d['LibrarySha256'] == hashlib.sha256((directory/(name+'.dll')).read_bytes()).hexdigest(), name+' DLL identity')
        control = d['Calibration']
        require(control['Allocations'] == control['Frees'] == 1 and control['TotalRequestedBytes'] ==
                control['PeakLiveRequestedBytes'] == 17 and control['RemainingBlocks'] == 0 and
                control['AllocationHistogram'] == {'17/0': 1}, name+' positive calibration')
        require(len(d['Results']) == len(matrix())*4, name+' observation count')
        flags = {}
        for row, (index, export) in zip(d['Results'], [(i, e) for i in range(len(matrix())) for e in EXPORTS]):
            n, seed = matrix()[index]
            h = row['Heap']
            require((row['Index'], row['Kernel'], h['Export'], h['Count'], h['Seed'], h['Output']) ==
                    (index, export, export, n, seed, oracle(n, seed)), name+' complete value/identity')
            require(h['Allocations'] == h['Frees'] == h['PeakLiveBlocks'] == 2 and
                    h['TotalRequestedBytes'] == h['PeakLiveRequestedBytes'] == 16, name+' heap requests')
            require(h['RemainingBlocks'] == h['RemainingRequestedBytes'] == h['Reallocations'] ==
                    h['TotalResizeRequestedBytes'] == 0 and h['PeakLiveHeapBytes'] >= 16, name+' residual/extent')
            sizes = {}
            for key, count in h['AllocationHistogram'].items():
                size, flag = map(int, key.split('/'))
                require(flag in [0, 8], name+' allocation flags')
                sizes[size] = sizes.get(size, 0)+count
            require(sizes == {4: 1, 12: 1}, name+' request sizes')
            flags.setdefault(export, set()).add(json.dumps(h['AllocationHistogram'], sort_keys=True))
        reports.append(dict(name=name, outputs=len(d['Results']), heap_observations=1+len(d['Results']),
                            flags={e: sorted(v) for e, v in flags.items()}))
        for suffix in ['.ll', '.obj' if not name.startswith('rust') else '.o', '.disasm.txt', '.pe.txt']:
            require((directory/(name+suffix)).stat().st_size > 0, name+' missing '+suffix)
    for level in [0, 2]:
        a = next(r for r in reports if r['name'] == f'before-o{level}')
        b = next(r for r in reports if r['name'] == f'after-o{level}')
        require(a['flags'] == b['flags'], 'Candidate changed allocation flags')
    return dict(primary_baseline='Rust', timed=False, inputs=len(matrix()), reports=reports)


if __name__ == '__main__':
    if len(sys.argv) != 3 or sys.argv[1] not in ['generate', 'verify']:
        raise SystemExit('generate <new-inputs.bin> | verify <directory>')
    if sys.argv[1] == 'generate':
        with Path(sys.argv[2]).open('xb') as f:
            f.write(bundle())
    else:
        print(json.dumps(verify(Path(sys.argv[2])), ensure_ascii=False, indent=2))
