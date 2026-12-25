"""Replay conditional-view cost evidence and reject corrupted records."""
import argparse
import base64
import gzip
import itertools
import json
import math
from pathlib import Path
import runpy
import shutil
import statistics
import struct
import tempfile

API = runpy.run_path(str(Path(__file__).with_name('analyze-conditional-view-costs.py')))


def verify(root, parent=None):
    result = API['analyze'](root, parent)
    API['require'](result == API['read'](root / 'analysis.json'), 'saved analysis differs')
    return result


def check(root):
    original = verify(root)
    parent = (root / API['read'](root / 'provenance.json')['PrimaryArchive']).resolve()
    bounds = runpy.run_path(str(root / 'sources/eng/analyze-variant-pattern-costs.py'))['exact_bounds']
    logs = [math.log(v) for v in (.87, .93, .97, 1.01, 1.05, 1.12, 1.18)]
    ordered = sorted(math.exp(sum(logs[i] for i in draw) / 7) for draw in itertools.product(range(7), repeat=7))
    expected = dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
        BonferroniOneSided95Lower=ordered[math.floor(.05 / 19 * len(ordered))],
        BonferroniOneSided95Upper=ordered[math.ceil((1 - .05 / 19) * len(ordered)) - 1])
    if not all(math.isclose(v, expected[k], rel_tol=1e-12) for k, v in bounds(logs, 19).items()):
        raise ValueError('weighted bootstrap differs from independent ordered enumeration')
    rejected = []
    with tempfile.TemporaryDirectory(prefix='sharpest conditional view evidence ') as temporary:
        candidate = Path(temporary) / 'batch'
        shutil.copytree(root, candidate)

        def reject(label, relative, change):
            path = candidate / relative
            old = path.read_bytes()
            compressed = relative.endswith('.gz')
            data = json.loads(gzip.decompress(old) if compressed else old.decode('utf-8-sig'))
            change(data)
            raw = json.dumps(data).encode('utf-8')
            path.write_bytes(gzip.compress(raw) if compressed else raw)
            try:
                verify(candidate, parent)
            except (ValueError, KeyError, TypeError):
                rejected.append(label)
            else:
                raise ValueError('corruption accepted: ' + label)
            finally:
                path.write_bytes(old)

        timing = 'process-sampling/0-Sharpest.json.gz'
        def wrong_outputs(data):
            sample = data['Samples'][0]
            raw = bytearray(base64.b64decode(sample['OutputsLittleEndianBase64']))
            a, b = struct.unpack_from('<ii', raw)
            struct.pack_into('<ii', raw, 0, a + 1, b - 1)
            sample['OutputsLittleEndianBase64'] = base64.b64encode(raw).decode()
        reject('equal-sum wrong outputs', timing, wrong_outputs)
        reject('missing sample', timing, lambda d: d['Samples'].pop())
        reject('duplicate sample', timing, lambda d: d['Samples'].append(d['Samples'][0]))
        reject('wrong selector', timing, lambda d: d['Samples'][0].update(Selector=1))
        reject('wrong seed', timing, lambda d: d['Samples'][0].update(Seed=-1))
        reject('wrong call count', timing, lambda d: d['Samples'][0].update(Calls=3))
        reject('invalid ticks', timing, lambda d: d['Samples'][0].update(ElapsedTicks=0))
        reject('invalid clock', timing, lambda d: d.update(StopwatchFrequency=0))
        reject('wrong warmups', timing, lambda d: d.update(WarmupsPerCase=0))
        reject('wrong runtime', timing, lambda d: d.update(HostRuntime='.NET 1.0'))
        reject('changed runtime policy', timing, lambda d: d['RuntimeOverrides'].update(DOTNET_TieredCompilation='1'))
        reject('wrong host', timing, lambda d: d.update(HostSHA256='0' * 64))
        reject('wrong binary', timing, lambda d: d.update(BinarySHA256='0' * 64))
        reject('overlapping processes', timing, lambda d: d.update(CompletedAt='2099-01-01T00:00:00+00:00'))
        reject('changed process order', 'process-sampling/order.json', lambda d: d.reverse())
        reject('wrong C# output', 'check/dev-Sharpest.json.gz', lambda d: d['Rows'][0].update(CSharpActual=0))
        reject('missing boundary', 'check/dev-Sharpest.json.gz', lambda d: d['Rows'].pop())
        reject('wrong heap output', 'heap/Sharpest.json.gz', lambda d: d['Rows'][0]['Heap'].update(Output=0))
        reject('wrong heap count', 'heap/Sharpest.json.gz', lambda d: d['Rows'][0]['Heap'].update(Allocations=1))
        reject('wrong heap peak', 'heap/Sharpest.json.gz', lambda d: d['Rows'][0]['Heap'].update(PeakLiveRequestedBytes=1))
        reject('wrong memory output', 'memory/nested-0-Sharpest.json.gz', lambda d: d['Observations'].update(Actual=-1))
        reject('missing memory stage', 'memory/read-0-Sharpest.json.gz', lambda d: d['Observations']['Snapshots'].pop())
        reject('impossible memory peak', 'memory/read-0-Sharpest.json.gz', lambda d: d['Observations']['Snapshots'][0].update(PeakPrivateCommit=0))
        reject('dropped provenance', 'provenance.json', lambda d: d['SHA256'].clear())
        reject('changed parent', 'provenance.json', lambda d: d.update(ParentArchiveSHA256='0' * 64))
        reject('wrong saved statistic', 'analysis.json', lambda d: d['GeometricMean'].update(GeometricMeanPairedProcessRatio=.1))
        for relative in ('sources/benchmarks/conditional-views/host/Program.cs', 'native/release/sharpest.dll'):
            path = candidate / relative
            old = path.read_bytes()
            path.write_bytes(old + b'corruption')
            try:
                verify(candidate, parent)
            except ValueError:
                rejected.append('changed bytes: ' + relative)
            else:
                raise ValueError('changed bytes accepted: ' + relative)
            finally:
                path.write_bytes(old)
        path = candidate / timing
        old = path.read_bytes()
        data = json.loads(gzip.decompress(old))
        data['Samples'][0]['ManagedAllocatedBytes'] += 128
        data['Samples'][0]['ManagedCollections'][1] += 1
        path.write_bytes(gzip.compress(json.dumps(data).encode()))
        positive = API['analyze'](candidate, parent)
        if positive['ManagedAllocatedBytesDuringTimedCalls'] != original['ManagedAllocatedBytesDuringTimedCalls'] + 128 or \
           positive['ManagedCollectionsDuringTimedCalls'][1] != original['ManagedCollectionsDuringTimedCalls'][1] + 1:
            raise ValueError('positive managed GC record lost')
        path.write_bytes(old)
    if verify(root) != original: raise ValueError('original evidence changed')
    return dict(ExactOrderedResamplesVerified=len(ordered), RejectedMutations=len(rejected), Checks=rejected,
                PositiveManagedGCRecordRetained=True, OriginalEvidenceUnmodified=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', action='store_true')
    parser.add_argument('--replay-only', action='store_true')
    args = parser.parse_args()
    result = verify(args.directory) if args.replay_only else check(args.directory)
    if args.save:
        with (args.directory / 'checks.json').open('x', encoding='utf-8') as file:
            json.dump(result, file, indent=2)
    print(json.dumps(result, indent=2))
