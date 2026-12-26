"""Read-only value, protected-buffer and heap replay for initialization probes."""
from pathlib import Path
import gzip
import hashlib
import importlib.util
import json
import sys

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[3]
spec = importlib.util.spec_from_file_location('utf16_oracle', ROOT / 'eng/verify-fastenshtein.py')
ORACLE = importlib.util.module_from_spec(spec)
spec.loader.exec_module(ORACLE)
LABELS = ['parent-o0', 'parent-o2', 'sharpest-o0', 'sharpest-o2', 'rust-o0', 'rust-o2']


def require(ok, message):
    if not ok:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def verify(directory):
    packed = ORACLE.expected_records()
    digest = hashlib.sha256(packed).hexdigest().upper()
    for label in ['csharp'] + LABELS:
        require(gzip.decompress((directory / f'records/{label}.gz').read_bytes()) == packed, 'Complete UTF16 values ' + label)
        require(read(directory / f'records/{label}.json') == dict(Implementation=label, Inputs=262864, ResultsSHA256=digest), 'Complete value report ' + label)
    guards = []
    for length in [0, 1, 2, 3, 7, 15, 16, 17, 31, 32, 33, 127, 256, 257, 2047, 2048]:
        a = [i * 257 & 65535 for i in range(length)]
        b = [(i * 257 + 1) & 65535 for i in range(min(length, 3))]
        for first in range(2):
            for second in range(2):
                guards.append(dict(Length=length, FirstSide=first, SecondSide=second, Result=ORACLE.oracle(a, b)))
    units = [i * 513 & 65535 for i in range(128)]
    aliases = [dict(Offset=offset, Length=length, Result=ORACLE.oracle(units[:length], units[offset:offset + length]))
        for offset in [0, 1, 7, 31] for length in [0, 1, 2, 16, 65]]
    spec = importlib.util.spec_from_file_location('cost_oracle', ROOT / 'eng/analyze-fastenshtein-costs.py')
    cost = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(cost)
    commands = read(directory / 'commands.json')
    require(len({c['name'] for c in commands}) == len(commands), 'Unique commands')
    require(all(c['exit_code'] == (70 if c['name'].startswith('invalid/') else 0) for c in commands), 'Probe command outcomes')
    for label in LABELS:
        require(read(directory / f'guard/{label}.json') == guards, 'Protected buffers ' + label)
        require(read(directory / f'aliases/{label}.json') == aliases, 'Readonly overlapping buffers ' + label)
        for kind in range(8):
            name = f'invalid/{label}-{kind}.log'
            require(sum(c['name'] == name for c in commands) == 1, 'Invalid descriptor invocation ' + name)
        rows = read(directory / f'heap/{label}.json')
        require(len(rows) == 20, 'Heap corpus size')
        for case, (row, inputs) in enumerate(zip(rows, cost.cases())):
            n, m = len(inputs['First']), len(inputs['Second'])
            require((row['Case'], row['FirstLength'], row['SecondLength']) == (case, n, m), 'Heap input')
            for field, export, count, requested, expected, flag in [
                    ('Calibration', 'iat-control', 17, 17, 0, 0),
                    ('Heap', 'distance', m, 4 * m, inputs['Expected'], 8 if label.startswith('parent') else 0)]:
                observed = row[field]
                blocks = int(requested > 0)
                shape = dict(PrimaryBaseline='Rust', Export=export, Count=count, Seed=0, Output=expected,
                    Allocations=blocks, Frees=blocks, Reallocations=0, TotalRequestedBytes=requested,
                    TotalResizeRequestedBytes=0, PeakLiveRequestedBytes=requested, PeakLiveBlocks=blocks,
                    RemainingBlocks=0, RemainingRequestedBytes=0,
                    AllocationHistogram={f'{requested}/{flag}': 1} if blocks else {})
                require(all(observed[k] == v for k, v in shape.items()), 'Calibrated allocation ' + label + '/' + str(case))
                require(observed['PeakLiveHeapBytes'] >= requested and (blocks != 0 or observed['PeakLiveHeapBytes'] == 0), 'HeapSize extent')
    return dict(configurations=7, results=1840048, results_sha256=digest, guard_cases=384,
        alias_cases=120, invalid_runs=48, heap_observations=120, calibration_observations=120)


if __name__ == '__main__':
    if len(sys.argv) != 2:
        raise SystemExit('check.py <probe-directory>')
    print(json.dumps(verify(Path(sys.argv[1])), indent=2))
