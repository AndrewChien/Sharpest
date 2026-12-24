"""Reject corrupt bounded-copy evidence after removing its seal and cached statistics."""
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
parser.add_argument('--analyzer',type=Path,default=Path(__file__).with_name('analyze-bounded-copy.py'))
args=parser.parse_args();source=args.directory.resolve()
api=runpy.run_path(str(args.analyzer));baseline=api['analyze'](source)
for suite in ('fixed','dynamic'):
    values=baseline['Suites'][suite]['ProcessMediansNsPerCall']
    logs=[math.log(a/b) for a,b in zip(values['Candidate'][0],values['Rust'][0])]
    ordered=sorted(math.exp(sum(logs[i] for i in indices)/7) for indices in itertools.product(range(7),repeat=7))
    interval=baseline['Suites'][suite]['Comparisons']['Candidate/Rust']['Cases'][0];family=baseline['BonferroniFamilySize']
    for key,rank in (('Lower',math.floor(.05/family*7**7)),('Upper',math.ceil((1-.05/family)*7**7)-1)):
        api['require'](math.isclose(interval[key],ordered[rank],rel_tol=1e-12),'ordered bootstrap endpoint')
    print('Verified 823543 ordered bootstrap resamples:',suite)
with tempfile.TemporaryDirectory(prefix='Sharpest bounded copy evidence ') as temporary:
    root=Path(temporary)/'archive';shutil.copytree(source,root)
    (root/'archive.json').unlink();(root/'analysis.json').unlink()
    tests=[]
    for suite,field in (('fixed','Samples'),('dynamic','Rows')):
        for label,mutate in (
            ('scope',lambda d:d.update(FullAcceptance=True)),
            ('implementation',lambda d:d.update(Implementation='Current')),
            ('host',lambda d:d.update(HostSHA256='0'*64)),
            ('compiler',lambda d:d.update(CompilerSHA256='0'*64)),
            ('binary',lambda d:d.update(BinarySHA256='0'*64)),
            ('tiering',lambda d:d.update(TieredCompilation='1')),
            ('clock',lambda d:d.update(StopwatchFrequency=0)),
            ('runtime',lambda d:d.update(HostRuntime='wrong')),
            ('warmup',lambda d:d.update(WarmupsPerCase=0)),
            ('missing sample',lambda d,f=field:d[f].pop()),
            ('duplicate sample',lambda d,f=field:d[f].__setitem__(1,copy.deepcopy(d[f][0]))),
            ('output',lambda d,f=field:d[f][0].update(OutputsLittleEndianBase64='AAAAAA==')),
            ('ticks',lambda d,f=field:d[f][0].update(ElapsedTicks=-1)),
            ('GC counter',lambda d,f=field:d[f][0].update(ManagedCollections=[-1,0,0])),
        ):tests.append((suite+' '+label,f'{suite}/sampling/0-Candidate.json.gz',mutate))
    tests += [('guard output','fixed/check.json.gz',lambda d:d['Observations'][0]['Buffers']['Rows'][0].update(SHA256='0'*64)),
              ('fixed output','fixed/check.json.gz',lambda d:d['Observations'][0]['Strings']['Outputs'][0].update(Actual=-1)),
              ('dynamic output','dynamic/check.json.gz',lambda d:d['Rows'][0].update(Actual=-1)),
              ('heap output','dynamic/heap.json.gz',lambda d:d['Rows'][0]['Observation'].update(Output=-1)),
              ('heap requests','dynamic/heap.json.gz',lambda d:d['Rows'][0]['Observation'].update(PeakLiveRequestedBytes=1)),
              ('build coverage','dynamic/build.json.gz',lambda d:d['Binaries'].pop('O0/length.dll')),
              ('source coverage','origin.json',lambda d:d['SourcesSHA256'].pop('benchmarks/append-lengths/Kernels.sp')),
              ('fixed order','fixed/sampling/order.json',lambda d:d.reverse()),
              ('dynamic order','dynamic/sampling/order.json',lambda d:d.reverse())]
    count=0
    for label,relative,mutate in tests:
        path=root/relative;original=path.read_bytes();value=api['read'](path);mutate(value)
        raw=json.dumps(value).encode();path.write_bytes(gzip.compress(raw) if path.suffix=='.gz' else raw)
        try:api['analyze'](root)
        except (ValueError,KeyError,TypeError):print('Rejected:',label)
        else:raise ValueError('accepted corrupted evidence: '+label)
        finally:path.write_bytes(original)
        count+=1
    for relative in ('fixed/native/Candidate/O2/append.dll','dynamic/native/Candidate/O2/length.dll',
                     'fixed/native/Current/append.dll','dynamic/native/Previous/O2/length.dll',
                     'fixed/timing-host/Host.dll','sources/src/Sharpest.Compiler/LlvmEmitter.Text.cs'):
        path=root/relative;original=path.read_bytes();damaged=bytearray(original);damaged[0]^=1;path.write_bytes(damaged)
        try:api['analyze'](root)
        except (ValueError,KeyError,TypeError):print('Rejected:',relative)
        else:raise ValueError('accepted damaged artifact: '+relative)
        finally:path.write_bytes(original)
        count+=1
    api['require'](api['analyze'](root)==baseline,'restored replay')
    print(f'Passed {count} corruption checks and restored both suites.')
