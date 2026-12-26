"""Independently verify complete saved entity/error records; no native execution."""
from pathlib import Path
import gzip
import hashlib
import json
import re
import sys

sys.dont_write_bytecode = True

def require(ok, message):
    if not ok:
        raise ValueError(message)

def integer(codes):
    text = ''.join(map(chr, codes)).rstrip('\0').strip(' \t\r\n\v\f')
    if not re.fullmatch(r'[+-]?[0-9]+', text) or len(text.lstrip('+-')) > 4096:
        return None
    value = int(text)
    return value if -(2**31) <= value < 2**31 else None

def field(codes, flags):
    if flags & 2:
        content, decoded, i = codes[1:-1], [], 0
        while i < len(content):
            if content[i] == 92 and i + 1 < len(content) and content[i + 1] in (92, 34):
                i += 1
            decoded.append(content[i])
            i += 1
        return decoded
    return codes[1:-1] if flags & 1 and len(codes) >= 2 else codes

def expected(codes, split, flags, order):
    number = integer(field(codes[:split], flags & 3))
    right = field(codes[split:], flags >> 2)
    token = ''.join(map(chr, right)).lower() if all(c < 128 for c in right) else ''
    checks = {0: number is not None, 1: token in ('true', 'false')}
    for column in ([0, 1] if order == 0 else [1, 0]):
        if not checks[column]:
            return [0, 0, 0, 17, 23, column]
    return [1, number, int(token == 'true'), -1, -1, -1]

def cases():
    for code in range(65536):
        yield [code, 84, 114, 117, 101], 1, 0
        yield [55, code], 1, 0
    numbers = ['', '7', '-2147483648', '2147483647', '2147483648', '-2147483649', '+0', '-0', ' 17\t\0\0', '17\0 ', '\0', '\u2000', '\u0085', '\u00a0', '\ud800', '\udfff', '1_2', '１２', 'true', '1e2', '--1']
    booleans = ['', 'True', 'False', 'TRUE', 'false', 'TrUe', ' TRUE', 'False\0', '\u2000', '7']
    for number in numbers:
        for flag in booleans:
            for left_flags in (0, 1, 3):
                for right_flags in (0, 1, 3):
                    left = number if not left_flags else '"' + number + '"'
                    right = flag if not right_flags else '"' + flag + '"'
                    yield list(map(ord, left + right)), len(left), left_flags | (right_flags << 2)
    for text in ['"7\\7"', '"7\\\\"', '"7\\\""', '"7"""', '""', '"\\\""']:
        yield list(map(ord, text + '"True"')), len(text), 15
    for length in (7, 9, 10, 511, 512, 513, 4096):
        for code in (55, 32, 0x2000):
            yield [code] * length + list(map(ord, 'False')), length, 0

