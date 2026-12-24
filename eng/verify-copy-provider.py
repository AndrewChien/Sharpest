"""Verify frozen provider attribution, code views and preserved preparation history."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy
import struct
import zipfile

def require(condition, message):
    if not condition: raise ValueError(message)

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('directory', type=Path); parser.add_argument('--worktree', type=Path)
args = parser.parse_args(); root = args.directory.resolve()
seal = json.loads((root / 'archive.json').read_text(encoding='utf-8'))['SHA256']
require(set(seal) == {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()} - {'archive.json'}, 'archive coverage')
for name, value in seal.items():
    require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root / name) == value, 'archive: ' + name)
    if args.worktree and name.startswith('sources/'):
        require(sha(args.worktree / name.removeprefix('sources/')) == value, 'worktree: ' + name)
api = runpy.run_path(str(root / 'primary/sources/eng/analyze-copy-provider.py'))
result = api['analyze'](root / 'primary', args.worktree)
require((result['VerifiedChecks'], result['VerifiedGuards'], result['VerifiedHeapObservations'], result['VerifiedTimedOutputs'], result['BonferroniFamilySize']) ==
        (1800, 74304, 240, 856800, 123), 'protocol coverage')
PE = runpy.run_path(str(root / 'primary/sources/eng/verify-stack-probes.py'))['PE']
images = {name: PE(root / f'primary/native/{name}.dll') for name in ('Sharpest', 'Rust')}
rust = images['Rust']; call = rust.offset(0x138A)
require(rust.data[call] == 0xE8, 'Rust append copy call')
thunk = 0x138F + struct.unpack_from('<i', rust.data, call + 1)[0]
offset = rust.offset(thunk)
require(rust.data[offset:offset + 2] == bytes.fromhex('FF25'), 'Rust import thunk')
slot = thunk + 6 + struct.unpack_from('<i', rust.data, offset + 2)[0]
record = api['read'](root / 'primary/check-Rust.json.gz')['Provider']
require(slot == record['SlotRVA'] and rust.data[rust.offset(0x138F):rust.offset(0x138F) + 3] == bytes.fromhex('4C89F0'), 'Rust copy result discarded')
baseline = api['read'](root / 'primary/baselines/scoped.json')['SHA256']
for name, old in (('Sharpest', 'Candidate'), ('Rust', 'Rust')):
    for extension in ('dll.disasm.txt', 'dll.pe.txt'):
        require(sha(root / f'codegen/{name}.{extension}') == baseline[f'dynamic/native/{old}/O2/length.{extension}'], 'original code view: ' + name)
for mode in ('plain', 'optimized'):
    log = (root / f'validation/corruption-{mode}.log').read_text(encoding='utf-8-sig')
    require('Passed 47 corruption checks, positive GC retention and restored provider evidence.' in log and
            log.count('Verified 823543 ordered bootstrap resamples:') == 3, 'corruption checks: ' + mode)
with zipfile.ZipFile(root / 'validation/preflights.zip') as archive:
    inventory = json.loads(archive.read('inventory.json'))
    require(inventory['TimingPerformed'] is False and set(archive.namelist()) == set(inventory['SHA256']) | {'inventory.json'}, 'preflight inventory')
    for name, value in inventory['SHA256'].items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and hashlib.sha256(archive.read(name)).hexdigest().upper() == value, 'preflight: ' + name)
print(json.dumps(dict(CompilerChanged=False, FullLanguageAcceptance=False, FrozenEvidence=result,
                     RustCopyCallRVA=0x138A, RustCopyThunkRVA=thunk, RustCopySlotRVA=slot,
                     Images={name: dict(FileBytes=len(image.data), Imports=image.imports(),
                                        ExportFunctionBytes=len(image.function(image.export('append_length'))[1])) for name, image in images.items()}), ensure_ascii=False, indent=2))
