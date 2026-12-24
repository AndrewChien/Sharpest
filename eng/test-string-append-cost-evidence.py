"""Check exact bootstrap ranks and reject rehashed, semantically corrupt append evidence."""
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

api = runpy.run_path(str(Path(__file__).with_name('analyze-string-append-costs.py')))


def check(source):
    api['analyze'](source)
    logs = [math.log(x) for x in (0.87, 0.93, 0.97, 1.01, 1.05, 1.12, 1.18)]
    direct = sorted(math.exp(sum(logs[i] for i in draw)/7) for draw in itertools.product(range(7), repeat=7))
    family = 33
    expected = dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
        BonferroniOneSided95Lower=direct[math.floor(0.05/family*len(direct))],
        BonferroniOneSided95Upper=direct[math.ceil((1-0.05/family)*len(direct))-1])
    api['require'](all(math.isclose(value, expected[k], rel_tol=1e-12) for k, value in api['bounds'](logs).items()), 'wrong bootstrap ranks')
    api['require'](all(v == 1 for v in api['bounds']([0]*7).values()), 'wrong equal-process interval')
    cases = ('wrong-output', 'duplicate-sample', 'missing-sample', 'zero-ticks', 'wrong-calls',
        'negative-allocation', 'wrong-warmup', 'wrong-host', 'wrong-native', 'tiering', 'runtime',
        'clock', 'duplicate-pid', 'overlap', 'wrong-order', 'wrong-memory-output', 'memory-workload',
        'memory-peak', 'wrong-heap-output', 'wrong-realloc', 'retained-block', 'wrong-scope', 'baseline-image',
        'saved-analysis', 'observer-profile')
    with tempfile.TemporaryDirectory(prefix='Sharpest.AppendCosts.') as temporary:
        target = Path(temporary)/'trial'
        shutil.copytree(source, target)
        for case in cases:
            relative = 'process-sampling/0-Sharpest.json.gz'
            if case.startswith('memory-') or case == 'wrong-memory-output': relative = 'memory/0-Sharpest.json.gz'
            elif case in ('wrong-heap-output', 'wrong-realloc', 'retained-block'): relative = 'heap/observations.json'
            elif case in ('wrong-scope', 'observer-profile'): relative = 'origin.json'
            elif case == 'saved-analysis': relative = 'analysis.json'
            elif case == 'wrong-order': relative = 'process-sampling/order.json'
            elif case == 'baseline-image': relative = 'baseline/native/sharpest.dll'
            path = target/relative
            original = path.read_bytes()
            if case == 'baseline-image':
                path.write_bytes(original+b'corrupt')
            else:
                compressed = path.suffix == '.gz'
                data = json.loads(gzip.decompress(original) if compressed else original.decode('utf-8-sig'))
                if case == 'wrong-output':
                    row = data['Samples'][0]
                    raw = bytearray(base64.b64decode(row['OutputsLittleEndianBase64']))
                    first, second = struct.unpack_from('<ii', raw)
                    struct.pack_into('<ii', raw, 0, first+1, second-1)
                    row['OutputsLittleEndianBase64'] = base64.b64encode(raw).decode()
                elif case == 'duplicate-sample': data['Samples'][1] = data['Samples'][0]
                elif case == 'missing-sample': data['Samples'].pop()
                elif case == 'zero-ticks': data['Samples'][0]['ElapsedTicks'] = 0
                elif case == 'wrong-calls': data['Samples'][0]['Calls'] += 1
                elif case == 'negative-allocation': data['Samples'][0]['ManagedAllocatedBytes'] = -1
                elif case == 'wrong-warmup': data['WarmupsPerCase'] -= 1
                elif case == 'wrong-host': data['HostSHA256'] = '0'*64
                elif case == 'wrong-native': data['BinarySHA256'] = '0'*64
                elif case == 'tiering': data['TieredPGO'] = '1'
                elif case == 'runtime': data['HostRuntime'] = '.NET other'
                elif case == 'clock': data['StopwatchFrequency'] += 1
                elif case == 'duplicate-pid':
                    other = json.loads(gzip.decompress((source/'process-sampling/0-Rust.json.gz').read_bytes()))
                    data['PID'] = other['PID']
                elif case == 'overlap': data['CompletedAt'] = '2099-01-01T00:00:00+00:00'
                elif case == 'wrong-order': data.reverse()
                elif case == 'wrong-memory-output': data['Observations']['Outputs'][0] += 1
                elif case == 'memory-workload': data['Observations']['Count'] -= 1
                elif case == 'memory-peak': data['Observations']['Snapshots'][-1]['PeakWorkingSet'] = 1
                elif case == 'wrong-heap-output': data[0]['Output'] += 1
                elif case == 'wrong-realloc': data[0]['Reallocations'] -= 1
                elif case == 'retained-block': data[0]['RemainingBlocks'] = 1
                elif case == 'wrong-scope': data['FullAcceptance'] = True
                elif case == 'observer-profile': data['ObserverLaunchProfile'] = 'unspecified'
                elif case == 'saved-analysis': data['RustExploratoryGatePassed'] = not data['RustExploratoryGatePassed']
                else: raise ValueError(case)
                payload = json.dumps(data).encode('utf-8')
                path.write_bytes(gzip.compress(payload) if compressed else payload)
            manifest_path = target/'archive.json'
            manifest_original = manifest_path.read_bytes() if manifest_path.exists() else None
            if manifest_original:
                manifest = json.loads(manifest_original)
                manifest['SHA256'][relative] = api['sha'](path)
                manifest_path.write_text(json.dumps(manifest), encoding='utf-8')
            try:
                api['analyze'](target)
            except (ValueError, KeyError, TypeError):
                pass
            else:
                raise ValueError('accepted corrupt evidence: '+case)
            finally:
                path.write_bytes(original)
                if manifest_original: manifest_path.write_bytes(manifest_original)
    return dict(Rejected=len(cases), Cases=cases, ExactOrderedResamplesVerified=len(direct))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    print(json.dumps(check(parser.parse_args().directory.resolve()), indent=2))
