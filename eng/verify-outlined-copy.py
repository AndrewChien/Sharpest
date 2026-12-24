"""Verify a rejected shared-copy experiment and the restored production sources."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy
import struct
import xml.etree.ElementTree as ET
import zipfile


def require(condition, message):
    if not condition: raise ValueError(message)


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest().upper()


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('directory', type=Path); parser.add_argument('--worktree', type=Path)
args = parser.parse_args(); root = args.directory.resolve()
seal = json.loads((root / 'archive.json').read_text(encoding='utf-8'))['SHA256']
require(set(seal) == {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()} - {'archive.json'}, 'archive coverage')
for name, value in seal.items():
    require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root / name) == value, 'archive: ' + name)
    if args.worktree and name.startswith('sources/'):
        require(sha(args.worktree / name.removeprefix('sources/')) == value, 'worktree document: ' + name)
api = runpy.run_path(str(root / 'primary/sources/eng/analyze-outlined-copy.py'))
result = api['analyze'](root / 'primary')
require(result['BonferroniFamilySize'] == 166 and
        sum(s['VerifiedOutputs'] for s in result['Suites'].values()) == 5032 and
        sum(s['VerifiedGuardBuffers'] for s in result['Suites'].values()) == 92160 and
        sum(s['VerifiedHeapObservations'] for s in result['Suites'].values()) == 116 and
        sum(s['VerifiedTimedOutputs'] for s in result['Suites'].values()) == 11390400, 'protocol coverage')
require(result['Suites']['fixed']['CandidateDllMatchesCurrent'], 'fixed image identity')
for suite, count in (('dynamic', 27), ('varying', 3)):
    comparison = result['Suites'][suite]['Comparisons']['Candidate/Current']
    require(comparison['Aggregate']['Lower'] > 1 and sum(row['Lower'] > 1 for row in comparison['Cases']) == count, 'rejected regression: ' + suite)

restored = {
    'src/Sharpest.Compiler/LlvmEmitter.Text.cs': 'Current.Text.cs',
    'benchmarks/memory-primitives/SmallCopyProbe.cs': 'Current.SmallCopyProbe.cs',
    'benchmarks/small-copy/Program.cs': 'Current.SmallCopyBench.cs',
    'tests/Sharpest.Compiler.Tests/SmallStringCopyTests.cs': 'Current.SmallStringCopyTests.cs'}
origin = api['read'](root / 'primary/origin.json')
restoration = api['read'](root / 'validation/restoration.json')
require(restoration['ShippedCompilerChanged'] is False and restoration['ParentCommit'] == origin['ParentCommit'] and
        set(restoration['SourcesSHA256']) == set(origin['SourcesSHA256']), 'restoration scope')
for name, value in origin['SourcesSHA256'].items():
    expected = sha(root / 'primary/baselines' / restored[name]) if name in restored else value
    require(restoration['SourcesSHA256'][name] == expected, 'restored source: ' + name)
    if args.worktree: require(sha(args.worktree / name) == expected, 'restored worktree: ' + name)
counters = next(x for x in ET.parse(root / 'validation/restored.trx').iter() if x.tag.endswith('Counters')).attrib
require(int(counters['total']) == int(counters['passed']) == 127 and counters['failed'] == counters['notExecuted'] == '0', 'restored focused regression')
require('验证通过：构建、回归套件与原生示例。' in (root / 'validation/restored.log').read_text(encoding='utf-8-sig'), 'restored native examples')
examples = list((root / 'validation/restored-examples').glob('*.exe'))
require(len(examples) == 26, 'restored example coverage')
PE = runpy.run_path(str(root / 'primary/sources/eng/verify-stack-probes.py'))['PE']
for path in examples:
    image = PE(path); original = PE(root / 'primary/regression/examples' / path.name)
    if path.name != 'strings.exe':
        def text(image):
            section = next(row for row in image.sections if row[0] == '.text')
            return image.data[section[4]:section[4] + section[3]]
        require(text(image) == text(original) and image.imports() == original.imports(), 'unrelated example changed: ' + path.name)

views = api['read'](root / 'primary/codegen/origin.json')['Images']
require({(row['Suite'], row['Implementation']) for row in views} == {(s, n) for s in api['SUITES'] for n in api['IMPLS']} and len(views) == 9, 'code view coverage')
for row in views:
    require(sha(root / 'primary' / row['Binary']) == row['SHA256'], 'code view image')
    for extension in ('pe.txt', 'disasm.txt'):
        require((root / f'primary/codegen/{row["Suite"]}-{row["Implementation"]}.{extension}').stat().st_size > 1000, 'missing code view')
code = {}
for suite, stem, helper, call in (('dynamic', 'length', 0x10F0, 0x15B5), ('varying', 'render', 0x10B0, 0x1178)):
    image = PE(root / f'primary/{suite}/native/Candidate/O2/{stem}.dll')
    at = image.offset(helper); body = image.data[at:at + 90]
    require(body[:6] == bytes.fromhex('4983F8110F83') and body[10:] == bytes.fromhex(
        '4983F8087211488B024A8B5402F84889014A895401F8C34983F804720F8B02428B5402FC890142895401FCC3'
        '4983F80272130FB702420FB75402FE6689016642895401FEC34D85C074050FB6028801C3'), 'actual short copy body')
    at = image.offset(call)
    require(image.data[at] == 0xE8 and call + 5 + struct.unpack_from('<i', image.data, at + 1)[0] == helper, 'actual shared call')
    fallback = helper + 10 + struct.unpack_from('<i', body, 6)[0]
    require(fallback > helper and image.data[image.offset(fallback):image.offset(fallback) + 3] == bytes.fromhex('488BC1'), 'actual large copy target')
    code[suite] = dict(HelperRVA=helper, HelperBytes=90, CallRVA=call, LargeCopyRVA=fallback)
for mode in ('plain', 'optimized'):
    log = (root / f'validation/corruption-{mode}.log').read_text(encoding='utf-8-sig')
    require('Passed 62 corruption checks, positive GC retention and restored all three suites.' in log and
            log.count('Verified 823543 ordered bootstrap resamples:') == 6, 'corruption validation: ' + mode)
with zipfile.ZipFile(root / 'validation/failed-probe.zip') as archive:
    inventory = json.loads(archive.read('inventory.json'))
    require(inventory['TimingPerformed'] is False and set(archive.namelist()) == set(inventory['SHA256']) | {'inventory.json'}, 'failed probe scope')
    for name, value in inventory['SHA256'].items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and hashlib.sha256(archive.read(name)).hexdigest().upper() == value, 'failed probe: ' + name)
    require('活动的测试运行已中止' in archive.read('focused.log').decode('utf-8-sig'), 'aborted probe history')
print(json.dumps(dict(Decision='Rejected', ShippedCompilerChanged=False, FullLanguageAcceptance=False,
                     RestoredFocusedPassed=127, RestoredNativeExamples=26, SharedCopyCode=code, Evidence=result), ensure_ascii=False, indent=2))
