"""Reject corrupted variable-fragment and backend evidence without relying on a seal."""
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
api=runpy.run_path(str(Path(__file__).with_name('analyze-varying-append.py')));baseline=api['analyze'](source)
for label,values,interval,family in (
    ('runtime',baseline['Runtime']['ProcessMediansNsPerCall'],baseline['Runtime']['Comparisons']['Current/Rust']['Cases'][0],27),
    ('backend',baseline['Backend']['ProcessMediansMs'],baseline['Backend']['Cases'][0],8)):
    other='Rust' if label=='runtime' else 'NoLate'
    logs=[math.log(a/b) for a,b in zip(values['Current'][0],values[other][0])]
    ordered=sorted(math.exp(sum(logs[i] for i in indices)/7) for indices in itertools.product(range(7),repeat=7))
    for key,rank in (('Lower',math.floor(.05/family*7**7)),('Upper',math.ceil((1-.05/family)*7**7)-1)):
        api['require'](math.isclose(interval[key],ordered[rank],rel_tol=1e-12),'ordered bootstrap endpoint')
    print('Verified 823543 ordered bootstrap resamples:',label,flush=True)
with tempfile.TemporaryDirectory(prefix='Sharpest varying append evidence ') as temporary:
    root=Path(temporary)/'archive';shutil.copytree(source,root)
    (root/'archive.json').unlink();(root/'analysis.json').unlink()
    tests=[]
    for family,folder in (('runtime','sampling'),('backend','backend-sampling')):
        for label,mutate in (
            ('scope',lambda d:d.update(FullAcceptance=True)),
            ('implementation',lambda d:d.update(Implementation='Rust')),
            ('host',lambda d:d.update(HostSHA256='0'*64)),
            ('compiler',lambda d:d.update(CompilerSHA256='0'*64)),
            ('passes',lambda d:d.update(RequestedPasses='default<O2>')),
            ('tiering',lambda d:d.update(TieredCompilation='1')),
            ('clock',lambda d:d.update(StopwatchFrequency=0)),
            ('runtime',lambda d:d.update(HostRuntime='wrong')),
            ('warmup',lambda d:d.update(WarmupsPerCase=0)),
            ('missing sample',lambda d:d['Rows'].pop()),
            ('duplicate sample',lambda d:d['Rows'].__setitem__(1,copy.deepcopy(d['Rows'][0]))),
            ('ticks',lambda d:d['Rows'][0].update(ElapsedTicks=-1)),
            ('GC',lambda d:d['Rows'][0].update(ManagedCollections=[-1,0,0])),
        ):tests.append((family+' '+label,f'{folder}/0-Current.json.gz',mutate))
    tests += [('timed output','sampling/0-Current.json.gz',lambda d:d['Rows'][0].update(OutputsLittleEndianBase64='AAAAAA==')),
              ('binary','sampling/0-Current.json.gz',lambda d:d.update(BinarySHA256='0'*64)),
              ('backend input','backend-sampling/0-Current.json.gz',lambda d:d['Rows'][0].update(InputSHA256='0'*64)),
              ('backend object','backend-sampling/0-Current.json.gz',lambda d:d['Rows'][0].update(ObjectSHA256='0'*64)),
              ('backend selection','backend-sampling/0-Current.json.gz',lambda d:d['Rows'][0].update(SelectedFunctions=-1)),
              ('backend bytes','backend-sampling/0-Current.json.gz',lambda d:d['Rows'][0].update(ObjectBytes=0)),
              ('check output','check-Current.json.gz',lambda d:d['Rows'][0].update(Actual=-1)),
              ('heap output','heap-Current.json.gz',lambda d:d['Rows'][0]['Observation'].update(Output=-1)),
              ('heap requests','heap-Current.json.gz',lambda d:d['Rows'][0]['Observation'].update(PeakLiveRequestedBytes=1)),
              ('build coverage','build-Current.json.gz',lambda d:d['Binaries'].pop('O0/render.dll')),
              ('source coverage','origin.json',lambda d:d['SourcesSHA256'].pop('benchmarks/varying-append/Kernels.sp')),
              ('runtime order','sampling/order.json',lambda d:d.reverse()),
              ('backend order','backend-sampling/order.json',lambda d:d.reverse())]
    count=0
    for label,relative,mutate in tests:
        path=root/relative;original=path.read_bytes();value=api['read'](path);mutate(value)
        raw=json.dumps(value).encode();path.write_bytes(gzip.compress(raw) if path.suffix=='.gz' else raw)
        try:api['analyze'](root)
        except (ValueError,KeyError,TypeError):print('Rejected:',label,flush=True)
        else:raise ValueError('accepted corrupted evidence: '+label)
        finally:path.write_bytes(original)
        count+=1
    for relative in ('native/Current/O2/render.dll','host/current/Sharpest.Compiler.dll','host/prior/Sharpest.Compiler.dll',
                     'backend-inputs/scalar-1.ll','backend/0-Current/scalar-1-0.obj','sources/benchmarks/varying-append/Kernels.sp'):
        path=root/relative;original=path.read_bytes();damaged=bytearray(original);damaged[0]^=1;path.write_bytes(damaged)
        try:api['analyze'](root)
        except (ValueError,KeyError,TypeError):print('Rejected:',relative,flush=True)
        else:raise ValueError('accepted damaged artifact: '+relative)
        finally:path.write_bytes(original)
        count+=1
    api['require'](api['analyze'](root)==baseline,'restored replay')
    print(f'Passed {count} corruption checks and restored runtime/backend evidence.',flush=True)
