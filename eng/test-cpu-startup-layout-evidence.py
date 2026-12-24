"""Reject changes to layout evidence even after removing its fingerprint seal."""
import argparse
import copy
import gzip
import json
from pathlib import Path
import runpy
import shutil
import tempfile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('directory', type=Path)
args = parser.parse_args()
source = args.directory.resolve()
api = runpy.run_path(str(Path(__file__).with_name('analyze-cpu-startup-layout.py')))
baseline = api['analyze'](source)
with tempfile.TemporaryDirectory(prefix='Sharpest layout evidence ') as temporary:
    root = Path(temporary)/'archive'
    shutil.copytree(source, root)
    (root/'archive.json').unlink()
    # Removing the cached result ensures rejection comes from protocol/oracle validation.
    (root/'analysis.json').unlink()
    tests = []
    costs = 'process-sampling/0-Initialized.json.gz'
    for name, mutate in (
        ('scope', lambda d: d.update(FullAcceptance=True)),
        ('worker', lambda d: d.update(Implementation='Default')),
        ('host', lambda d: d.update(HostSHA256='0'*64)),
        ('binary', lambda d: d.update(BinarySHA256='0'*64)),
        ('configuration', lambda d: d.update(TieredPGO='1')),
        ('runtime', lambda d: d.update(HostRuntime='wrong')),
        ('clock', lambda d: d.update(StopwatchFrequency=0)),
        ('warmup', lambda d: d.update(WarmupsPerCase=0)),
        ('dispatch', lambda d: d['After'].update(IsaAvailable=-1)),
        ('missing sample', lambda d: d['Samples'].pop()),
        ('duplicate sample', lambda d: d['Samples'].__setitem__(1, copy.deepcopy(d['Samples'][0]))),
        ('output', lambda d: d['Samples'][0].update(OutputsLittleEndianBase64='AAAAAA==')),
        ('calls', lambda d: d['Samples'][0].update(Calls=1)),
        ('ticks', lambda d: d['Samples'][0].update(ElapsedTicks=-1)),
        ('GC count', lambda d: d['Samples'][0].update(ManagedCollections=[-1, 0, 0])),
    ):
        tests.append((name, costs, mutate))
    tests += [('checked output', 'checks/Initialized.json.gz', lambda d: d['Observation']['Outputs'][0].update(Actual=-1)),
              ('order', 'process-sampling/order.json', lambda d: d.reverse())]
    count = 0
    for name, relative, mutate in tests:
        path = root/relative
        original = path.read_bytes()
        compressed = relative.endswith('.gz')
        data = json.loads(gzip.decompress(original) if compressed else original.decode('utf-8-sig'))
        mutate(data)
        raw = json.dumps(data).encode()
        path.write_bytes(gzip.compress(raw) if compressed else raw)
        try:
            api['analyze'](root)
        except (ValueError, KeyError, TypeError):
            print('Rejected:', name)
        else:
            raise ValueError('accepted corrupt evidence: '+name)
        finally:
            path.write_bytes(original)
        count += 1
    for relative in ('baseline/production.dll', 'native/append.obj', 'native/append.startup.obj', 'host/DispatchProbe.dll', 'native/diagnostic.dll'):
        path = root/relative
        original = path.read_bytes()
        damaged = bytearray(original)
        damaged[min(0x400, len(damaged)-1)] ^= 1
        path.write_bytes(damaged)
        try:
            api['analyze'](root)
        except (ValueError, KeyError, TypeError):
            print('Rejected:', relative)
        else:
            raise ValueError('accepted damaged image: '+relative)
        finally:
            path.write_bytes(original)
        count += 1
    if api['analyze'](root) != baseline:
        raise ValueError('restored replay differs')
    print(f'Passed {count} corruption checks and restored layout replay.')
