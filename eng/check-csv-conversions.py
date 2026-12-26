"""Read-only validation of csv-conversions.py output, including an independent grammar."""
from pathlib import Path
import argparse, gzip, hashlib, json, re, struct, sys, unicodedata

if hasattr(sys, 'set_int_max_str_digits'):
    sys.set_int_max_str_digits(0)
INTEGER = re.compile(r'[ \t-\r]*([+-]?[0-9]+)[ \t-\r]*\x00*\Z')


def require(ok, message):
    if not ok:
        raise ValueError(message)


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def expected(units, mode):
    white = all(c in [9, 10, 11, 12, 13, 0x85] or unicodedata.category(chr(c)) in ['Zs', 'Zl', 'Zp'] for c in units)
    if mode != 0 and white:
        return 1, 0
    if mode in [0, 1]:
        token = ''.join(map(chr, units))
        lower = token.lower() if token.isascii() else ''
        if lower in ['true', 'false']:
            return (1 if mode == 0 else 2), int(lower == 'true')
        return 0, 0
    text = ''.join(map(chr, units))
    match = INTEGER.fullmatch(text)
    if match:
        value = int(match[1])
        if -2147483648 <= value <= 2147483647:
            return 2, value
    return 0, 0


def verify(root, worktree=False):
    root = root.resolve()
    manifest = load(root / 'manifest.json')
    for name, digest in manifest.items():
        path = (root / name).resolve()
        require(path.is_relative_to(root), 'Manifest path scope')
        require(hashlib.sha256(path.read_bytes()).hexdigest().upper() == digest, 'Payload fingerprint: ' + name)
        if worktree and name.startswith('sources/'):
            current = Path(__file__).resolve().parents[1] / name[len('sources/'):]
            require(current.read_bytes() == path.read_bytes(), 'Actual worktree input: ' + name)
    commands = load(root / 'commands.json')
    require(len(commands) == 159 and all(c['ExitCode'] == 0 for c in commands), 'Complete successful collection commands')
    raw = gzip.decompress((root / 'records/original.bin.gz').read_bytes())
    digest = hashlib.sha256(raw).hexdigest().upper()
    offset = count = accepted = nulls = 0
    single_units = bytearray(65536)
    boolean_start = 1021173 - 65536 * 9 - 12
    while offset < len(raw):
        require(offset + 4 <= len(raw), 'Input record prefix')
        length = struct.unpack_from('<i', raw, offset)[0]
        offset += 4
        require(0 <= length <= 65547 and offset + length * 2 + 24 <= len(raw), 'Complete bounded input record')
        units = struct.unpack_from('<' + str(length) + 'H', raw, offset)
        offset += length * 2
        if length == 1:
            single_units[units[0]] = 1
        if boolean_start <= count < boolean_start + 65536 * 9:
            code, position = divmod(count - boolean_start, 9)
            token = list(map(ord, 'true' if position < 4 else 'false'))
            token[position if position < 4 else position - 4] = code
            require(units == tuple(token), 'Every code unit at every boolean-token position in order')
        for mode in range(3):
            status, value = struct.unpack_from('<ii', raw, offset)
            offset += 8
            require((status, value) == expected(units, mode), f'Independent grammar at input {count}, mode {mode}')
            accepted += status != 0
            nulls += mode != 0 and status == 1
        count += 1
    require(offset == len(raw) and count == 1021173, 'Complete input corpus')
    require(all(single_units), 'All individual UTF-16 code units exercised')
    labels = ['original', 'csharp', 'sharpest-dev', 'rust-dev', 'sharpest-release', 'rust-release']
    for label in labels:
        data = gzip.decompress((root / f'records/{label}.bin.gz').read_bytes())
        require(len(data) == len(raw) and hashlib.sha256(data).hexdigest().upper() == digest, 'Ordered full records: ' + label)
        result = load(root / f'records/{label}.json')
        require(result['Runtime'] == '10.0.10', 'Actual host runtime')
        report = result['Report']
        require(report == dict(Implementation=label, Inputs=count, Outputs=count * 3, Accepted=accepted, Nulls=nulls, ResultsSHA256=digest), 'Actual reported outputs: ' + label)

    def heap(value, allocations, requested):
        require(value['Allocations'] == value['Frees'] == allocations and value['Reallocations'] == 0, 'Actual balanced allocation calls')
        require(value['TotalRequestedBytes'] == value['PeakLiveRequestedBytes'] == requested, 'Actual requested bytes')
        require(value['RemainingBlocks'] == value['RemainingRequestedBytes'] == 0, 'No remaining allocation')
        require(value['PeakLiveBlocks'] == allocations and value['PeakLiveHeapBytes'] >= requested, 'Allocator extent observations')

    for label in labels[2:]:
        for mode in range(3):
            for length in [0, 1, 17, 4096]:
                value = load(root / f'heap/{label}-{mode}-{length}.json')
                require((value['Export'], value['Count'], value['Seed'], value['Output']) == ('buffer', length, mode, 0 if mode == 0 else 1), 'Caller-buffer observation identity')
                heap(value, int(length > 0), length * 2)
            for index in range(8):
                value = load(root / f'parse-heap/{label}-{mode}-{index}.json')
                status, output = expected(value['Input'], mode)
                require((value['Runtime'], value['Mode'], value['Expected'], value['Value']) == ('10.0.10', mode, status, output), 'Borrowed parse output')
                require(value['Observed']['Export'] == 'convert' and value['Observed']['Count'] == len(value['Input']) and value['Observed']['Seed'] == mode and value['Observed']['Output'] == status, 'Actual observed function')
                require((value['Control']['Export'], value['Control']['Count'], value['Control']['Seed']) == ('buffer', 17, mode), 'Heap positive-control identity')
                heap(value['Control'], 1, 34)
                heap(value['Observed'], 0, 0)
    return dict(Implementations=6, InputsPerImplementation=count, OutputsPerImplementation=count * 3,
        TotalOutputs=count * 18, AcceptedPerImplementation=accepted, NullsPerImplementation=nulls,
        OrderedRecordsSHA256=digest, PythonIndependentGrammar=True, IndividualCodeUnits=65536,
        BooleanTokenPositions=9, CodeUnitsPerBooleanPosition=65536, CallerBufferObservations=48,
        BorrowedParserObservations=96, PositiveControls=96, BorrowedParserAllocatorCalls=0,
        PrimaryBaseline='Rust', TimingMeasured=False, ProcessMemoryMeasured=False, FullLanguageAcceptance=False)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--worktree', action='store_true')
    args = parser.parse_args()
    result = verify(args.directory, args.worktree)
    args.output.write_text(json.dumps(result, indent=2) + '\n')
    print(json.dumps(result))
