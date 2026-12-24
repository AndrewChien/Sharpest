"""Reject malformed short-copy evidence after removing its seal and cached result."""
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
api=runpy.run_path(str(Path(__file__).with_name('analyze-small-copy.py')))
baseline=api['analyze'](source)
v=baseline['ProcessMediansNsPerCall'];logs=[math.log(a/b) for a,b in zip(v['Candidate'][0],v['Rust'][0])]
ordered=sorted(math.exp(sum(logs[i] for i in indices)/7) for indices in itertools.product(range(7),repeat=7))
interval=baseline['Comparisons']['Candidate/Rust']['Cases'][0];family=baseline['BonferroniFamilySize']
for field,rank in (('Lower',math.floor(.05/family*7**7)),('Upper',math.ceil((1-.05/family)*7**7)-1)):
    api['require'](math.isclose(interval[field],ordered[rank],rel_tol=1e-12),'ordered bootstrap endpoint')
print('Verified 823543 ordered bootstrap resamples.')
with tempfile.TemporaryDirectory(prefix='Sharpest small copy evidence ') as temporary:
    root=Path(temporary)/'archive';shutil.copytree(source,root)
    (root/'archive.json').unlink();(root/'analysis.json').unlink()
    tests=[];costs='sampling/0-Candidate.json.gz'
    for name,mutate in (
        ('worker scope',lambda d:d.update(FullAcceptance=True)),
        ('worker identity',lambda d:d.update(Implementation='Current')),
        ('host',lambda d:d.update(HostSHA256='0'*64)),
        ('compiler',lambda d:d.update(CompilerSHA256='0'*64)),
        ('binary',lambda d:d.update(BinarySHA256='0'*64)),
        ('tiering',lambda d:d.update(TieredCompilation='1')),
        ('runtime',lambda d:d.update(HostRuntime='wrong')),
        ('clock',lambda d:d.update(StopwatchFrequency=0)),
        ('warmup',lambda d:d.update(WarmupsPerCase=0)),
        ('missing sample',lambda d:d['Samples'].pop()),
        ('duplicate sample',lambda d:d['Samples'].__setitem__(1,copy.deepcopy(d['Samples'][0]))),
        ('output',lambda d:d['Samples'][0].update(OutputsLittleEndianBase64='AAAAAA==')),
        ('calls',lambda d:d['Samples'][0].update(Calls=1)),
        ('ticks',lambda d:d['Samples'][0].update(ElapsedTicks=-1)),
        ('GC counter',lambda d:d['Samples'][0].update(ManagedCollections=[-1,0,0])),
    ):tests.append((name,costs,mutate))
    tests += [('string output','check.json.gz',lambda d:d['Observations'][0]['Strings']['Outputs'][0].update(Actual=-1)),
              ('buffer output','check.json.gz',lambda d:d['Observations'][0]['Buffers']['Rows'][0].update(SHA256='0'*64)),
              ('guard coverage','check.json.gz',lambda d:d['Observations'][0]['Buffers']['Rows'].pop()),
              ('guard protocol','check.json.gz',lambda d:d['Observations'][0]['Buffers'].update(NullZeroLengthCalls=0)),
              ('build object','build.json.gz',lambda d:d['Builds'][0].update(ObjectSHA256='0'*64)),
              ('missing source','origin.json',lambda d:d['SourcesSHA256'].pop('benchmarks/memory-primitives/SmallCopyProbe.cs')),
              ('wrong scope','origin.json',lambda d:d.update(CompilerChanged=False)),
              ('order','sampling/order.json',lambda d:d.reverse())]
    first=json.loads(gzip.decompress((root/'build.json.gz').read_bytes()))
    tests.append(('duplicate process','check.json.gz',lambda d:d.update(PID=first['PID'],ProcessStartUtc=first['ProcessStartUtc'])))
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
    for relative in ('native/Candidate/O2/append.dll','native/Candidate/O2/guard.dll','host/Sharpest.Compiler.dll',
                     'sources/src/Sharpest.Compiler/LlvmEmitter.Text.cs'):
        path=root/relative;original=path.read_bytes();damaged=bytearray(original);damaged[0]^=1;path.write_bytes(damaged)
        try:api['analyze'](root)
        except (ValueError,KeyError,TypeError):print('Rejected:',relative)
        else:raise ValueError('accepted damaged artifact: '+relative)
        finally:path.write_bytes(original)
        count+=1
    api['require'](api['analyze'](root)==baseline,'restored replay')
    print(f'Passed {count} corruption checks and restored short-copy replay.')
