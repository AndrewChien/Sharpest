"""Exercise semantic evidence checks without relying on the archive seal."""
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
api = runpy.run_path(str(Path(__file__).with_name('analyze-copy-provider.py')))
baseline = api['analyze'](source)
for pair in ('Sharpest/Rust', 'RustStatic/Rust', 'Sharpest/RustStatic'):
    left, right = pair.split('/')
    values = baseline['ProcessMediansNsPerCall']
    logs = [math.log(a / b) for a, b in zip(values[left]['257/0'], values[right]['257/0'])]
    ordered = sorted(math.exp(sum(logs[i] for i in indices) / 7) for indices in itertools.product(range(7), repeat=7))
    interval = baseline['Comparisons'][pair]['Cases'][0]
    for key, rank in (('Lower', math.floor(.05 / 123 * 7 ** 7)), ('Upper', math.ceil((1 - .05 / 123) * 7 ** 7) - 1)):
        api['require'](math.isclose(interval[key], ordered[rank], rel_tol=1e-12), 'ordered bootstrap endpoint')
    print('Verified 823543 ordered bootstrap resamples:', pair, flush=True)

with tempfile.TemporaryDirectory(prefix='Sharpest copy provider evidence ') as temporary:
    root = Path(temporary) / 'archive'; shutil.copytree(source, root)
    (root / 'archive.json').unlink(); (root / 'analysis.json').unlink()
    sample = 'sampling/0-RustStatic.json.gz'
    tests = [
        ('scope', sample, lambda d: d.update(FullAcceptance=True)),
        ('implementation', sample, lambda d: d.update(Implementation='Rust')),
        ('compiler changed', sample, lambda d: d.update(CompilerChanged=True)),
        ('host', sample, lambda d: d.update(HostSHA256='0' * 64)),
        ('binary', sample, lambda d: d.update(RustSHA256='0' * 64)),
        ('architecture', sample, lambda d: d.update(HostArchitecture='X86')),
        ('runtime', sample, lambda d: d.update(HostRuntime='wrong')),
        ('tiering', sample, lambda d: d.update(TieredCompilation='1')),
        ('clock', sample, lambda d: d.update(StopwatchFrequency=0)),
        ('warmups', sample, lambda d: d.update(WarmupsPerCase=0)),
        ('missing sample', sample, lambda d: d['Rows'].pop()),
        ('duplicate sample', sample, lambda d: d['Rows'].__setitem__(1, copy.deepcopy(d['Rows'][0]))),
        ('sample order', sample, lambda d: d['Rows'].reverse()),
        ('output', sample, lambda d: d['Rows'][0].update(OutputsLittleEndianBase64='AAAAAA==')),
        ('elapsed', sample, lambda d: d['Rows'][0].update(ElapsedTicks=-1)),
        ('allocation', sample, lambda d: d['Rows'][0].update(ManagedAllocatedBytes=-1)),
        ('GC', sample, lambda d: d['Rows'][0].update(ManagedCollections=[-1, 0, 0])),
        ('restoration', sample, lambda d: d['Provider'].update(RestorationVerified=False)),
        ('restored pointer', sample, lambda d: d['Provider'].update(RestoredIATAddress=0)),
        ('active pointer', sample, lambda d: d['Provider'].update(ActiveIATAddress=0)),
        ('slot', sample, lambda d: d['Provider'].update(SlotRVA=0)),
        ('module base', sample, lambda d: d['Provider'].update(RustModuleAddress=0)),
        ('text after', sample, lambda d: d['Provider'].update(RustTextAfterSHA256='0' * 64)),
        ('text both', sample, lambda d: d['Provider'].update(RustTextSHA256='0' * 64, RustTextAfterSHA256='0' * 64)),
        ('provider path', sample, lambda d: d['Provider']['Active'].update(ResolvedPath='other.dll')),
        ('provider hash', sample, lambda d: d['Provider']['Active'].update(SHA256='0' * 64)),
        ('provider entry', sample, lambda d: d['Provider']['Active'].update(EntryBytesBase64='AAAAAA==')),
        ('provider stable', sample, lambda d: d['Provider']['Final'].update(Bytes=0)),
        ('original path', 'check-Rust.json.gz', lambda d: d['Provider']['Before'].update(ResolvedPath='other.dll')),
        ('check output', 'check-Sharpest.json.gz', lambda d: d['Rows'][0].update(Actual=-1)),
        ('check missing', 'check-Sharpest.json.gz', lambda d: d['Rows'].pop()),
        ('guard output', 'guard-Sharpest.json.gz', lambda d: d['Guard']['Rows'][0].update(SHA256='0' * 64)),
        ('guard missing', 'guard-Rust.json.gz', lambda d: d['Guard']['Rows'].pop()),
        ('guard duplicate', 'guard-Rust.json.gz', lambda d: d['Guard']['Rows'].__setitem__(1, copy.deepcopy(d['Guard']['Rows'][0]))),
        ('heap output', 'heap-Sharpest.json.gz', lambda d: d['Rows'][0]['Observation'].update(Output=-1)),
        ('heap requests', 'heap-Sharpest.json.gz', lambda d: d['Rows'][0]['Observation'].update(PeakLiveRequestedBytes=1)),
        ('heap missing', 'heap-RustStatic.json.gz', lambda d: d['Rows'].pop()),
        ('source coverage', 'origin.json', lambda d: d['SourcesSHA256'].pop('benchmarks/copy-provider/Program.cs')),
        ('compiler coverage', 'origin.json', lambda d: d.update(CompilerSourcesSHA256={})),
        ('host coverage', 'origin.json', lambda d: d.update(HostFilesSHA256={})),
        ('controls', 'controls.json', lambda d: d.update(SharpestCopyRVA=0)),
        ('order', 'sampling/order.json', lambda d: d.reverse()),
        ('duplicate worker', sample, lambda d: d.update({key: api['read'](root / 'sampling/0-Rust.json.gz')[key] for key in ('PID', 'ProcessStartUtc')})),
    ]
    count = 0
    for label, relative, mutate in tests:
        path = root / relative; original = path.read_bytes(); value = api['read'](path); mutate(value)
        raw = json.dumps(value).encode(); path.write_bytes(gzip.compress(raw) if path.suffix == '.gz' else raw)
        try: api['analyze'](root)
        except (ValueError, KeyError, TypeError): print('Rejected:', label, flush=True)
        else: raise ValueError('accepted corrupted evidence: ' + label)
        finally: path.write_bytes(original)
        count += 1
    for relative in ('native/Sharpest.dll', 'native/Rust.dll', 'host/CopyProviderBench.dll',
                     'sources/benchmarks/copy-provider/ProviderSession.cs'):
        path = root / relative; original = path.read_bytes(); damaged = bytearray(original); damaged[0] ^= 1; path.write_bytes(damaged)
        try: api['analyze'](root)
        except (ValueError, KeyError, TypeError): print('Rejected:', relative, flush=True)
        else: raise ValueError('accepted damaged artifact: ' + relative)
        finally: path.write_bytes(original)
        count += 1
    # A valid positive GC count remains visible instead of being discarded.
    path = root / sample; original = path.read_bytes(); value = api['read'](path)
    value['Rows'][0]['ManagedCollections'] = [1, 0, 0]; path.write_bytes(gzip.compress(json.dumps(value).encode()))
    try:
        gc = api['analyze'](root)['BatchesWithManagedCollections']
        api['require'](any(row['Implementation'] == 'RustStatic' and row['ProcessIndex'] == 0 and row['Collections'] == [1, 0, 0] for row in gc), 'positive GC retention')
    finally: path.write_bytes(original)
    api['require'](api['analyze'](root) == baseline, 'restored evidence replay')
    print(f'Passed {count} corruption checks, positive GC retention and restored provider evidence.', flush=True)
