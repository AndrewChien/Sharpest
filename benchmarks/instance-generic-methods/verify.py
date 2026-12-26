"""Independent integer oracle and calibrated native heap checks; no timing claim."""
import hashlib
import json
from pathlib import Path
import random
import re
import struct
import sys


def require(condition, message):
    if not condition:
        raise ValueError(message)


def i32(value):
    return (value + 2**31) % 2**32 - 2**31


def matrix():
    edges = [-2**31, -2**31+1, -65536, -1, 0, 1, 255, 256, 65535, 65536, 2**31-1]
    values = [(a, b, flag) for a in edges for b in edges for flag in [-1, 0, 1]]
    rng = random.Random(180)
    values += [(rng.randrange(-2**31, 2**31), rng.randrange(-2**31, 2**31), rng.randrange(-1, 2))
               for _ in range(2048)]
    values += [(a, 65535-a, a % 3-1) for a in range(65536)]
    buffers = [(n, seed) for n in [0, 1, 2, 3, 7, 17, 257, 4096, 65536]
               for seed in [0, 7, -2**31, 2**31-1]]
    return values, buffers


def inputs_bytes():
    values, buffers = matrix()
    return (struct.pack('<i', len(values)) + b''.join(struct.pack('<iii', *v) for v in values) +
            struct.pack('<i', len(buffers)) + b''.join(struct.pack('<ii', *v) for v in buffers))


def scalar_expected(a, b, flag):
    selected = a if flag != 0 else b
    return [selected, i32((b << 16) ^ a ^ 1), ((selected & 255) << 16) ^ (selected & 65535), selected]


def buffer_expected(n, seed):
    result = n
    for i in range(n):
        result = i32((result*31) ^ ((seed+i*31) & 65535) ^ ((seed+i*17) & 65535))
    return result


def coff_functions(path):
    data = path.read_bytes()
    machine, count, _, symbols, symbol_count, optional, _ = struct.unpack_from('<HHIIIHH', data)
    require(machine == 0x8664 and optional == 0, 'Expected x64 COFF object')
    sections = [struct.unpack_from('<II', data, 20+i*40+16) for i in range(count)]
    strings = symbols+symbol_count*18
    functions = []
    index = 0
    while index < symbol_count:
        at = symbols+index*18
        name, offset, section, kind, _, aux = struct.unpack_from('<8sIhHBB', data, at)
        if section > 0 and kind & 0x20:
            if name[:4] == b'\0'*4:
                start = strings+struct.unpack_from('<I', name, 4)[0]
                name = data[start:data.index(b'\0', start)]
            functions.append((name.rstrip(b'\0').decode('utf-8'), section, offset))
        index += 1+aux
    result = {}
    for name, section, start in functions:
        size, raw = sections[section-1]
        end = min([at for _, sec, at in functions if sec == section and at > start] or [size])
        result[name] = data[raw+start:raw+end]
    return result


def heap_check(heap, output, allocations, total, peak, histogram):
    require(heap['PrimaryBaseline'] == 'Rust' and heap['Output'] == output, 'Heap output')
    require(heap['Allocations'] == heap['Frees'] == allocations, 'Allocation/free count')
    require(heap['Reallocations'] == heap['TotalResizeRequestedBytes'] == 0, 'Unexpected resize')
    require(heap['TotalRequestedBytes'] == total and heap['PeakLiveRequestedBytes'] == peak, 'Requested bytes')
    require(heap['PeakLiveBlocks'] == allocations, 'Peak blocks')
    require(heap['RemainingBlocks'] == heap['RemainingRequestedBytes'] == 0, 'Leaked allocation')
    require(heap['AllocationHistogram'] == histogram, 'Request histogram')
    require(heap['PeakLiveHeapBytes'] >= peak, 'Heap extent smaller than requested bytes')


