"""Reject damaged storage-reuse evidence, including semantically wrong rehashed files."""
import argparse
import base64
import gzip
import json
from pathlib import Path
import runpy
import shutil
import struct
import tempfile


def check(directory):
    analyzer=runpy.run_path(str(Path(__file__).with_name('analyze-storage-reuse.py')))
    analyze,read,sha=analyzer['analyze'],analyzer['read'],analyzer['sha']
    result=analyze(directory)
    if result!=read(directory/'analysis.json'):
        raise ValueError('saved analysis differs from independent recomputation')
    cases=('wrong-output','missing-batch','duplicate-pid','wrong-clock','wrong-runtime','zero-duration',
           'missing-boundary','wrong-order','lost-gc','failed-test','changed-input','candidate-import')
    for case in cases:
        with tempfile.TemporaryDirectory(prefix='sharpest-storage-check-') as temporary:
            root=Path(temporary)/'copy'
            shutil.copytree(directory,root)
            origin=read(root/'provenance.json')
            origin['ParentArchive']=str((directory/origin['ParentArchive']).resolve())

            def update(name,mutate):
                path=root/name
                if name.endswith('.gz'):
                    data=json.loads(gzip.decompress(path.read_bytes())); mutate(data)
                    path.write_bytes(gzip.compress(json.dumps(data).encode()))
                elif name.endswith('.json'):
                    data=read(path); mutate(data); path.write_text(json.dumps(data),encoding='utf-8')
                else:
                    path.write_bytes(mutate(path.read_bytes()))
                origin['SHA256'][name]=sha(path)

            sample='process-sampling/0-Sharpest.json.gz'
            if case=='wrong-output':
                def wrong(data):
                    row=next(r for r in data['Samples'] if r['Calls']>1)
                    raw=bytearray(base64.b64decode(row['OutputsLittleEndianBase64']))
                    a,b=struct.unpack_from('<ii',raw)
                    struct.pack_into('<ii',raw,0,a+1,b-1)
                    row['OutputsLittleEndianBase64']=base64.b64encode(raw).decode()
                update(sample,wrong)
            elif case=='missing-batch': update(sample,lambda d:d['Samples'].pop())
            elif case=='duplicate-pid':
                pid=json.loads(gzip.decompress((root/sample).read_bytes()))['PID']
                update('process-sampling/0-Rust.json.gz',lambda d:d.update(PID=pid))
            elif case=='wrong-clock': update(sample,lambda d:d.update(StopwatchFrequency=0))
            elif case=='wrong-runtime': update(sample,lambda d:d.update(TieredCompilation='1'))
            elif case=='zero-duration': update(sample,lambda d:d['Samples'][0].update(ElapsedTicks=0))
            elif case=='missing-boundary': update('check/release-Sharpest.json.gz',lambda d:d['Rows'].pop())
            elif case=='wrong-order': update('process-sampling/order.json',lambda d:d.reverse())
            elif case=='lost-gc':
                for i in range(7):
                    def no_gc(data):
                        for row in data['Samples']: row.update(ManagedAllocatedBytes=0,ManagedCollections=[0,0,0])
                    update(f'process-sampling/{i}-DotNetJIT.json.gz',no_gc)
            elif case=='failed-test': update('verification/full-release.trx',lambda b:b.replace(b'outcome="Passed"',b'outcome="Failed"',1))
            elif case=='changed-input': update('sources/src/Sharpest.Compiler/NativeLlvm.StorageReuse.cs',lambda b:b+b'\n// changed\n')
            elif case=='candidate-import':
                def imports(binary):
                    binary=bytearray(binary); optional=struct.unpack_from('<I',binary,0x3c)[0]+24
                    struct.pack_into('<II',binary,optional+120,4096,20)
                    return binary
                update('native/release/sharpest.dll',imports)
            (root/'provenance.json').write_text(json.dumps(origin),encoding='utf-8')
            try:
                analyze(root)
            except (ValueError,KeyError,IndexError,struct.error):
                continue
            raise RuntimeError('damaged evidence accepted: '+case)
    return dict(RejectedCases=list(cases),FullAcceptance=False,CheckedTimedOutputs=result['CheckedTimedOutputs'])


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path)
    args=parser.parse_args()
    print(json.dumps(check(args.directory.resolve()),indent=2))
