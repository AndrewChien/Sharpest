"""Reject corrupted length, timing, heap and native-process memory evidence without its seal."""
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
api=runpy.run_path(str(Path(__file__).with_name('analyze-append-lengths.py')));baseline=api['analyze'](source)
values=baseline['ProcessMediansNsPerCall'];logs=[math.log(a/b) for a,b in zip(values['Current'][0],values['Rust'][0])]
ordered=sorted(math.exp(sum(logs[i] for i in indices)/7) for indices in itertools.product(range(7),repeat=7))
interval=baseline['Comparisons']['Current/Rust']['Cases'][0];family=baseline['BonferroniFamilySize']
for key,rank in (('Lower',math.floor(.05/family*7**7)),('Upper',math.ceil((1-.05/family)*7**7)-1)):
    api['require'](math.isclose(interval[key],ordered[rank],rel_tol=1e-12),'ordered bootstrap endpoint')
print('Verified 823543 ordered bootstrap resamples.')
with tempfile.TemporaryDirectory(prefix='Sharpest append lengths evidence ') as temporary:
    root=Path(temporary)/'archive';shutil.copytree(source,root)
    (root/'archive.json').unlink();(root/'analysis.json').unlink()
    tests=[]
    for label,mutate in (
        ('worker scope',lambda d:d.update(FullAcceptance=True)),
        ('worker identity',lambda d:d.update(Implementation='Previous')),
        ('host',lambda d:d.update(HostSHA256='0'*64)),
        ('compiler',lambda d:d.update(CompilerSHA256='0'*64)),
        ('binary',lambda d:d.update(BinarySHA256='0'*64)),
        ('tiering',lambda d:d.update(TieredCompilation='1')),
        ('runtime',lambda d:d.update(HostRuntime='wrong')),
        ('clock',lambda d:d.update(StopwatchFrequency=0)),
        ('warmup',lambda d:d.update(WarmupsPerCase=0)),
        ('missing sample',lambda d:d['Rows'].pop()),
        ('duplicate sample',lambda d:d['Rows'].__setitem__(1,copy.deepcopy(d['Rows'][0]))),
        ('output',lambda d:d['Rows'][0].update(OutputsLittleEndianBase64='AAAAAA==')),
        ('calls',lambda d:d['Rows'][0].update(Calls=1)),
        ('ticks',lambda d:d['Rows'][0].update(ElapsedTicks=-1)),
        ('GC counter',lambda d:d['Rows'][0].update(ManagedCollections=[-1,0,0])),
    ):tests.append((label,'timing/0-Current.json.gz',mutate))
    tests += [('correctness output','build/Current-check.json.gz',lambda d:d['Rows'][0].update(Actual=-1)),
              ('heap requests','heap/Current.json.gz',lambda d:d['Rows'][0]['Observation'].update(PeakLiveRequestedBytes=1)),
              ('heap coverage','heap/Current.json.gz',lambda d:d['Rows'].pop()),
              ('memory exit','memory/0-Current.json.gz',lambda d:d['Rows'][1].update(ExitCode=-1)),
              ('memory identity','memory/0-Current.json.gz',lambda d:d['Rows'][1].update(PID=d['Rows'][0]['PID'],ProcessStartUtc=d['Rows'][0]['ProcessStartUtc'])),
              ('memory coverage','memory/0-Current.json.gz',lambda d:d['Rows'].pop()),
              ('memory counter','memory/0-Current.json.gz',lambda d:d['Rows'][0]['Samples'][0].update(PrivateBytes=-1)),
              ('memory timestamp','memory/0-Current.json.gz',lambda d:d['Rows'][0]['Samples'][0].update(TicksSinceLaunch=-1)),
              ('memory binary','memory/0-Current.json.gz',lambda d:d['Rows'][0].update(BinarySHA256='0'*64)),
              ('memory API','memory/0-Current.json.gz',lambda d:d.update(MemoryApi='wrong')),
              ('scope','origin.json',lambda d:d.update(CompilerChanged=True)),
              ('source coverage','origin.json',lambda d:d['SourcesSHA256'].pop('benchmarks/append-lengths/Kernels.sp')),
              ('order','timing/order.json',lambda d:d.reverse())]
    count=0
    for label,relative,mutate in tests:
        path=root/relative;original=path.read_bytes();compressed=relative.endswith('.gz')
        value=json.loads(gzip.decompress(original) if compressed else original.decode('utf-8-sig'));mutate(value)
        raw=json.dumps(value).encode();path.write_bytes(gzip.compress(raw) if compressed else raw)
        try:api['analyze'](root)
        except (ValueError,KeyError,TypeError):print('Rejected:',label)
        else:raise ValueError('accepted corrupted evidence: '+label)
        finally:path.write_bytes(original)
        count+=1
    for relative in ('native/Current/O2/length.dll','native/Current/length17.exe','hosts/Previous/Sharpest.Compiler.dll',
                     'sources/benchmarks/append-lengths/Kernels.sp'):
        path=root/relative;original=path.read_bytes();damaged=bytearray(original);damaged[0]^=1;path.write_bytes(damaged)
        try:api['analyze'](root)
        except (ValueError,KeyError,TypeError):print('Rejected:',relative)
        else:raise ValueError('accepted damaged artifact: '+relative)
        finally:path.write_bytes(original)
        count+=1
    api['require'](api['analyze'](root)==baseline,'restored replay')
    print(f'Passed {count} corruption checks and restored length/memory replay.')
