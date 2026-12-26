"""Deterministic UTF-16 inputs and an independent, full-output native check."""
import json
import hashlib
from pathlib import Path
import random
import struct
import sys


def fold(units):
    value = len(units)
    for unit in units:
        value = ((value * 31) ^ unit) & 0xffffffff
    return value if value < 0x80000000 else value - 0x100000000


def matrix():
    rng = random.Random(172)
    lengths = [0, 1, 2, 3, 4, 7, 8, 15, 16, 17, 31, 32, 33, 63, 64, 65,
               127, 128, 129, 255, 256, 257, 4096]
    arrays = [[], [0], [0xffff], [0xd800], [0xdc00], [0xd83d, 0xde00],
              [0, 0xd800, 0, 0xdc00, 0xffff, 65]]
    arrays += [[rng.randrange(65536) for _ in range(n)] for n in lengths]
    arrays += [list(range(65536)), list(reversed(range(65536)))]
    pairs = [(a, b) for a in arrays[:7] for b in arrays[:7]]
    pairs += [(a, arrays[-1-i]) for i, a in enumerate(arrays)]
    pairs += [([rng.randrange(65536) for _ in range(rng.randrange(258))],
               [rng.randrange(65536) for _ in range(rng.randrange(258))]) for _ in range(128)]
    values = []
    for a, b in pairs:
        for which in [0, 1, 2, -1]:
            selected = a if which == 0 else b if which == 1 else []
            for start in sorted({0, len(selected)//2, len(selected)}):
                values.append((a, b, which, start, fold(selected[start:])))
    buffers = [(n, seed, fold([(seed+i*31) & 65535 for i in range(n)]))
               for n in lengths for seed in [0, 7, 0xd800, -2147483648, 2147483647]]
    return values, buffers


def generate(path):
    values, buffers = matrix()
    with path.open('xb') as stream:
        stream.write(struct.pack('<i', len(values)))
        for a, b, which, start, expected in values:
            for units in [a, b]:
                stream.write(struct.pack('<i', len(units)))
                stream.write(struct.pack('<'+'H'*len(units), *units))
            stream.write(struct.pack('<iii', which, start, expected))
        stream.write(struct.pack('<i', len(buffers)))
        for row in buffers:
            stream.write(struct.pack('<iii', *row))


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read_inputs(path):
    data = memoryview(path.read_bytes())
    offset = 0

    def read(fmt):
        nonlocal offset
        row = struct.unpack_from('<'+fmt, data, offset)
        offset += struct.calcsize('<'+fmt)
        return row

    values = []
    for _ in range(read('i')[0]):
        a = list(read('H'*read('i')[0])); b = list(read('H'*read('i')[0]))
        which, start, saved = read('iii')
        selected = a if which == 0 else b if which == 1 else []
        require(0 <= start <= len(selected), 'Invalid offset')
        require(saved == fold(selected[start:]), 'Saved oracle differs')
        values.append((a, b, which, start, saved))
    buffers = []
    for _ in range(read('i')[0]):
        n, seed, saved = read('iii')
        require(saved == fold([(seed+i*31) & 65535 for i in range(n)]), 'Buffer oracle differs')
        buffers.append((n, seed, saved))
    require(offset == len(data), 'Trailing input')
    require((values, buffers) == matrix(), 'Input matrix differs')
    return values, buffers


def verify(directory):
    values, buffers = read_inputs(directory/'inputs.bin')
    reports = []
    for name in ['sharpest-o0', 'rust_o0', 'sharpest-o2', 'rust_o2']:
        result = json.loads((directory/(name+'.json')).read_text(encoding='utf-8-sig'))
        require(result['PrimaryBaseline'] == 'Rust', name+' baseline')
        require(result['LibrarySha256'] == hashlib.sha256((directory/(name+'.dll')).read_bytes()).hexdigest(), name+' DLL identity')
        calibration = result['Calibration']
        require(calibration['Allocations'] == calibration['Frees'] == 1 and
                calibration['TotalRequestedBytes'] == 17 and calibration['RemainingBlocks'] == 0,
                name+' positive calibration')
        require(len(result['Values']) == len(values) and len(result['Buffers']) == len(buffers), name+' count')
        observations = 0
        for index, (row, expected) in enumerate(zip(result['Values'], values)):
            require(row['Index'] == index and row['Actual'] == row['Direct'] == expected[-1], name+' output')
            heap = row['Heap']
            sampled = index % 97 == 0 or index < 16
            require((heap is not None) == sampled, name+' heap sample')
            if heap is not None:
                require(heap['Output'] == expected[-1] and heap['Allocations'] == heap['Frees'] ==
                        heap['Reallocations'] == heap['TotalRequestedBytes'] == heap['RemainingBlocks'] == 0,
                        name+' borrowed heap')
                observations += 1
        shapes = {}
        for index, (row, expected) in enumerate(zip(result['Buffers'], buffers)):
            n, seed, value = expected
            require((row['Index'], row['Length'], row['Seed'], row['Actual']) == (index, n, seed, value), name+' owned')
            heap = row['Heap']
            require(heap['Output'] == value and heap['Allocations'] == heap['Frees'] and
                    heap['RemainingBlocks'] == heap['RemainingRequestedBytes'] == heap['Reallocations'] == 0,
                    name+' owned heap')
            shape = json.dumps({key: heap[key] for key in ['Allocations', 'TotalRequestedBytes',
                'PeakLiveRequestedBytes', 'PeakLiveBlocks', 'AllocationHistogram']}, sort_keys=True)
            shapes.setdefault(str(n), set()).add(shape)
        reports.append(dict(name=name, values=len(values)*2+len(buffers), borrowed_observations=observations,
            owned_shapes={n: [json.loads(s) for s in sorted(shapes[n])] for n in shapes}))
    sharpest_layout = (directory/'sharpest-layout.txt').read_text(encoding='utf-8-sig')
    rust_layout = (directory/'rust-layout.txt').read_text(encoding='utf-8-sig')
    for line in ['struct Selector: size=0, align=1', 'class Buffer handle: size=8, align=8',
                 'class payload Buffer: size=16, align=8', 'view ReadOnlySpan<char>: size=16, align=8']:
        require(line in sharpest_layout, 'Sharpest layout '+line)
    require(rust_layout.splitlines() == ['Selector size=0 align=1', 'Buffer payload size=16 align=8',
            'Buffer handle size=8 align=8', 'View size=16 align=8'], 'Rust layout')
    return dict(primary_baseline='Rust', timed=False, values_per_library=len(values), buffers_per_library=len(buffers), reports=reports)


if __name__ == '__main__':
    if len(sys.argv) != 3 or sys.argv[1] not in ['generate', 'verify']:
        raise SystemExit('generate <new-inputs.bin> | verify <results-directory>')
    if sys.argv[1] == 'generate':
        generate(Path(sys.argv[2]))
    else:
        print(json.dumps(verify(Path(sys.argv[2])), ensure_ascii=False, indent=2))
