"""Corrupt one field at a time and require the string timing verifier to reject it."""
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

api = runpy.run_path(str(Path(__file__).with_name('analyze-string-costs.py')))
analyze, require = api['analyze'], api['require']


def check(root):
    analyze(root)
    logs = [math.log(x) for x in (0.87, 0.93, 0.97, 1.01, 1.05, 1.12, 1.18)]
    direct = sorted(math.exp(sum(logs[i] for i in draw)/7) for draw in itertools.product(range(7), repeat=7))
    expected = dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
                    BonferroniOneSided95Lower=direct[math.floor(0.05/38*len(direct))],
                    BonferroniOneSided95Upper=direct[math.ceil((1-0.05/38)*len(direct))-1])
    require(all(math.isclose(value, expected[key], rel_tol=1e-12) for key, value in api['bounds'](logs).items()), 'wrong weighted bootstrap')
    require(all(value == 1 for value in api['bounds']([0]*7).values()), 'wrong equal-process bounds')
    cases = ('wrong-output', 'duplicate-sample', 'zero-ticks', 'wrong-calls', 'negative-allocation', 'missing-sample',
             'wrong-host', 'wrong-native', 'tiering', 'overlapping-times', 'wrong-boundary', 'duplicate-boundary',
             'missing-comparison', 'wrong-order', 'wrong-compiler', 'wrong-settings')
    with tempfile.TemporaryDirectory(prefix='Sharpest.StringEvidence.') as temp:
        target = Path(temp)/'trial'
        target.mkdir()
        sources = [root/'origin.json', root/'host/Host.dll', root/'process-sampling/order.json']
        sources += [p for p in (root/'compilers').iterdir() if p.is_file()]+list((root/'native').glob('*.dll'))
        sources += list((root/'process-sampling').glob('*.json.gz'))+list((root/'boundaries').glob('*.json.gz'))
        for source in sources:
            destination = target/source.relative_to(root)
            destination.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, destination)
        for case in cases:
            relative = 'process-sampling/0-Sharpest.json.gz'
            if case in ('wrong-boundary', 'duplicate-boundary', 'missing-comparison'):
                relative = 'boundaries/Sharpest.json.gz'
            elif case == 'wrong-order':
                relative = 'process-sampling/order.json'
            elif case in ('wrong-compiler', 'wrong-settings'):
                relative = 'origin.json'
            path = target/relative
            original = path.read_bytes()
            compressed = path.suffix == '.gz'
            data = json.loads(gzip.decompress(original) if compressed else original.decode('utf-8-sig'))
            if case == 'wrong-output':
                sample = data['Samples'][0]
                raw = bytearray(base64.b64decode(sample['OutputsLittleEndianBase64']))
                first, second = struct.unpack_from('<ii', raw)
                struct.pack_into('<ii', raw, 0, first+1, second-1)
                sample['OutputsLittleEndianBase64'] = base64.b64encode(raw).decode()
            elif case == 'duplicate-sample':
                data['Samples'][1] = data['Samples'][0]
            elif case == 'zero-ticks':
                data['Samples'][0]['ElapsedTicks'] = 0
            elif case == 'wrong-calls':
                data['Samples'][0]['Calls'] += 1
            elif case == 'negative-allocation':
                data['Samples'][0]['ManagedAllocatedBytes'] = -1
            elif case == 'missing-sample':
                data['Samples'].pop()
            elif case == 'wrong-host':
                data['HostSHA256'] = '0'*64
            elif case == 'wrong-native':
                data['BinarySHA256'] = '0'*64
            elif case == 'tiering':
                data['TieredCompilation'] = '1'
            elif case == 'overlapping-times':
                data['RecordedAt'] = '2020-01-01T00:00:00+00:00'
            elif case == 'wrong-boundary':
                data['Observations']['Rows'][0]['Actual'] += 1
            elif case == 'duplicate-boundary':
                data['Observations']['Rows'][1] = data['Observations']['Rows'][0]
            elif case == 'missing-comparison':
                data['Observations']['Comparisons'].pop()
            elif case == 'wrong-order':
                data.reverse()
            elif case == 'wrong-compiler':
                data['PreviousCompilerSHA256'] = '0'*64
            elif case == 'wrong-settings':
                data['Settings']['CPU'] = 'native'
            payload = json.dumps(data).encode()
            path.write_bytes(gzip.compress(payload) if compressed else payload)
            rejected = False
            try:
                analyze(target)
            except (ValueError, KeyError, TypeError):
                rejected = True
            finally:
                path.write_bytes(original)
            require(rejected, 'accepted corrupt evidence: '+case)
    return dict(Rejected=len(cases), Cases=cases, ExactOrderedResamplesVerified=len(direct))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    args = parser.parse_args()
    print(json.dumps(check(args.directory.resolve()), indent=2))
