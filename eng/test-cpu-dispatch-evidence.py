"""Exercise semantic rejection even after the archive seal is deliberately removed."""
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

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('directory', type=Path)
args = parser.parse_args()
source = args.directory.resolve()
api = runpy.run_path(str(Path(__file__).with_name('analyze-cpu-dispatch.py')))
baseline = api['analyze'](source)
# Independently enumerate every ordered resample for one interval under the 132-comparison correction.
values = baseline['ProcessMediansNsPerCall']
logs = [math.log(a/b) for a, b in zip(values['Initialized'][0], values['Rust'][0])]
ordered = sorted(math.exp(sum(logs[i] for i in indices)/7) for indices in itertools.product(range(7), repeat=7))
interval = baseline['Comparisons']['Initialized/Rust']['Cases'][0]
family = baseline['BonferroniFamilySize']
for field, rank in (('Lower', math.floor(.05/family*7**7)), ('Upper', math.ceil((1-.05/family)*7**7)-1)):
    api['require'](math.isclose(interval[field], ordered[rank], rel_tol=1e-12), 'ordered bootstrap enumeration: '+field)
print('Verified all 823543 ordered bootstrap resamples for both corrected interval endpoints.')
with tempfile.TemporaryDirectory(prefix='Sharpest dispatch evidence ') as temporary:
    root = Path(temporary)/'archive'
    shutil.copytree(source, root)
    (root/'archive.json').unlink()
    tests = []

    def change(name, relative, mutate):
        tests.append((name, relative, mutate))

    for name, mutate in (
        ('primary baseline', lambda d: d.update(PrimaryBaseline='DotNet')),
        ('missing output', lambda d: d['Samples'].pop()),
        ('duplicate output batch', lambda d: d['Samples'].__setitem__(1, copy.deepcopy(d['Samples'][0]))),
        ('wrong output', lambda d: d['Samples'][0].update(OutputsLittleEndianBase64='AAAAAA==')),
        ('zero duration', lambda d: d['Samples'][0].update(ElapsedTicks=0)),
        ('wrong calls', lambda d: d['Samples'][0].update(Calls=1)),
        ('wrong timing host', lambda d: d.update(TimingHostSHA256='0'*64)),
        ('wrong binary', lambda d: d.update(BinarySHA256='0'*64)),
        ('wrong dispatch before', lambda d: d['Before'].update(IsaAvailable=5)),
        ('wrong dispatch final', lambda d: d['Final'].update(Favor=0)),
        ('missing CPU result', lambda d: d.update(InitReturn=None)),
        ('invalid CPU result', lambda d: d.update(InitReturn=1)),
        ('invalid detected feature mask', lambda d: d['After'].update(IsaEnabled=0)),
        ('wrong warmups', lambda d: d.update(WarmupsPerCase=0)),
        ('wrong tiering', lambda d: d.update(TieredCompilation='1')),
        ('wrong clock', lambda d: d.update(StopwatchFrequency=0)),
        ('negative allocation', lambda d: d['Samples'][0].update(ManagedAllocatedBytes=-1)),
        ('wrong runtime', lambda d: d.update(HostRuntime='unknown')),
    ):
        change(name, 'process-sampling/0-Initialized.json.gz', mutate)
    change('default silently initialized', 'checks/strings-Default.json.gz', lambda d: d.update(InitReturn=0))
    change('wrong checked string', 'checks/strings-Initialized.json.gz', lambda d: d['Observation']['Outputs'][0].update(Actual=-1))
    change('wrong guard hash', 'checks/O0-Initialized.json.gz', lambda d: d['Observation']['Rows'][0].update(SHA256='0'*64))
    change('missing guard case', 'checks/O2-Initialized.json.gz', lambda d: d['Observation']['Rows'].pop())
    change('wrong null protocol', 'checks/O0-Default.json.gz', lambda d: d['Observation'].update(NullZeroLengthCalls=0))
    change('production claim', 'origin.json', lambda d: d.update(ProductionInitializationChanged=True))
    change('missing source coverage', 'origin.json', lambda d: d['SourcesSHA256'].pop('benchmarks/cpu-dispatch/Program.cs'))
    change('wrong parent', 'origin.json', lambda d: d.update(InputManifestSHA256='0'*64))
    change('wrong order', 'process-sampling/order.json', lambda d: d.reverse())
    first = json.loads(gzip.decompress((root/'process-sampling/0-Frozen.json.gz').read_bytes()))
    change('duplicate process identity', 'process-sampling/0-Initialized.json.gz', lambda d: d.update(PID=first['PID'], RecordedAt=first['RecordedAt']))
    change('overlapping workers', 'process-sampling/0-Initialized.json.gz',
           lambda d: d.update(RecordedAt=first['RecordedAt'], CompletedAt=first['CompletedAt']))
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
    path = root/'native/diagnostic.dll'
    original = path.read_bytes()
    data = bytearray(original)
    pe = runpy.run_path(str(root/'sources/eng/verify-stack-probes.py'))['PE'](path)
    data[pe.offset(pe.export('isa_available'))] = 5
    path.write_bytes(data)
    try:
        api['analyze'](root)
    except ValueError:
        print('Rejected: actual PE dispatch default')
    else:
        raise ValueError('Accepted corrupted PE dispatch')
    finally:
        path.write_bytes(original)
    for relative in ('sources/benchmarks/cpu-dispatch/Program.cs', 'timing-host/Host.dll', 'host/DispatchProbe.dll', 'baseline/sharpest.obj'):
        path = root/relative
        original = path.read_bytes()
        path.write_bytes(original+b'changed')
        try:
            api['analyze'](root)
        except ValueError:
            print('Rejected:', relative)
        else:
            raise ValueError('Accepted changed input: '+relative)
        finally:
            path.write_bytes(original)
    api['analyze'](root)
print('Passed 34 semantic corruption checks and restored archive replay.')
