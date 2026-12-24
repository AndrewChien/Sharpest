"""Replay reduced append passes, ablation artifacts and the final shipping decision."""
import argparse
from datetime import datetime
import hashlib
import json
from pathlib import Path
import runpy
import xml.etree.ElementTree as ET
import zipfile


def require(condition, message):
    if not condition: raise ValueError(message)


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def digest(data): return hashlib.sha256(data).hexdigest().upper()


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('directory', type=Path); parser.add_argument('--worktree', type=Path)
args = parser.parse_args(); root = args.directory.resolve()
seal = json.loads((root / 'archive.json').read_bytes())['SHA256']
require(set(seal) == {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()} - {'archive.json'}, 'archive coverage')
for name, value in seal.items():
    require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root / name) == value, 'archive: ' + name)
    if args.worktree and name.startswith('sources/'):
        require(sha(args.worktree / name.removeprefix('sources/')) == value, 'worktree document: ' + name)
api = runpy.run_path(str(root / 'primary/sources/eng/analyze-reduced-append-passes.py'))
result = api['analyze'](root / 'primary')
require(result['BonferroniFamilySize'] == 32 and
        sum(r['VerifiedOutputs'] for r in result['Runtime'].values()) == 5032 and
        sum(r['VerifiedGuardBuffers'] for r in result['Runtime'].values()) == 46080 and
        sum(r['VerifiedHeapObservations'] for r in result['Runtime'].values()) == 116, 'protocol coverage')
require(all(r['IdenticalToCurrent'] for r in result['Runtime'].values()) and
        all(b['ObjectsIdenticalToCurrent'] for b in result['Backend'].values()), 'object and image parity')
protocol = api['read'](root / 'validation/protocol.json')
require(protocol['PrimaryBaseline'] == 'Rust' and protocol['FullAcceptance'] is False and
        protocol['CostDecision'] == 'Accept only with at least one dynamic-suite aggregate upper bound below 1 and no confirmed individual or aggregate Candidate/Current regression; otherwise restore production. Shared and independent results are reported separately.', 'decision protocol')
created = datetime.fromisoformat(protocol['CreatedAt'])
for suite in api['SUITES']:
    for path in (root / f'primary/{suite}/backend-sampling').glob('*.json.gz'):
        require(created < datetime.fromisoformat(api['read'](path)['ProcessStartUtc']), 'protocol must precede timing')
improved = any(s['Comparisons']['Candidate/Current']['Aggregates']['dynamic']['Upper'] < 1 for s in result['Backend'].values())
regressions = []
for suite, data in result['Backend'].items():
    comparison = data['Comparisons']['Candidate/Current']
    regressions += [suite + '/' + row['Module'] for row in comparison['Cases'] if row['Lower'] > 1]
    regressions += [suite + '/' + kind for kind, row in comparison['Aggregates'].items() if row['Lower'] > 1]
accepted = improved and not regressions
decision = api['read'](root / 'validation/decision.json')
require(decision == dict(Decision='Accepted' if accepted else 'Rejected', ShippedCompilerChanged=accepted,
                         ConfirmedDynamicAggregateImprovement=improved, ConfirmedRegressions=regressions), 'shipping decision')
origin = api['read'](root / 'primary/origin.json')
if not accepted:
    restoration = api['read'](root / 'validation/restoration.json')
    require(restoration['ShippedCompilerChanged'] is False and restoration['ParentCommit'] == origin['ParentCommit'] and
            set(restoration['SourcesSHA256']) == set(origin['SourcesSHA256']), 'restoration scope')
    counters = next(x for x in ET.parse(root / 'validation/restored.trx').iter() if x.tag.endswith('Counters')).attrib
    require(int(counters['total']) == int(counters['passed']) == 127 and counters['failed'] == counters['notExecuted'] == '0', 'restored regression')
    require('验证通过：构建、回归套件与原生示例。' in (root / 'validation/restored.log').read_text(encoding='utf-8-sig'), 'restored examples')
    examples = list((root / 'validation/restored-examples').glob('*.exe')); require(len(examples) == 26, 'restored example coverage')
    for path in examples: require(path.read_bytes() == (root / 'primary/regression/examples' / path.name).read_bytes(), 'restored example parity')
for name, value in origin['SourcesSHA256'].items():
    expected = sha(root / 'primary/baselines/NativeLlvm.cs') if not accepted and name == 'src/Sharpest.Compiler/NativeLlvm.cs' else value
    if not accepted: require(restoration['SourcesSHA256'][name] == expected, 'restored source: ' + name)
    if args.worktree: require(sha(args.worktree / name) == expected, 'shipped source: ' + name)
for mode in ('plain', 'optimized'):
    log = (root / f'validation/corruption-{mode}.log').read_text(encoding='utf-8-sig')
    require('Passed 49 corruption checks, positive GC retention and restored backend evidence.' in log and
            log.count('Verified 823543 ordered bootstrap resamples:') == 4, 'corruption validation: ' + mode)
