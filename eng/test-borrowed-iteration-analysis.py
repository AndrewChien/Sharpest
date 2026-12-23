"""Exercise the recorded-output verifier with corrupted evidence, including equal-sum errors."""
import base64,copy,gzip,json,runpy,shutil,struct,tempfile
from pathlib import Path

root=Path(__file__).resolve().parents[1]
batch=root/'benchmarks/results/2026-12-24-borrowed-iteration-costs-win-x64'
analyze=runpy.run_path(str(root/'eng/analyze-borrowed-iteration.py'))['analyze']
result=analyze(batch)
assert result==json.loads((batch/'process-sampling/analysis.json').read_text(encoding='utf-8'))
assert result['IndependentProcesses']==21 and result['CheckedTimedOutputs']==5244120
rows={(r['Export'],r['Count']):r for r in result['Results']}
assert rows['integers',257]['SharpestOverRust']['BonferroniOneSided95Lower']>1
assert rows['integers',65536]['SharpestOverRust']['BonferroniOneSided95Lower']>1
assert rows['nodes',257]['SharpestOverRust']['BonferroniOneSided95Lower']<1<rows['nodes',257]['SharpestOverRust']['BonferroniOneSided95Upper']

with tempfile.TemporaryDirectory(prefix='sharpest-borrowed-analysis-') as temporary:
    target=Path(temporary)
    for relative in ['native/sharpest.dll','native/rust.dll','before/sharpest.dll']:
        output=target/relative;output.parent.mkdir(parents=True,exist_ok=True)
        shutil.copy2(batch/relative,output)
    shutil.copytree(batch/'process-sampling',target/'process-sampling')
    path=target/'process-sampling/0-Sharpest.json.gz'
    original=path.read_bytes();record=json.loads(gzip.decompress(original))
    def rejected(label,change):
        altered=copy.deepcopy(record);change(altered)
        path.write_bytes(gzip.compress(json.dumps(altered).encode('utf-8')))
        try:
            analyze(target)
        except AssertionError:
            pass
        else:
            raise AssertionError('corruption accepted: '+label)
        finally:
            path.write_bytes(original)
    def equal_sum_errors(d):
        sample=d['Samples'][0]
        raw=bytearray(base64.b64decode(sample['OutputsLittleEndianBase64']))
        first,second=struct.unpack_from('<ii',raw)
        struct.pack_into('<ii',raw,0,first+1,second-1)
        sample['OutputsLittleEndianBase64']=base64.b64encode(raw).decode('ascii')
    rejected('equal-sum output errors',equal_sum_errors)
    rejected('wrong binary identity',lambda d:d.update(BinarySHA256='0'*64))
    rejected('wrong implementation',lambda d:d.update(Implementation='Rust'))
    rejected('wrong process index',lambda d:d.update(ProcessIndex=1))
    rejected('wrong sample count',lambda d:d.update(SamplesPerCase=14))
    rejected('wrong warmup count',lambda d:d.update(Warmups=0))
    rejected('zero elapsed time',lambda d:d['Samples'][0].update(ElapsedTicks=0))
    rejected('wrong batch size',lambda d:d['Samples'][0].update(Calls=1))
    rejected('wrong seed',lambda d:d['Samples'][0].update(Seed=0))
    rejected('missing sample',lambda d:d['Samples'].pop())
    rejected('duplicate sample',lambda d:d['Samples'].append(copy.deepcopy(d['Samples'][0])))
    order=target/'process-sampling/order.json'
    original_order=order.read_bytes();changed=json.loads(original_order.decode('utf-8-sig'))
    changed[0],changed[1]=changed[1],changed[0]
    order.write_text(json.dumps(changed),encoding='utf-8')
    try:
        analyze(target)
    except AssertionError:
        pass
    else:
        raise AssertionError('corruption accepted: process order')
print(json.dumps({'VerifiedTimedOutputs':5244120,'RejectedCorruptions':12,'PrimaryBaseline':'Rust','FullAcceptance':False}))
