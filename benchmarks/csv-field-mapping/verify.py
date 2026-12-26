"""Read saved field-mapping records without executing either native library."""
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


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


WHITE = set(range(9, 14)) | {32, 0x85, 0xa0, 0x1680, 0x2028, 0x2029, 0x202f, 0x205f, 0x3000} | set(range(0x2000, 0x200b))


def parse(codes, optional):
    if optional and all(c in WHITE for c in codes):
        return [1, 0]
    text = ''.join(chr(c) for c in codes).rstrip('\0').strip(' \t\r\n\v\f')
    if not re.fullmatch(r'[+-]?[0-9]+', text) or len(text.lstrip('+-')) > 4096:
        return [0, 0]
    value = int(text)
    return [2, value] if -(2**31) <= value < 2**31 else [0, 0]


def expected(row):
    data = row['Codes']
    field = data[:row['Split']] if row['Column'] == 0 else data[row['Split']:] if row['Column'] == 1 else []
    if row['Column'] == 1:
        if row['Flags'] & 2:
            content = field[1:-1]
            decoded = []
            index = 0
            while index < len(content):
                if content[index] == 92 and index + 1 < len(content) and content[index + 1] in (92, 34):
                    index += 1
                decoded.append(content[index])
                index += 1
            field = decoded
        elif row['Flags'] & 1 and len(field) >= 2:
            field = field[1:-1]
    return parse(field, row['Mode'] == 1)


def cases():
    for code in range(65536):
        yield [code], 0, 1, 0
    tokens = ['', '7', '-2147483648', '2147483647', '2147483648', '-2147483649', '+0', '-0', ' 17\t\0\0', '17\0 ', '\0', '\u2000', '\u0085', '\u00a0', '\ud800', '\udfff', '1_2', '１２', 'true', '1e2', '--1']
    for token in tokens:
        for text, flags in [(token, 0), ('"' + token + '"', 1), ('"' + token + '"', 3)]:
            for column in [0, 1, 2, 2**31 - 1]:
                yield list(map(ord, '99' + text)), 2, column, flags
    for text in ['"7\\7"', '"7\\\\"', '"7\\\""', '"7"""', '""', '"\\\""']:
        yield list(map(ord, text)), 0, 1, 3
    for length in [7, 9, 10, 511, 512, 513, 4096]:
        for code in [55, 32, 0x2000]:
            yield [code] * length, 0, 1, 0


def verify(directory):
    stems = ['csharp', 'sharpest-o0', 'rust_o0', 'sharpest-o2', 'rust_o2']
    raw_hash = None
    reports = {}
    for stem in stems:
        report = json.loads((directory / (stem + '.json')).read_text(encoding='utf-8-sig'))
        require(report['Runtime'] == '10.0.10' and report['Records'] == 131630 and report['Outputs'] == 263260, 'Report coverage ' + stem)
        digest = hashlib.sha256()
        with gzip.open(directory / (stem + '.jsonl.gz'), 'rb') as stream:
            if stem == 'csharp':
                count = 0
                for codes, split, column, flags in cases():
                    for mode in [0, 1]:
                        line = stream.readline()
                        require(bool(line), 'Missing record')
                        digest.update(line)
                        row = json.loads(line)
                        require((row['Codes'], row['Split'], row['Column'], row['Mode'], row['Flags']) == (codes, split, column, mode, flags), 'Input matrix')
                        require(row['Mapped'] == row['Direct'] == expected(row), 'Independent conversion grammar')
                        count += 1
                require(count == 131630 and not stream.read(1), 'Record count')
            else:
                for block in iter(lambda: stream.read(1024 * 1024), b''):
                    digest.update(block)
        if raw_hash is None:
            raw_hash = digest.hexdigest()
        require(digest.hexdigest() == raw_hash, 'Cross-implementation output records ' + stem)
        if stem == 'csharp':
            require(report['Heap'] == [] and report['LibrarySha256'] is None, 'CSharp report shape')
        else:
            require(sha(directory / (stem + '.dll')) == report['LibrarySha256'], 'Observed native DLL identity')
            records = report['Heap']
            matrix = {(r['Export'], r['Count'], r['Seed']): r for r in records}
            require(len(records) == len(matrix) == 32, 'Heap matrix cardinality')
            for count in [0, 1, 7, 9, 10, 17, 257, 4096]:
                for mode in [0, 1]:
                    left, right = (matrix[(e, count, mode)] for e in ['buffer', 'direct_buffer'])
                    for row in [left, right]:
                        status, value = parse([55] * count, mode == 1)
                        output = (status * 3 + value + 2**31) % 2**32 - 2**31
                        require(row['Output'] == output, 'Heap output oracle')
                        for key in ['Reallocations', 'TotalResizeRequestedBytes', 'RemainingBlocks', 'RemainingRequestedBytes']:
                            require(row[key] == 0, 'Unbalanced heap ' + key)
                        for key in ['Allocations', 'Frees', 'PeakLiveBlocks']:
                            require(row[key] == (3 if count else 1), 'Heap allocation count')
                        for key in ['TotalRequestedBytes', 'PeakLiveRequestedBytes', 'PeakLiveHeapBytes']:
                            require(row[key] == 24 + 4 * count, 'Heap byte count')
                    require({k: v for k, v in left.items() if k != 'Export'} == {k: v for k, v in right.items() if k != 'Export'}, 'Mapped/direct heap cost')
        reports[stem] = dict(records=report['Records'], outputs=report['Outputs'], heap_records=len(report['Heap']))
    sharp = (directory / 'sharpest-layout.txt').read_text(encoding='utf-8-sig')
    rust = (directory / 'rust-layout.txt').read_text(encoding='utf-8-sig')
    for signature in ['IntegerMapping size=4 align=4', 'NullableIntegerMapping size=4 align=4', 'CsvFieldRange size=12 align=4', 'Int32FieldConverter size=0 align=1', 'Mapping offsets=0/0']:
        require(signature in rust, 'Rust layout ' + signature)
    for name in ['Int32FieldConverter,int', 'NullableInt32FieldConverter,int?']:
        require('struct TinyCsvParser.Native.CsvFieldMapping<TinyCsvParser.Native.' + name + '>: size=4, align=4' in sharp, 'Sharpest mapping layout')
    require(sharp.count('  +0 int ColumnIndex') == 2, 'Column property offsets')
    return dict(implementations=reports, total_outputs=1316300, heap_records=128, records_sha256=raw_hash)


if __name__ == '__main__':
    if len(sys.argv) != 2:
        raise SystemExit('usage: verify.py <probe-output-directory>')
    print(json.dumps(verify(Path(sys.argv[1])), ensure_ascii=False, indent=2))
