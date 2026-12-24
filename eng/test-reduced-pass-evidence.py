"""Reject corrupt backend evidence and independently check exact bootstrap endpoints."""
import argparse
import copy
import gzip
import itertools
import json
import math
from pathlib import Path
import runpy
import shutil
import tempfile

parser = argparse.ArgumentParser(description=__doc__); parser.add_argument('directory', type=Path)
args = parser.parse_args(); source = args.directory.resolve()
api = runpy.run_path(str(Path(__file__).with_name('analyze-reduced-append-passes.py')))
baseline = api['analyze'](source)
for suite in api['SUITES']:
    for other in ('Current', 'NoLate'):
        values = baseline['Backend'][suite]['ProcessMediansMs']
        logs = [math.log(a / b) for a, b in zip(values['Candidate'][4], values[other][4])]
        ordered = sorted(math.exp(sum(logs[i] for i in indices) / 7) for indices in itertools.product(range(7), repeat=7))
        interval = baseline['Backend'][suite]['Comparisons']['Candidate/' + other]['Cases'][4]
        for key, rank in (('Lower', math.floor(.05 / 32 * 7 ** 7)), ('Upper', math.ceil((1 - .05 / 32) * 7 ** 7) - 1)):
            api['require'](math.isclose(interval[key], ordered[rank], rel_tol=1e-12), 'ordered bootstrap endpoint')
        print('Verified 823543 ordered bootstrap resamples:', suite, other, flush=True)

with tempfile.TemporaryDirectory(prefix='Sharpest reduced pass evidence ') as temporary:
    root = Path(temporary) / 'archive'; shutil.copytree(source, root)
    (root / 'archive.json').unlink(); (root / 'analysis.json').unlink()
    tests = []
    for suite in api['SUITES']:
        sample = suite + '/backend-sampling/0-Candidate.json.gz'
        for label, mutate in (
            ('scope', lambda d: d.update(FullAcceptance=True)),
            ('implementation', lambda d: d.update(Implementation='Current')),
            ('compiler', lambda d: d.update(CompilerSHA256='0' * 64)),
            ('host', lambda d: d.update(HostSHA256='0' * 64)),
            ('clock', lambda d: d.update(StopwatchFrequency=0)),
            ('runtime', lambda d: d.update(HostRuntime='wrong')),
            ('passes', lambda d: d.update(RequestedPasses='default<O2>')),
            ('tiering', lambda d: d.update(TieredCompilation='1')),
            ('warmup', lambda d: d.update(WarmupsPerCase=0)),
            ('missing', lambda d: d['Rows'].pop()),
            ('duplicate', lambda d: d['Rows'].__setitem__(1, copy.deepcopy(d['Rows'][0]))),
            ('selected', lambda d: d['Rows'][0].update(SelectedFunctions=-1)),
            ('object', lambda d: d['Rows'][0].update(ObjectSHA256='0' * 64)),
            ('input', lambda d: d['Rows'][0].update(InputSHA256='0' * 64)),
            ('ticks', lambda d: d['Rows'][0].update(ElapsedTicks=-1)),
            ('GC', lambda d: d['Rows'][0].update(ManagedCollections=[-1, 0, 0])),
        ): tests.append((suite + ' ' + label, sample, mutate))
        tests.append((suite + ' order', suite + '/backend-sampling/order.json', lambda d: d.reverse()))
    tests += [
        ('scope', 'origin.json', lambda d: d.update(CompilerChanged=False)),
        ('compiler coverage', 'origin.json', lambda d: d['SourcesSHA256'].pop('src/Sharpest.Compiler/LlvmEmitter.Text.cs')),
        ('fixed output', 'runtime/fixed/check.json.gz', lambda d: d['Observations'][0]['Strings']['Outputs'][0].update(Actual=-1)),
        ('guard', 'runtime/fixed/check.json.gz', lambda d: d['Observations'][0]['Buffers']['Rows'][0].update(SHA256='0' * 64)),
        ('guard coverage', 'runtime/fixed/check.json.gz', lambda d: d['Observations'][0]['Buffers']['Rows'].pop()),
        ('dynamic output', 'runtime/dynamic/check.json.gz', lambda d: d['Rows'][0].update(Actual=-1)),
        ('varying output', 'runtime/varying/check.json.gz', lambda d: d['Rows'][0].update(Actual=-1)),
        ('heap', 'runtime/varying/heap.json.gz', lambda d: d['Rows'][0]['Observation'].update(PeakLiveRequestedBytes=-1)),
        ('preflight selection', 'independent/preflight-Candidate.json.gz', lambda d: d['Rows'][0].update(SelectedFunctions=-1)),
    ]
    count = 0
    for label, relative, mutate in tests:
        path = root / relative; original = path.read_bytes(); data = api['read'](path); mutate(data)
        raw = json.dumps(data).encode(); path.write_bytes(gzip.compress(raw) if path.suffix == '.gz' else raw)
        try: api['analyze'](root)
        except (ValueError, KeyError, TypeError): print('Rejected:', label, flush=True)
        else: raise ValueError('accepted corrupt evidence: ' + label)
        finally: path.write_bytes(original)
        count += 1
    for relative in ('sources/src/Sharpest.Compiler/NativeLlvm.cs', 'baselines/NativeLlvm.cs',
                     'shared/backend-inputs/dynamic-1.ll', 'independent/backend-inputs/dynamic-32.ll',
                     'independent/backend/0-Candidate/dynamic-8-0.obj', 'runtime/dynamic/native/Candidate/O2/length.dll'):
        path = root / relative; original = path.read_bytes(); data = bytearray(original); data[0] ^= 1; path.write_bytes(data)
        try: api['analyze'](root)
        except (ValueError, KeyError, TypeError): print('Rejected:', relative, flush=True)
        else: raise ValueError('accepted damaged artifact: ' + relative)
        finally: path.write_bytes(original)
        count += 1
    path = root / 'independent/backend-sampling/0-Candidate.json.gz'; original = path.read_bytes(); data = api['read'](path)
    data['Rows'][0]['ManagedCollections'] = [1, 0, 0]; path.write_bytes(gzip.compress(json.dumps(data).encode()))
    try:
        gc = api['analyze'](root)['Backend']['independent']['BatchesWithManagedCollections']
        api['require'](any(row['Implementation'] == 'Candidate' and row['ProcessIndex'] == 0 and row['Collections'] == [1, 0, 0] for row in gc), 'positive GC retention')
    finally: path.write_bytes(original)
    api['require'](api['analyze'](root) == baseline, 'restored replay')
    print(f'Passed {count} corruption checks, positive GC retention and restored backend evidence.', flush=True)
