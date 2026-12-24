"""Verify the saved graph batch and reject corrupt measurements and provenance."""
import base64
import copy
import gzip
import json
from pathlib import Path
import runpy
import shutil
import struct
import tempfile

repo = Path(__file__).resolve().parents[1]
api = runpy.run_path(str(repo / 'eng/analyze-shared-graph.py'))
batch = repo / 'benchmarks/results/2026-12-24-shared-graph-win-x64-timing'
result = api['analyze'](batch)
api['verify_saved'](batch, result)
if result['IndependentProcesses'] != 14 or result['CheckedTimedOutputs'] != 174888:
    raise AssertionError('Unexpected frozen batch coverage')
rejected = 0

with tempfile.TemporaryDirectory(prefix='sharpest graph evidence ') as directory:
    root = Path(directory) / 'timing'
    shutil.copytree(batch, root)
    provenance_path = root / 'process-sampling/provenance.json'
    provenance = api['read_json'](provenance_path)
    original_baseline = (batch / provenance['BaselineDirectory']).resolve()
    shutil.copytree(original_baseline, Path(directory) / 'baseline')
    provenance['BaselineDirectory'] = '../baseline'
    provenance_path.write_text(json.dumps(provenance), encoding='utf-8')
    api['verify_saved'](root, api['analyze'](root))
    path = root / 'process-sampling/0-sharpest.json.gz'
    original = path.read_bytes()
    record = json.loads(gzip.decompress(original))

    def reject_file(label, target, payload, saved=False):
        global rejected
        prior = target.read_bytes()
        try:
            target.write_bytes(payload)
            actual = api['analyze'](root)
            if saved:
                api['verify_saved'](root, actual)
        except ValueError:
            rejected += 1
        else:
            raise AssertionError('Corruption accepted: ' + label)
        finally:
            target.write_bytes(prior)

    def reject_record(label, change):
        altered = copy.deepcopy(record)
        change(altered)
        reject_file(label, path, gzip.compress(json.dumps(altered).encode('utf-8')))

    def equal_sum_errors(altered):
        sample = next(item for item in altered['Samples'] if item['Count'] == 257)
        raw = bytearray(base64.b64decode(sample['OutputsLittleEndianBase64']))
        first, second = struct.unpack_from('<ii', raw)
        struct.pack_into('<ii', raw, 0, first + 1, second - 1)
        sample['OutputsLittleEndianBase64'] = base64.b64encode(raw).decode('ascii')

    reject_record('equal-sum output errors', equal_sum_errors)
    reject_record('wrong DLL hash', lambda d: d.update(BinarySHA256='0' * 64))
    reject_record('wrong implementation', lambda d: d.update(Implementation='rust'))
    reject_record('wrong process index', lambda d: d.update(ProcessIndex=1))
    reject_record('wrong sample count', lambda d: d.update(SamplesPerCase=11))
    reject_record('wrong warmup count', lambda d: d.update(WarmupsPerCase=0))
    reject_record('wrong architecture', lambda d: d.update(HostArchitecture='X86'))
    reject_record('mixed runtime', lambda d: d.update(HostRuntime='.NET 1.0'))
    reject_record('zero clock frequency', lambda d: d.update(StopwatchFrequency=0))
    reject_record('zero elapsed time', lambda d: d['Samples'][0].update(ElapsedTicks=0))
    reject_record('wrong batch size', lambda d: d['Samples'][0].update(Calls=0))
    reject_record('wrong seed', lambda d: d['Samples'][0].update(Seed=0))
    reject_record('missing sample', lambda d: d['Samples'].pop())
    reject_record('duplicate sample', lambda d: d['Samples'].append(copy.deepcopy(d['Samples'][0])))
    reject_record('reused PID', lambda d: d.update(PID=json.loads(gzip.decompress(
        (root / 'process-sampling/0-rust.json.gz').read_bytes()))['PID']))
    reject_record('incorrect timestamp order', lambda d: d.update(RecordedAt='2099-01-01T00:00:00+00:00'))
    order = root / 'process-sampling/order.json'
    changed = api['read_json'](order)
    changed[0], changed[1] = changed[1], changed[0]
    reject_file('wrong order', order, json.dumps(changed).encode('utf-8'))
    reject_file('modified sampler', root / 'process-sampling/Measure.cs', b'// changed sampler')
    reject_file('modified DLL', Path(directory) / 'baseline/native/sharpest.dll', b'changed DLL')
    altered = copy.deepcopy(provenance)
    altered['BaselineSummarySHA256'] = '0' * 64
    reject_file('modified baseline summary hash', provenance_path, json.dumps(altered).encode('utf-8'))
    summary_path = root / 'process-sampling/analysis.json'
    summary = api['read_json'](summary_path)
    summary['Results'][0]['PairedGeometricMeanSharpestOverRust'] = 0.1
    reject_file('modified statistical result', summary_path, json.dumps(summary).encode('utf-8'), saved=True)

    full_verify = runpy.run_path(str(repo / 'eng/verify-shared-graph.py'))['verify']
    full_verify(root)
    baseline = Path(directory) / 'baseline'

    def reject_baseline(label, relative, change):
        global rejected
        target = baseline / relative
        manifest = baseline / 'summary.json'
        originals = {path: path.read_bytes() for path in (target, manifest, provenance_path)}
        try:
            altered = api['read_json'](target)
            change(altered)
            target.write_text(json.dumps(altered), encoding='utf-8')
            summary = api['read_json'](manifest)
            summary['SHA256'][relative] = api['sha'](target)
            if relative == 'heap-observations.json':
                summary['HeapObservations'] = altered
            manifest.write_text(json.dumps(summary), encoding='utf-8')
            updated = copy.deepcopy(provenance)
            updated['BaselineSummarySHA256'] = api['sha'](manifest)
            provenance_path.write_text(json.dumps(updated), encoding='utf-8')
            full_verify(root)
        except ValueError:
            rejected += 1
        else:
            raise AssertionError('Corruption accepted: ' + label)
        finally:
            for path, payload in originals.items():
                path.write_bytes(payload)

    reject_baseline('wrong correctness output with consistent hashes', 'outputs.json',
                    lambda rows: rows[0].update(Actual=rows[0]['Actual'] + 1))
    reject_baseline('duplicate correctness case with consistent hashes', 'outputs.json',
                    lambda rows: rows.append(copy.deepcopy(rows[0])))
    reject_baseline('wrong live-heap count with consistent hashes', 'heap-observations.json',
                    lambda rows: rows[0].update(RemainingBlocks=1))
    reject_baseline('wrong allocation histogram with consistent hashes', 'heap-observations.json',
                    lambda rows: rows[0].update(AllocationHistogram={'12582912/0': 2}))

print(json.dumps({'PrimaryBaseline': 'Rust', 'FullAcceptance': False,
                  'VerifiedTimedOutputs': result['CheckedTimedOutputs'], 'RejectedCorruptions': rejected}))
