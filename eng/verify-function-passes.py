"""Verify a rejected function-runner experiment and restored production sources."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy
import xml.etree.ElementTree as ET
import zipfile


def require(condition, message):
    if not condition: raise ValueError(message)


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest().upper()


parser = argparse.ArgumentParser(description=__doc__); parser.add_argument('directory', type=Path); parser.add_argument('--worktree', type=Path)
args = parser.parse_args(); root = args.directory.resolve()
seal = json.loads((root / 'archive.json').read_text(encoding='utf-8'))['SHA256']
require(set(seal) == {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()} - {'archive.json'}, 'archive coverage')
for name, value in seal.items():
    require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root / name) == value, 'archive: ' + name)
    if args.worktree and name.startswith('sources/'):
        require(sha(args.worktree / name.removeprefix('sources/')) == value, 'worktree document: ' + name)
api = runpy.run_path(str(root / 'primary/sources/eng/analyze-function-passes.py'))
result = api['analyze'](root / 'primary')
require(result['BonferroniFamilySize'] == 32 and
        sum(r['VerifiedOutputs'] for r in result['Runtime'].values()) == 5032 and
        sum(r['VerifiedGuardBuffers'] for r in result['Runtime'].values()) == 46080 and
        sum(r['VerifiedHeapObservations'] for r in result['Runtime'].values()) == 116, 'protocol coverage')
require(all(r['IdenticalToCurrent'] for r in result['Runtime'].values()) and
        all(b['ObjectsIdenticalToCurrent'] and b['CodegenIdenticalToCurrent'] for b in result['Backend'].values()), 'artifact parity')
comparison = result['Backend']['shared']['Comparisons']['Candidate/Current']
require(next(r for r in comparison['Cases'] if r['Module'] == 'dynamic-8')['Lower'] > 1, 'rejected backend regression')
require(all(c['Upper'] >= 1 for s in result['Backend'].values() for c in s['Comparisons']['Candidate/Current']['Aggregates'].values()), 'no confirmed aggregate improvement')
origin = api['read'](root / 'primary/origin.json'); restoration = api['read'](root / 'validation/restoration.json')
require(restoration['ShippedCompilerChanged'] is False and restoration['ParentCommit'] == origin['ParentCommit'] and
        set(restoration['SourcesSHA256']) == set(origin['SourcesSHA256']), 'restoration scope')
for name, value in origin['SourcesSHA256'].items():
    expected = sha(root / 'primary/baselines/NativeLlvm.cs') if name == 'src/Sharpest.Compiler/NativeLlvm.cs' else value
    require(restoration['SourcesSHA256'][name] == expected, 'restored source: ' + name)
    if args.worktree: require(sha(args.worktree / name) == expected, 'restored worktree: ' + name)
counters = next(x for x in ET.parse(root / 'validation/restored.trx').iter() if x.tag.endswith('Counters')).attrib
require(int(counters['total']) == int(counters['passed']) == 127 and counters['failed'] == counters['notExecuted'] == '0', 'restored regression')
require('验证通过：构建、回归套件与原生示例。' in (root / 'validation/restored.log').read_text(encoding='utf-8-sig'), 'restored native examples')
examples = list((root / 'validation/restored-examples').glob('*.exe')); require(len(examples) == 26, 'restored example coverage')
for path in examples: require(path.read_bytes() == (root / 'primary/regression/examples' / path.name).read_bytes(), 'restored example parity: ' + path.name)
for mode in ('plain', 'optimized'):
    log = (root / f'validation/corruption-{mode}.log').read_text(encoding='utf-8-sig')
    require('Passed 49 corruption checks, positive GC retention and restored backend evidence.' in log and
            log.count('Verified 823543 ordered bootstrap resamples:') == 4, 'corruption validation: ' + mode)
with zipfile.ZipFile(root / 'validation/preflights.zip') as archive:
    inventory = json.loads(archive.read('inventory.json'))
    require(inventory['TimingUsed'] is False and set(archive.namelist()) == set(inventory['SHA256']) | {'inventory.json'}, 'preflight scope')
    for name, value in inventory['SHA256'].items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and hashlib.sha256(archive.read(name)).hexdigest().upper() == value, 'preflight: ' + name)
    require(json.loads(archive.read('codegen-preflight/scope.json').decode('utf-8-sig'))['TimingUsed'] is False, 'concurrent preflight scope')
    for key in api['MODULES']:
        for extension in ('codegen.ll', 'obj'):
            stem = key if extension != 'obj' else key + '-0'
            require(archive.read(f'codegen-preflight/backend/-1-Candidate/{stem}.{extension}') ==
                    archive.read(f'codegen-preflight/backend/-1-Current/{stem}.{extension}'), 'preflight artifact parity')
print(json.dumps(dict(Decision='Rejected', ShippedCompilerChanged=False, FullLanguageAcceptance=False,
                     RestoredFocusedPassed=127, RestoredNativeExamples=26, Evidence=result), ensure_ascii=False, indent=2))
