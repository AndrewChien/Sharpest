"""Check that layout evidence rejects semantic corruption and replays exact bootstrap endpoints."""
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

parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
args=parser.parse_args();source=args.directory.resolve()
api=runpy.run_path(str(Path(__file__).with_name('analyze-code-layout.py')))
baseline=api['analyze'](source)
v=baseline['ProcessMediansNsPerCall']
logs=[math.log(a/b) for a,b in zip(v['Pad48'][0],v['Current'][0])]
ordered=sorted(math.exp(sum(logs[i] for i in indices)/7) for indices in itertools.product(range(7),repeat=7))
interval=baseline['Comparisons']['Pad48/Current']['Cases'][0];family=baseline['BonferroniFamilySize']
for field,rank in (('Lower',math.floor(.05/family*7**7)),('Upper',math.ceil((1-.05/family)*7**7)-1)):
    api['require'](math.isclose(interval[field],ordered[rank],rel_tol=1e-12),'ordered bootstrap endpoint')
print('Verified 823543 ordered bootstrap resamples.')
with tempfile.TemporaryDirectory(prefix='Sharpest code layout evidence ') as temporary:
    root=Path(temporary)/'archive';shutil.copytree(source,root)
    (root/'archive.json').unlink();(root/'analysis.json').unlink()
    tests=[];costs='sampling/0-Current.json.gz'
    for name,mutate in (
        ('worker scope',lambda d:d.update(FullAcceptance=True)),
        ('worker identity',lambda d:d.update(Implementation='Pad48')),
        ('host',lambda d:d.update(HostSHA256='0'*64)),
        ('binary',lambda d:d.update(BinarySHA256='0'*64)),
        ('tiering',lambda d:d.update(TieredCompilation='1')),
        ('runtime',lambda d:d.update(HostRuntime='wrong')),
        ('clock',lambda d:d.update(StopwatchFrequency=0)),
        ('warmup',lambda d:d.update(WarmupsPerCase=0)),
        ('dispatch',lambda d:d.update(Before=dict(IsaAvailable=-1,Favor=0),After=dict(IsaAvailable=-1,Favor=0))),
        ('missing sample',lambda d:d['Samples'].pop()),
        ('duplicate sample',lambda d:d['Samples'].__setitem__(1,copy.deepcopy(d['Samples'][0]))),
        ('output',lambda d:d['Samples'][0].update(OutputsLittleEndianBase64='AAAAAA==')),
        ('calls',lambda d:d['Samples'][0].update(Calls=1)),
        ('ticks',lambda d:d['Samples'][0].update(ElapsedTicks=-1)),
        ('GC counter',lambda d:d['Samples'][0].update(ManagedCollections=[-1,0,0])),
    ):tests.append((name,costs,mutate))
    tests += [('checked output','checks/Pad48.json.gz',lambda d:d['Outputs']['Outputs'][0].update(Actual=-1)),
              ('missing source','origin.json',lambda d:d['SourcesSHA256'].pop('benchmarks/code-layout/Program.cs')),
              ('wrong scope','origin.json',lambda d:d.update(CompilerChanged=True)),
              ('padding amount','origin.json',lambda d:d['Links'][0].update(Padding=32)),
              ('link entry','origin.json',lambda d:d['Links'][0]['Arguments'].remove('/entry:sharpest_dll_entry')),
              ('order','sampling/order.json',lambda d:d.reverse())]
    first=json.loads(gzip.decompress((root/'checks/Current.json.gz').read_bytes()))
    tests.append(('duplicate process','checks/Pad16.json.gz',lambda d:d.update(PID=first['PID'],ProcessStartUtc=first['ProcessStartUtc'])))
    count=0
    for name,relative,mutate in tests:
        path=root/relative;original=path.read_bytes();compressed=relative.endswith('.gz')
        data=json.loads(gzip.decompress(original) if compressed else original.decode('utf-8-sig'));mutate(data)
        raw=json.dumps(data).encode();path.write_bytes(gzip.compress(raw) if compressed else raw)
        try:api['analyze'](root)
        except (ValueError,KeyError,TypeError):print('Rejected:',name)
        else:raise ValueError('accepted corrupt evidence: '+name)
        finally:path.write_bytes(original)
        count+=1
    PE=runpy.run_path(str(root/'sources/eng/verify-stack-probes.py'))['PE']
    pad=PE(root/'native/Pad48/append.dll')
    for relative,at in (('objects/pad48.obj',60),('objects/append.obj',60),('objects/append.startup.obj',60),
                        ('native/Current/append.dll',0x400),('native/Pad48/append.dll',pad.offset(pad.export('append'))+8),
                        ('sources/benchmarks/code-layout/Program.cs',0)):
        path=root/relative;original=path.read_bytes();damaged=bytearray(original);damaged[at]^=1;path.write_bytes(damaged)
        try:api['analyze'](root)
        except (ValueError,KeyError,TypeError):print('Rejected:',relative)
        else:raise ValueError('accepted damaged artifact: '+relative)
        finally:path.write_bytes(original)
        count+=1
    api['require'](api['analyze'](root)==baseline,'restored replay')
    print(f'Passed {count} corruption checks and restored code layout replay.')
