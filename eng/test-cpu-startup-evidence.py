"""Reject malformed startup evidence independently of the archive fingerprint seal."""
import argparse
import base64
import copy
import gzip
import itertools
import json
import math
from pathlib import Path
import runpy
import shutil
import tempfile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('directory', type=Path)
args = parser.parse_args()
source = args.directory.resolve()
api = runpy.run_path(str(Path(__file__).with_name('analyze-cpu-startup.py')))
baseline = api['analyze'](source)
v = baseline['ProcessMediansNsPerCall']
logs = [math.log(a/b) for a, b in zip(v['Production'][0], v['Rust'][0])]
ordered = sorted(math.exp(sum(logs[i] for i in indices)/7) for indices in itertools.product(range(7), repeat=7))
interval = baseline['Comparisons']['Production/Rust']['Cases'][0]
family = baseline['BonferroniFamilySize']
for field, rank in (('Lower', math.floor(.05/family*7**7)), ('Upper', math.ceil((1-.05/family)*7**7)-1)):
    api['require'](math.isclose(interval[field], ordered[rank], rel_tol=1e-12), 'ordered bootstrap endpoint')
print('Verified 823543 ordered bootstrap resamples.')
with tempfile.TemporaryDirectory(prefix='Sharpest startup evidence ') as temporary:
    root = Path(temporary)/'archive'
    shutil.copytree(source, root)
    (root/'archive.json').unlink()
    tests = []
    costs = 'sampling/costs-0-Production.json.gz'
    startup = 'sampling/startup-0-Production.json.gz'
    for name, mutate in (
        ('wrong baseline', lambda d: d.update(PrimaryBaseline='DotNet')),
        ('wrong worker', lambda d: d.update(Implementation='Previous')),
        ('wrong binary', lambda d: d.update(BinarySHA256='0'*64)),
        ('wrong compiler', lambda d: d.update(CompilerSHA256='0'*64)),
        ('wrong clock', lambda d: d.update(StopwatchFrequency=0)),
        ('wrong tiering', lambda d: d.update(TieredCompilation='1')),
        ('wrong warmup', lambda d: d.update(WarmupsPerCase=0)),
        ('duplicate sample', lambda d: d['Samples'].__setitem__(1, copy.deepcopy(d['Samples'][0]))),
        ('missing sample', lambda d: d['Samples'].pop()),
        ('wrong output', lambda d: d['Samples'][0].update(OutputsLittleEndianBase64='AAAAAA==')),
        ('wrong calls', lambda d: d['Samples'][0].update(Calls=1)),
        ('negative elapsed', lambda d: d['Samples'][0].update(ElapsedTicks=-1)),
        ('negative GC counter', lambda d: d['Samples'][0].update(ManagedCollections=[-1, 0, 0])),
    ):
        tests.append((name, costs, mutate))
    for name, mutate in (
        ('wrong startup output', lambda d: d['Samples'][0].update(Actual=-1)),
        ('wrong child output', lambda d: d['Samples'][0].update(ExitCode=1)),
        ('wrong child image', lambda d: d['Samples'][0].update(ExeSHA256='0'*64)),
        ('missing startup sample', lambda d: d['Samples'].pop()),
        ('duplicate startup sample', lambda d: d['Samples'].__setitem__(1, copy.deepcopy(d['Samples'][0]))),
        ('negative startup latency', lambda d: d['Samples'][0].update(LoadTicks=-1)),
        ('negative first call', lambda d: d['Samples'][0].update(FirstCallTicks=-1)),
        ('negative child latency', lambda d: d['Samples'][0].update(ExeTicks=-1)),
    ):
        tests.append((name, startup, mutate))
    tests.extend([
        ('wrong dispatch before exports', 'check-Production.json.gz', lambda d: d['Observations'][0]['Before'].update(IsaAvailable=-1)),
        ('wrong checked output', 'check-Production.json.gz', lambda d: d['Observations'][0]['Outputs']['Outputs'][0].update(Actual=-1)),
        ('changed program object', 'build-Production.json.gz', lambda d: d['Builds'][0].update(ObjectSHA256='0'*64)),
        ('missing source', 'origin.json', lambda d: d['SourcesSHA256'].pop('src/Sharpest.Compiler/NativeCpuStartup.cs')),
        ('wrong scope', 'origin.json', lambda d: d.update(FullAcceptance=True)),
        ('wrong order', 'sampling/order.json', lambda d: d.reverse()),
    ])
    first = json.loads(gzip.decompress((root/costs).read_bytes()))
    tests.append(('duplicate process identity', 'sampling/costs-0-Previous.json.gz',
        lambda d: d.update(PID=first['PID'], ProcessStartUtc=first['ProcessStartUtc'])))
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
            raise ValueError('Accepted corruption: '+name)
        finally:
            path.write_bytes(original)
    for relative in ('sources/src/Sharpest.Compiler/NativeCpuStartup.cs', 'hosts/Production/Sharpest.Compiler.dll',
                     'native/Production/O2/append.dll', 'native/Production/O2/append.dll.obj'):
        path = root/relative
        original = path.read_bytes()
        path.write_bytes(original+b'changed')
        try:
            api['analyze'](root)
        except ValueError:
            print('Rejected:', relative)
        else:
            raise ValueError('Accepted changed file: '+relative)
        finally:
            path.write_bytes(original)
    api['analyze'](root)
print('Passed 32 corruption checks and restored archive replay.')
