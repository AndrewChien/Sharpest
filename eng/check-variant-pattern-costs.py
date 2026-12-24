"""Validate the weighted exact bootstrap and reject corrupted raw measurements."""
import argparse
import gzip
import itertools
import json
import math
from pathlib import Path
import runpy
import shutil
import statistics
import tempfile


def check(batch, eng=None):
    eng = eng or Path(__file__).resolve().parent
    analysis = runpy.run_path(str(eng/'analyze-variant-pattern-costs.py'))
    analyze, bounds = analysis['analyze'], analysis['exact_bounds']
    original = analyze(batch, eng)
    assert original == json.loads((batch/'analysis.json').read_text(encoding='utf-8-sig'))
    logs = [math.log(x) for x in [0.87, 0.93, 0.97, 1.01, 1.05, 1.12, 1.18]]
    # Independently enumerate all ordered draws, without composition weights.
    direct = sorted(math.exp(sum(logs[i] for i in draw)/7) for draw in itertools.product(range(7), repeat=7))
    expected = dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
        BonferroniOneSided95Lower=direct[math.floor(0.05/9*len(direct))],
        BonferroniOneSided95Upper=direct[math.ceil((1-0.05/9)*len(direct))-1])
    assert all(math.isclose(value, expected[field], rel_tol=1e-12) for field, value in bounds(logs, 9).items())
    assert all(value == 1 for value in bounds([0]*7, 9).values())
    mutations = ['timed-output', 'missing-case', 'duplicate-case', 'call-count', 'native-hash', 'host-tiering',
                 'primary-baseline', 'zero-duration', 'heap-count', 'heap-bytes', 'heap-trace-identity',
                 'memory-output', 'memory-stages', 'memory-peak', 'overlapping-processes']
    rejected = []
    with tempfile.TemporaryDirectory(prefix='sharpest-pattern-cost-check-') as temporary:
        candidate = Path(temporary)/'batch'
        shutil.copytree(batch, candidate)
        for mutation in mutations:
            relative = 'heap/Sharpest.json.gz' if mutation.startswith('heap-') else (
                'memory/0-Sharpest.json.gz' if mutation.startswith('memory-') else 'process-sampling/0-Sharpest.json.gz')
            path = candidate/relative
            path.write_bytes((batch/relative).read_bytes())
            data = json.loads(gzip.decompress(path.read_bytes()))
            if mutation == 'timed-output':
                import base64
                raw = bytearray(base64.b64decode(data['Samples'][0]['OutputsLittleEndianBase64']))
                raw[0] ^= 1
                data['Samples'][0]['OutputsLittleEndianBase64'] = base64.b64encode(raw).decode()
            elif mutation == 'missing-case': data['Samples'].pop()
            elif mutation == 'duplicate-case': data['Samples'].append(data['Samples'][0])
            elif mutation == 'call-count': data['Samples'][0]['Calls'] += 1
            elif mutation == 'native-hash': data['BinarySHA256'] = '0'*64
            elif mutation == 'host-tiering': data['TieredCompilation'] = '1'
            elif mutation == 'primary-baseline': data['PrimaryBaseline'] = '.NET'
            elif mutation == 'zero-duration': data['Samples'][0]['ElapsedTicks'] = 0
            elif mutation == 'heap-count': data['Observations']['Rows'][0]['Allocations'] += 1
            elif mutation == 'heap-bytes': data['Observations']['Rows'][0]['PeakLiveRequestedBytes'] += 1
            elif mutation == 'heap-trace-identity':
                row = next(row for row in data['Observations']['Rows'] if row['Events'])
                row['Events'][0]['Id'] += 1
            elif mutation == 'memory-output': data['Observations']['Outputs'][0] += 1
            elif mutation == 'memory-stages': data['Observations']['Snapshots'].pop()
            elif mutation == 'memory-peak': data['Observations']['Snapshots'][0]['PeakWorkingSet'] = 0
            else: data['CompletedAt'] = '2099-01-01T00:00:00+00:00'
            path.write_bytes(gzip.compress(json.dumps(data).encode()))
            try:
                analyze(candidate, eng)
            except (AssertionError, ValueError, IndexError, KeyError):
                rejected.append(mutation)
            else:
                raise AssertionError(f'corruption accepted: {mutation}')
            path.write_bytes((batch/relative).read_bytes())
    assert analyze(batch, eng) == original
    return dict(ExactOrderedResamplesVerified=len(direct), RejectedMutations=len(rejected),
                Checks=rejected, OriginalEvidenceUnmodified=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', action='store_true')
    args = parser.parse_args()
    result = check(args.directory.resolve())
    text = json.dumps(result, indent=2)
    if args.save:
        with (args.directory/'checks.json').open('x', encoding='utf-8') as output:
            output.write(text+'\n')
    print(text)