def verify(directory):
    stems = ['csharp', 'sharpest-o0', 'rust_o0', 'sharpest-o2', 'rust_o2']
    raw_hash, reports = None, {}
    for stem in stems:
        report = json.loads((directory / (stem + '.json')).read_text(encoding='utf-8-sig'))
        require(report['Runtime'] == '10.0.10' and report['Records'] == 265978 and report['Outputs'] == 531956, 'Report coverage ' + stem)
        digest = hashlib.sha256()
        with gzip.open(directory / (stem + '.jsonl.gz'), 'rb') as stream:
            if stem == 'csharp':
                count = 0
                for codes, split, flags in cases():
                    for order in (0, 1):
                        line = stream.readline()
                        require(bool(line), 'Missing record')
                        digest.update(line)
                        row = json.loads(line)
                        require((row['Codes'], row['Split'], row['Flags'], row['Order']) == (codes, split, flags, order), 'Input matrix')
                        require(row['Mapped'] == row['Direct'] == expected(codes, split, flags, order), 'Independent entity/error oracle')
                        count += 1
                require(count == 265978 and not stream.read(1), 'Record count')
            else:
                for block in iter(lambda: stream.read(1024 * 1024), b''):
                    digest.update(block)
        if raw_hash is None:
            raw_hash = digest.hexdigest()
        require(digest.hexdigest() == raw_hash, 'Complete native records ' + stem)
        if stem == 'csharp':
            require(report['Heap'] == [] and report['LibrarySha256'] is None, 'CSharp report shape')
        else:
            library = directory / (stem + '.dll')
            require(hashlib.sha256(library.read_bytes()).hexdigest() == report['LibrarySha256'], 'Observed DLL identity')
            records = report['Heap']
            matrix = {(r['Export'], r['Count'], r['Seed']): r for r in records}
            require(len(records) == len(matrix) == 32, 'Heap matrix cardinality')
            for count in (0, 1, 7, 9, 10, 17, 257, 4096):
                number = integer([55] * count)
                output = 0 if number is None else number + 4
                for order in (0, 1):
                    left, right = (matrix[e, count, order] for e in ('buffer', 'direct_buffer'))
                    for row in (left, right):
                        require(row['Output'] == output, 'Heap output oracle')
                        for key in ('Reallocations', 'TotalResizeRequestedBytes', 'RemainingBlocks', 'RemainingRequestedBytes'):
                            require(row[key] == 0, 'Unbalanced heap ' + key)
                        for key in ('Allocations', 'Frees', 'PeakLiveBlocks'):
                            require(row[key] == 3, 'Heap allocation count')
                        for key in ('TotalRequestedBytes', 'PeakLiveRequestedBytes', 'PeakLiveHeapBytes'):
                            require(row[key] == 40 + 4 * count, 'Heap byte count')
                        expected_flags = {'24/8': 1, f'{2*(count+4)}/0': 1, f'{2*(count+4)}/8': 1} if stem.startswith('sharpest') else {'24/0': 1, f'{2*(count+4)}/0': 1, f'{2*(count+4)}/8': 1}
                        require(row['AllocationHistogram'] == expected_flags, 'Allocator flags')
                    require({k: v for k, v in left.items() if k != 'Export'} == {k: v for k, v in right.items() if k != 'Export'}, 'Mapped/direct heap cost')
        reports[stem] = dict(records=report['Records'], outputs=report['Outputs'], heap_records=len(report['Heap']))
    sharp = (directory / 'sharpest-layout.txt').read_text(encoding='utf-8-sig')
    rust = (directory / 'rust-layout.txt').read_text(encoding='utf-8-sig')
    for signature in ['Parsed size=8 align=4', 'Error size=12 align=4', 'Row size=56 align=8', 'Options size=12 align=2', 'Range size=12 align=4', 'Mapping size=8 align=4', 'Seed size=0 align=1', 'Result size=16 align=4', 'Row offsets=0/16/32/44/48']:
        require(signature in rust, 'Rust layout ' + signature)
    for signature in ['struct Parsed: size=8, align=4', 'struct TinyCsvParser.Native.CsvEntityMappingError: size=12, align=4', 'struct TinyCsvParser.Native.CsvRow: size=56, align=8', 'struct TinyCsvParser.Models.CsvOptions: size=12, align=2', 'struct TinyCsvParser.Models.CsvFieldRange: size=12, align=4', 'variant Result<Parsed,TinyCsvParser.Native.CsvEntityMappingError>: size=16, align=4']:
        require(signature in sharp, 'Sharpest layout ' + signature)
    require(len(re.findall(r'^struct TinyCsvParser.Native.CsvEntityField<.+>: size=8, align=4,', sharp, re.M)) == 2, 'Both mapping orders have 8-byte configurations')
    return dict(implementations=reports, total_outputs=2659780, scalar_output_values=15958680, heap_records=128, records_sha256=raw_hash)

if __name__ == '__main__':
    if len(sys.argv) != 2:
        raise SystemExit('usage: verify.py <probe-output-directory>')
    print(json.dumps(verify(Path(sys.argv[1])), ensure_ascii=False, indent=2))