def verify(directory):
    values, buffers = matrix()
    require((directory/'inputs.bin').read_bytes() == inputs_bytes(), 'Input matrix')
    expected = [v for row in values for v in scalar_expected(*row)]
    expected += [v for row in buffers for v in [buffer_expected(*row)]*2]
    expected_bytes = struct.pack('<'+'i'*len(expected), *expected)
    sampled = [i for i in range(len(values)) if i < 16 or i % 4096 == 0]
    reports = []
    for name in ['sharpest-o0', 'rust_o0', 'sharpest-o2', 'rust_o2']:
        for suffix in ['.dll', '.obj' if name.startswith('sharpest') else '.o', '.ll', '.disasm.txt', '.pe.txt']:
            require((directory/(name+suffix)).stat().st_size > 0, name+' missing '+suffix)
        actual = (directory/(name+'.outputs.bin')).read_bytes()
        require(actual == expected_bytes, name+' complete outputs differ')
        report = json.loads((directory/(name+'.json')).read_text(encoding='utf-8-sig'))
        require(report['PrimaryBaseline'] == 'Rust' and report['Runtime'] == '10.0.10', name+' baseline/runtime')
        require(report['LibrarySha256'] == hashlib.sha256((directory/(name+'.dll')).read_bytes()).hexdigest(), name+' DLL identity')
        require((report['ScalarCases'], report['BufferCases']) == (len(values), len(buffers)), name+' case count')
        heap_check(report['Calibration'], 0, 1, 17, 17, {'17/0': 1})
        require(len(report['Observations']) == len(sampled)*4, name+' observation count')
        for row, (index, kernel) in zip(report['Observations'], [(i, k) for i in sampled for k in ['choose', 'swapped', 'pack', 'owned']]):
            require((row['Index'], row['Kernel']) == (index, kernel), name+' observation identity')
            output = scalar_expected(*values[index])[['choose', 'swapped', 'pack', 'owned'].index(kernel)]
            owned = kernel == 'owned'
            heap_check(row['Heap'], output, 2 if owned else 0, 8 if owned else 0, 8 if owned else 0, {('4/8' if name.startswith('sharpest') else '4/0'): 2} if owned else {})
        require(len(report['Buffers']) == len(buffers)*2, name+' buffer count')
        for row, (index, kernel) in zip(report['Buffers'], [(i, k) for i in range(len(buffers)) for k in ['buffer', 'direct']]):
            n, seed = buffers[index]
            require((row['Index'], row['Kernel'], row['Length'], row['Seed']) == (index, kernel, n, seed), name+' buffer identity')
            heap_check(row['Heap'], buffer_expected(n, seed), 2 if n else 0, n*4, n*4, {str(n*2)+'/8': 2} if n else {})
        if name.startswith('sharpest'):
            timing = json.loads((directory/(name+'.timings.json')).read_text(encoding='utf-8-sig'))
            instances = timing['GenericInstantiations']
            require(len(instances) == 6 and len({r['Instance'] for r in instances}) == 6, name+' instance identity/count')
            require(all(r['LlvmIrBytes'] > 0 and r['ObjectCodeExtentBytes'] > 0 for r in instances), name+' noinline instances')
            functions = coff_functions(directory/(name+'.obj'))
            require(all(len(functions['s'+str(r['SymbolId'])]) == r['ObjectCodeExtentBytes'] for r in instances), name+' actual object extents')
            ir = (directory/(name+'.codegen.ll')).read_text(encoding='utf-8-sig')
            calls = re.findall(r'(?m)^\s*(?:%[\w.]+ = )?(?:(?:tail|musttail|notail) )?call [^\n]*? ([@%][\w.$]+)\(', ir)
            require(calls and all(target.startswith('@') for target in calls), name+' indirect call')
            require(all('@s'+str(r['SymbolId']) in calls for r in instances), name+' missing direct instance call')
        reports.append(dict(name=name, outputs=len(expected), output_sha256=hashlib.sha256(actual).hexdigest(),
                            heap_observations=1+len(report['Observations'])+len(report['Buffers'])))
    return dict(primary_baseline='Rust', timed=False, scalar_cases=len(values), buffer_cases=len(buffers), reports=reports,
                heap_scope='Module IAT HeapAlloc/HeapFree requests; excludes whole-process memory and allocator metadata')


if __name__ == '__main__':
    if len(sys.argv) != 3 or sys.argv[1] not in ['generate', 'verify']:
        raise SystemExit('generate <new-inputs.bin> | verify <results-directory>')
    target = Path(sys.argv[2])
    if sys.argv[1] == 'generate':
        with target.open('xb') as stream:
            stream.write(inputs_bytes())
    else:
        print(json.dumps(verify(target), ensure_ascii=False, indent=2))