with zipfile.ZipFile(root / 'validation/ablation.zip') as archive:
    inventory = json.loads(archive.read('inventory.json'))
    require(inventory['TimingUsed'] is False and set(archive.namelist()) == set(inventory['SHA256']) | {'inventory.json'}, 'ablation inventory')
    for name, value in inventory['SHA256'].items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and digest(archive.read(name)) == value, 'ablation: ' + name)
    ablation = json.loads(archive.read('objects/analysis.json'))
    tool = root / 'primary/sources/eng/ablate-append-passes.py'
    require(digest(archive.read('tool.py')) == sha(tool) and
            ablation['Steps'] == list(runpy.run_path(str(tool))['STEPS']), 'ablation tool identity')
    require(ablation['PrimaryBaseline'] == 'Rust' and ablation['FullAcceptance'] is False and ablation['TimingUsed'] is False and
            ablation['RetainedIndices'] == [0, 1, 2, 4, 5] and len(ablation['Inputs']) == 15 and
            len(ablation['Variants']) == 16, 'ablation scope')
    require([row['Name'] for row in ablation['Variants']] == ['full', 'none'] +
            ['omit-' + str(n) for n in range(7)] + ['greedy-' + str(n) for n in range(7)], 'ablation order')
    tool_hashes = {Path(t['Path'].replace('\\', '/')).name: t['SHA256'] for t in origin['Tools']}
    require(ablation['LLVM_SHA256'] == tool_hashes['libLLVM.dll'], 'ablation LLVM identity')
    retained = list(range(7))
    for row in ablation['Variants']:
        name, indices = row['Name'], row['Indices']
        if name == 'full': require(indices == list(range(7)) and row['AllIRIdentical'] and row['AllObjectsIdentical'], 'production runner parity')
        elif name == 'none': require(indices == [], 'no-late control')
        elif name.startswith('omit-'): require(indices == [n for n in range(7) if n != int(name[5:])], 'leave-one-out sequence')
        else:
            require(name.startswith('greedy-') and indices == [n for n in retained if n != int(name[7:])], 'greedy sequence')
        require(set(row['Modules']) == set(ablation['Inputs']), 'ablation module coverage')
        require(row['Pipeline'] == ('function(' + ','.join(ablation['Steps'][n] for n in indices) + ')' if indices else None), 'ablation pipeline')
        for key, module in row['Modules'].items():
            reference = ablation['Inputs'][key]
            expected = (int(key.split('-')[-1]) if key.startswith('independent/dynamic-') else
                        1 if '/dynamic-' in key or key in ('runtime/dynamic', 'runtime/varying') else 0)
            require(module['SelectedFunctions'] == expected, 'ablation selected functions')
            for extension, label in (('codegen.ll', 'IR'), ('obj', 'Object')):
                actual = digest(archive.read('objects/' + name + '/' + key + '.' + extension))
                require(module[label] == actual and module[label + 'Identical'] == (actual == reference['Reference' + label]), 'ablation artifact parity')
        require(row['AllIRIdentical'] == all(m['IRIdentical'] for m in row['Modules'].values()) and
                row['AllObjectsIdentical'] == all(m['ObjectIdentical'] for m in row['Modules'].values()), 'ablation aggregate')
        if name.startswith('greedy-') and row['AllObjectsIdentical']: retained = indices
    require(retained == ablation['RetainedIndices'], 'greedy result')
    for key, reference in ablation['Inputs'].items():
        if key.startswith('runtime/'):
            suite = key.split('/')[1]; stem = dict(fixed='append', dynamic='length', varying='render')[suite]
            source = root / f'primary/runtime/{suite}/native/Candidate/O2/{stem}.ll'
            candidate = root / f'primary/runtime/{suite}/native/Candidate/O2/{stem}'
            current = root / f'primary/runtime/{suite}/native/Current/{stem}'
        else:
            suite, stem = key.split('/')
            source = root / f'primary/{suite}/backend-inputs/{stem}.ll'
            candidate = root / f'primary/{suite}/backend/-1-Candidate/{stem}'
            current = root / f'primary/{suite}/backend/-1-Current/{stem}'
        require(sha(source) == reference['SHA256'], 'ablation input identity')
        require(sha(current.with_suffix('.codegen.ll')) == reference['ReferenceIR'], 'ablation reference IR')
        current_obj = current.with_suffix('.obj') if key.startswith('runtime/') else current.with_name(current.name + '-0.obj')
        require(sha(current_obj) == reference['ReferenceObject'], 'ablation reference object')
        for extension in ('codegen.ll', 'obj'):
            actual = candidate.with_suffix('.' + extension) if extension != 'obj' or key.startswith('runtime/') else candidate.with_name(candidate.name + '-0.obj')
            require(actual.read_bytes() == archive.read('objects/greedy-6/' + key + '.' + extension), 'real compiler must reproduce diagnostic candidate')
print(json.dumps(dict(**decision, FullLanguageAcceptance=False, AblationModules=15, AblationVariants=16, Evidence=result), ensure_ascii=False, indent=2))
