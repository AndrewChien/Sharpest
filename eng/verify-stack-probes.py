"""Independently verify saved stack-page observations, PE code and fingerprints."""

import argparse
import hashlib
import json
import re
import struct
from collections import Counter
from pathlib import Path


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


class PE:
    def __init__(self, path):
        self.data = path.read_bytes()
        self.path = path
        pe = self.u32(0x3C)
        require(self.data[pe:pe+4] == b'PE\0\0' and self.u16(pe+4) == 0x8664, f'not x64 PE: {path}')
        self.optional = pe+24
        require(self.u16(self.optional) == 0x20B, f'not PE32+: {path}')
        self.sections = []
        table = self.optional+self.u16(pe+20)
        for i in range(self.u16(pe+6)):
            at = table+40*i
            name = self.data[at:at+8].rstrip(b'\0').decode('ascii')
            size, rva, raw_size, raw_at = struct.unpack_from('<IIII', self.data, at+8)
            self.sections.append((name, size, rva, raw_size, raw_at))
        require(self.directory(14) == (0, 0), f'CLR metadata: {path}')

    def u16(self, at):
        return struct.unpack_from('<H', self.data, at)[0]

    def u32(self, at):
        return struct.unpack_from('<I', self.data, at)[0]

    def directory(self, index):
        return struct.unpack_from('<II', self.data, self.optional+112+index*8)

    def offset(self, rva):
        for _, size, base, raw_size, raw_at in self.sections:
            if base <= rva < base+max(size, raw_size):
                return raw_at+rva-base
        raise ValueError(f'RVA outside sections: {rva:X}, {self.path}')

    def string(self, rva):
        return self.data[self.offset(rva):].split(b'\0', 1)[0].decode('ascii')

    def imports(self):
        rva, _ = self.directory(1)
        names = []
        if rva:
            at = self.offset(rva)
            while any(self.data[at:at+20]):
                names.append(self.string(self.u32(at+12)).upper())
                at += 20
        return names

    def export(self, wanted):
        rva, _ = self.directory(0)
        at = self.offset(rva)
        count, functions, names, ordinals = struct.unpack_from('<IIII', self.data, at+24)
        for index in range(count):
            if self.string(self.u32(self.offset(names)+index*4)) == wanted:
                ordinal = self.u16(self.offset(ordinals)+index*2)
                return self.u32(self.offset(functions)+ordinal*4)
        raise ValueError(f'missing export {wanted}: {self.path}')

    def function(self, rva):
        base, length = self.directory(3)
        at = self.offset(base)
        for i in range(0, length, 12):
            start, end, _ = struct.unpack_from('<III', self.data, at+i)
            if start <= rva < end:
                return start, self.data[self.offset(start):self.offset(start)+end-start]
        raise ValueError(f'missing unwind function: {rva:X}, {self.path}')

    def probe(self):
        start, code = self.function(self.export('probe'))
        match = re.search(rb'\xB8(.{4})\xE8(.{4})\x48\x29\xC4', code, re.DOTALL)
        require(match, f'expected large-frame call followed by stack subtraction: {self.path}')
        frame = struct.unpack('<I', match[1])[0]
        require(frame >= 262144, f'large frame optimized away: {self.path}')
        target = start+match.start()+10+struct.unpack('<i', match[2])[0]
        _, helper = self.function(target)
        # Inspect the linked target, rather than assuming any call is a stack probe.
        require(b'\x65\x4C\x8B\x1C\x25\x10\0\0\0' in helper
                and b'\x00\xF0\xFF\xFF' in helper, f'expected StackLimit and page stepping: {self.path}')
        text = next(section for section in self.sections if section[0] == '.text')
        return dict(ProbeRVA=f'0x{start:X}', ProbeBytes=len(code), StackSubBytes=frame,
                    HelperRVA=f'0x{target:X}', HelperBytes=len(helper),
                    HelperSHA256=hashlib.sha256(helper).hexdigest().upper(), TextBytes=text[1], Imports=self.imports())


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('directory', type=Path)
    parser.add_argument('--worktree', type=Path)
    args = parser.parse_args()
    root = args.directory
    summary = json.loads((root/'summary.json').read_text(encoding='utf-8-sig'))
    require(summary['PrimaryBaseline'] == 'Rust' and summary['FullAcceptance'] is False, 'incorrect acceptance scope')
    for relative, expected in summary['SHA256'].items():
        require(digest(root/relative) == expected, f'fingerprint mismatch: {relative}')
        if args.worktree and relative.startswith('sources/'):
            require(digest(args.worktree/relative.removeprefix('sources/')) == expected, f'worktree mismatch: {relative}')
    rows = json.loads((root/'native/observations.json').read_text(encoding='utf-8'))
    source = [r for r in rows if r['Kind'] == 'SharpestSource']
    require(Counter((r['Mode'], r['Depth']) for r in source) == Counter((m, d) for m in ['O0', 'O2'] for d in [254, 255]), 'source cases incomplete')
    require(all(r['HIR'] == r['ExitCode'] == 7 for r in source), 'source result mismatch')
    outputs = [r for r in rows if r['Kind'] == 'Backend']
    expected_arguments = [(0, 0, 0, 0, 0, 0), (1, 2, 3, 5, 7, 11), (-1, -2, -3, -5, -7, -11),
                          (-2147483648, 2147483647, -1, 0, 1, 17), (2147483647, -2147483648, 13, -17, 19, -23),
                          (123456789, 2, 3, 5, 7, 11)]
    require(Counter((r['Implementation'], r['Mode'], tuple(r['Arguments'])) for r in outputs)
            == Counter((i, m, a) for i in ['Sharpest', 'Rust'] for m in ['O0', 'O2'] for a in expected_arguments), 'backend cases incomplete')
    for row in outputs:
        value = (sum(a*w for a, w in zip(row['Arguments'], [1, 3, 5, 7, 11, 13]))+7) % (1 << 32)
        value = value if value < (1 << 31) else value-(1 << 32)
        require(row['Expected'] == row['Actual'] == value, f'backend oracle mismatch: {row}')
    growth = [r for r in rows if r['Kind'] == 'StackGrowth']
    require(Counter(r['Mode'] for r in growth) == Counter(['O0', 'O2']), 'growth cases incomplete')
    for row in growth:
        require(row['ExitCode'] == 0 and not row['StandardError'], 'growth process failed')
        lines = row['StandardOutput'].splitlines()
        require(len(lines) == 8 and all(re.fullmatch('[0-9A-F]{16}', line) for line in lines), 'observation format')
        low, high, query, state1, protect1, state2, protect2, result = [int(s, 16) for s in lines]
        require(low < query < high and high-query == 131072, 'queried address outside stack')
        require((state1, protect1, state2, protect2, result) == (8192, 0, 4096, 4, 123457072), 'page did not change from reserve to committed read/write')
        pe = PE(root/f'native/{row["Mode"]}/observer.exe')
        require(struct.unpack_from('<Q', pe.data, pe.optional+80)[0] < 262144, 'initial stack commit too large')
    binaries = list((root/'native').glob('*/*.dll'))+list((root/'native').glob('*/*.exe'))
    for path in binaries:
        require(set(PE(path).imports()) <= {'KERNEL32.DLL'}, f'added runtime DLL import: {path}')
    probes = {f'{i}-{m}': PE(root/(f'native/{m}/sharpest.dll' if i == 'Sharpest' else f'rust/{m}/rust.dll')).probe()
              for i in ['Sharpest', 'Rust'] for m in ['O0', 'O2']}
    require(len({p['HelperSHA256'] for p in probes.values()}) == 1, 'linked stack-probe helpers differ')
    archived = 0
    manifest_path = root/'archive-manifest.json'
    if manifest_path.exists():
        manifest = json.loads(manifest_path.read_text(encoding='utf-8'))
        for relative, expected in manifest['SHA256'].items():
            require(digest(root/relative) == expected, f'archive fingerprint mismatch: {relative}')
        actual = {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive-manifest.json'}
        require(actual == set(manifest['SHA256']), 'archive contains unhashed or missing files')
        archived = len(actual)
    print(json.dumps(dict(PrimaryBaseline='Rust', FullAcceptance=False, SourceCases=len(source),
                          NativeOutputs=len(outputs), RealStackGrowthProcesses=len(growth), NativeImages=len(binaries),
                          Fingerprints=len(summary['SHA256']), ArchivedFiles=archived,
                          WorktreeMatched=bool(args.worktree), Probes=probes), indent=2))


if __name__ == '__main__':
    main()
