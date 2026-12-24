"""Reject malformed shared-copy evidence without archive fingerprints."""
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
api = runpy.run_path(str(Path(__file__).with_name('analyze-outlined-copy.py')))
baseline = api['analyze'](source)
for suite in api['SUITES']:
    for other in ('Rust', 'Current'):
        values = baseline['Suites'][suite]['ProcessMediansNsPerCall']
        logs = [math.log(a / b) for a, b in zip(values['Candidate'][0], values[other][0])]
        ordered = sorted(math.exp(sum(logs[i] for i in indices) / 7) for indices in itertools.product(range(7), repeat=7))
        interval = baseline['Suites'][suite]['Comparisons']['Candidate/' + other]['Cases'][0]
        for key, rank in (('Lower', math.floor(.05 / 166 * 7 ** 7)), ('Upper', math.ceil((1 - .05 / 166) * 7 ** 7) - 1)):
            api['require'](math.isclose(interval[key], ordered[rank], rel_tol=1e-12), 'ordered bootstrap endpoint')
        print('Verified 823543 ordered bootstrap resamples:', suite, other, flush=True)

with tempfile.TemporaryDirectory(prefix='Sharpest outlined copy evidence ') as temporary:
    root = Path(temporary) / 'archive'; shutil.copytree(source, root)
    (root / 'archive.json').unlink(); (root / 'analysis.json').unlink()
    tests = []
    for suite in api['SUITES']:
        field = 'Samples' if suite == 'fixed' else 'Rows'
        sample = suite + '/sampling/0-Candidate.json.gz'
        for label, mutate in (
            ('scope', lambda d: d.update(FullAcceptance=True)),
            ('implementation', lambda d: d.update(Implementation='Rust')),
            ('host', lambda d: d.update(HostSHA256='0' * 64)),
            ('compiler', lambda d: d.update(CompilerSHA256='0' * 64)),
            ('binary', lambda d: d.update(BinarySHA256='0' * 64)),
            ('tiering', lambda d: d.update(TieredCompilation='1')),
            ('clock', lambda d: d.update(StopwatchFrequency=0)),
            ('runtime', lambda d: d.update(HostRuntime='wrong')),
            ('warmups', lambda d: d.update(WarmupsPerCase=0)),
            ('missing sample', lambda d, f=field: d[f].pop()),
            ('duplicate sample', lambda d, f=field: d[f].__setitem__(1, copy.deepcopy(d[f][0]))),
            ('output', lambda d, f=field: d[f][0].update(OutputsLittleEndianBase64='AAAAAA==')),
            ('ticks', lambda d, f=field: d[f][0].update(ElapsedTicks=-1)),
            ('GC', lambda d, f=field: d[f][0].update(ManagedCollections=[-1, 0, 0])),
        ): tests.append((suite + ' ' + label, sample, mutate))
        tests.append((suite + ' order', suite + '/sampling/order.json', lambda d: d.reverse()))
    tests += [
        ('source coverage', 'origin.json', lambda d: d['SourcesSHA256'].pop('src/Sharpest.Compiler/NativeLlvm.cs')),
        ('compiler coverage', 'origin.json', lambda d: d['SourcesSHA256'].pop('src/Sharpest.Compiler/NativeCpuStartup.cs')),
        ('fixed output', 'fixed/check.json.gz', lambda d: d['Observations'][0]['Strings']['Outputs'][0].update(Actual=-1)),
        ('inline guard', 'fixed/check.json.gz', lambda d: d['Observations'][0]['Buffers']['Rows'][0].update(SHA256='0' * 64)),
        ('shared guard', 'fixed/check.json.gz', lambda d: d['Observations'][0]['RuntimeBuffers']['Rows'][0].update(SHA256='0' * 64)),
        ('shared guard coverage', 'fixed/check.json.gz', lambda d: d['Observations'][0]['RuntimeBuffers']['Rows'].pop()),
        ('shared guard image', 'fixed/check.json.gz', lambda d: d['Observations'][0].update(RuntimeGuardSHA256='0' * 64)),
        ('dynamic output', 'dynamic/check.json.gz', lambda d: d['Rows'][0].update(Actual=-1)),
        ('varying output', 'varying/check.json.gz', lambda d: d['Rows'][0].update(Actual=-1)),
        ('heap output', 'dynamic/heap.json.gz', lambda d: d['Rows'][0]['Observation'].update(Output=-1)),
        ('heap requests', 'varying/heap.json.gz', lambda d: d['Rows'][0]['Observation'].update(PeakLiveRequestedBytes=1)),
    ]
    count = 0
    for label, relative, mutate in tests:
        path = root / relative; original = path.read_bytes(); value = api['read'](path); mutate(value)
        raw = json.dumps(value).encode(); path.write_bytes(gzip.compress(raw) if path.suffix == '.gz' else raw)
        try: api['analyze'](root)
        except (ValueError, KeyError, TypeError): print('Rejected:', label, flush=True)
        else: raise ValueError('accepted corrupt evidence: ' + label)
        finally: path.write_bytes(original)
        count += 1
    for relative in ('fixed/native/Candidate/O2/append.dll', 'dynamic/native/Current/O2/length.dll',
                     'varying/native/Rust/O2/render.dll', 'fixed/host/SmallCopyBench.dll',
                     'sources/src/Sharpest.Compiler/LlvmEmitter.Text.cs', 'baselines/Current.Text.cs'):
        path = root / relative; original = path.read_bytes(); damaged = bytearray(original); damaged[0] ^= 1; path.write_bytes(damaged)
        try: api['analyze'](root)
        except (ValueError, KeyError, TypeError): print('Rejected:', relative, flush=True)
        else: raise ValueError('accepted damaged artifact: ' + relative)
        finally: path.write_bytes(original)
        count += 1
    path = root / 'dynamic/sampling/0-Candidate.json.gz'; original = path.read_bytes(); value = api['read'](path)
    value['Rows'][0]['ManagedCollections'] = [1, 0, 0]; path.write_bytes(gzip.compress(json.dumps(value).encode()))
    try:
        gc = api['analyze'](root)['Suites']['dynamic']['BatchesWithManagedCollections']
        api['require'](any(row['Implementation'] == 'Candidate' and row['ProcessIndex'] == 0 and row['Collections'] == [1, 0, 0] for row in gc), 'GC retention')
    finally: path.write_bytes(original)
    api['require'](api['analyze'](root) == baseline, 'restored replay')
    print(f'Passed {count} corruption checks, positive GC retention and restored all three suites.', flush=True)
