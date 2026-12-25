"""Replay dynamic-borrow evidence, check exact statistics and reject corrupted records."""
import argparse
import base64
import gzip
import itertools
import json
import math
import os
from pathlib import Path
import runpy
import shutil
import statistics
import struct
import tempfile


def verify(root, eng=None):
    eng = eng or Path(__file__).resolve().parent
    api = runpy.run_path(str(eng / 'analyze-multi-source-borrow-costs.py'))
    require, read, sha = api['require'], api['read'], api['sha']
    origin = read(root / 'provenance.json')
    expected = {p.relative_to(root).as_posix() for directory in ('sources', 'host', 'native')
                for p in (root / directory).rglob('*') if p.is_file()}
    fingerprints = api['fingerprints'](origin)
    require(set(fingerprints) == expected, 'incomplete provenance coverage')
    result = api['analyze'](root)
    require(result == read(root / 'analysis.json'), 'saved analysis differs from raw records')
    proof = read(root / 'verification/compiler-parent.json')
    parent = (root / proof['ParentGateDirectory']).resolve()
    require(sha(parent / 'result.json') == proof['ParentGateResultSHA256'] and
            sha(parent / 'tested-inputs.json') == proof['ParentTestedInputsSHA256'], 'wrong parent regression')
    gate = read(parent / 'result.json')
    require(gate['GatePassed'] is True and gate['Counters']['passed'] == gate['Counters']['total'] == '6128' and
            gate['Counters']['failed'] == gate['Counters']['notExecuted'] == '0' and gate['NativeExamples'] == 26,
            'parent regression not passed')
    parent_inputs = {r['Input']: r['SHA256'] for r in read(parent / 'tested-inputs.json')}
    matched = {relative.removeprefix('sources/'): digest for relative, digest in fingerprints.items()
               if relative.startswith('sources/') and relative.removeprefix('sources/') in parent_inputs}
    required = {key for key in parent_inputs if key in ('Directory.Build.props', 'global.json') or
                key.startswith('src/') and key.endswith(('.cs', '.csproj'))}
    current = {key.removeprefix('sources/') for key in fingerprints if
               key.startswith('sources/src/') and key.endswith(('.cs', '.csproj'))}
    require(set(matched) == required and matched == proof['MatchedInputs'] and
            current == required - {'Directory.Build.props', 'global.json'} and
            all(parent_inputs[k] == v for k, v in matched.items()) and
            proof['FreshFullCompilerRegression'] is False,
            'compiler/configuration inputs differ from tested parent')
    result['ParentRegression'] = dict(PassedTests=6128, NativeExamples=26, MatchedInputs=len(matched), FreshRun=False)
    return result


def check(root, eng=None):
    eng = eng or Path(__file__).resolve().parent
    original = verify(root, eng)
    bounds = runpy.run_path(str(root / 'sources/eng/analyze-variant-pattern-costs.py'))['exact_bounds']
    logs = [math.log(v) for v in (.87, .93, .97, 1.01, 1.05, 1.12, 1.18)]
    direct = sorted(math.exp(sum(logs[i] for i in draw) / 7) for draw in itertools.product(range(7), repeat=7))
    expected = dict(GeometricMeanPairedProcessRatio=math.exp(statistics.mean(logs)),
                    BonferroniOneSided95Lower=direct[math.floor(.05 / 9 * len(direct))],
                    BonferroniOneSided95Upper=direct[math.ceil((1 - .05 / 9) * len(direct)) - 1])
    if not all(math.isclose(v, expected[k], rel_tol=1e-12) for k, v in bounds(logs, 9).items()):
        raise ValueError('weighted bootstrap differs from independent ordered enumeration')
    rejected = []
    with tempfile.TemporaryDirectory(prefix='sharpest dynamic borrow evidence ') as temporary:
        candidate = Path(temporary) / 'batch'
        shutil.copytree(root, candidate)
        proof_path = candidate / 'verification/compiler-parent.json'
        proof = json.loads(proof_path.read_text(encoding='utf-8'))
        parent = (root / proof['ParentGateDirectory']).resolve()
        copied_parent = Path(temporary) / 'parent-verification'
        copied_parent.mkdir()
        for name in ('result.json', 'tested-inputs.json'):
            shutil.copyfile(parent / name, copied_parent / name)
        proof['ParentGateDirectory'] = '../parent-verification'
        proof_path.write_text(json.dumps(proof), encoding='utf-8')

        def reject(label, relative, change, compressed=True):
            path = candidate / relative
            old = path.read_bytes()
            data = json.loads(gzip.decompress(old) if compressed else old.decode('utf-8-sig'))
            change(data)
            raw = json.dumps(data).encode('utf-8')
            path.write_bytes(gzip.compress(raw) if compressed else raw)
            try:
                verify(candidate, eng)
            except (ValueError, KeyError, TypeError):
                rejected.append(label)
            else:
                raise ValueError('corruption accepted: ' + label)
            finally:
                path.write_bytes(old)

        timing = 'process-sampling/0-Sharpest.json.gz'
        def output_error(data):
            sample = next(row for row in data['Samples'] if row['Calls'] >= 2)
            raw = bytearray(base64.b64decode(sample['OutputsLittleEndianBase64']))
            a, b = struct.unpack_from('<ii', raw)
            struct.pack_into('<ii', raw, 0, a + 1, b - 1)
            sample['OutputsLittleEndianBase64'] = base64.b64encode(raw).decode()
        reject('equal-sum wrong outputs', timing, output_error)
        reject('missing sample', timing, lambda d: d['Samples'].pop())
        reject('duplicate sample', timing, lambda d: d['Samples'].append(d['Samples'][0]))
        reject('wrong calls', timing, lambda d: d['Samples'][0].update(Calls=d['Samples'][0]['Calls'] + 1))
        reject('wrong seed', timing, lambda d: d['Samples'][0].update(Seed=0))
        reject('zero ticks', timing, lambda d: d['Samples'][0].update(ElapsedTicks=0))
        reject('zero frequency', timing, lambda d: d.update(StopwatchFrequency=0))
        reject('wrong runtime', timing, lambda d: d.update(HostRuntime='.NET 1.0'))
        reject('wrong tiering', timing, lambda d: d.update(TieredCompilation='1'))
        reject('wrong PGO', timing, lambda d: d.update(TieredPGO='1'))
        reject('wrong DLL', timing, lambda d: d.update(BinarySHA256='0' * 64))
        reject('wrong host', timing, lambda d: d.update(HostSHA256='0' * 64))
        reject('wrong baseline', timing, lambda d: d.update(PrimaryBaseline='.NET'))
        other = json.loads(gzip.decompress((candidate / 'process-sampling/0-Rust.json.gz').read_bytes()))
        reject('reused PID', timing, lambda d: d.update(PID=other['PID']))
        reject('overlapping processes', timing, lambda d: d.update(CompletedAt='2099-01-01T00:00:00+00:00'))
        reject('wrong heap output', 'heap/Sharpest.json.gz', lambda d: d['Rows'][0]['Heap'].update(Output=0))
        reject('wrong heap count', 'heap/Sharpest.json.gz', lambda d: d['Rows'][0]['Heap'].update(Allocations=d['Rows'][0]['Heap']['Allocations'] + 1))
        reject('wrong heap peak', 'heap/Sharpest.json.gz', lambda d: d['Rows'][0]['Heap'].update(PeakLiveRequestedBytes=d['Rows'][0]['Heap']['PeakLiveRequestedBytes'] + 1))
        reject('wrong C# output', 'check/dev-Sharpest.json.gz', lambda d: d['Rows'][0].update(CSharpActual=0))
        reject('missing boundary', 'check/dev-Sharpest.json.gz', lambda d: d['Rows'].pop())
        reject('wrong memory output', 'memory/0-Sharpest.json.gz', lambda d: d['Observations'].update(Actual=0))
        reject('missing memory stage', 'memory/0-Sharpest.json.gz', lambda d: d['Observations']['Snapshots'].pop())
        reject('wrong peak commit', 'memory/0-Sharpest.json.gz', lambda d: d['Observations']['Snapshots'][0].update(PeakPrivateCommit=0))
        reject('dropped provenance', 'provenance.json', lambda d: d['SHA256'].clear(), False)
        reject('wrong saved statistic', 'analysis.json', lambda d: d['GeometricMean'].update(GeometricMeanPairedProcessRatio=0.1), False)
        reject('wrong parent fingerprint', 'verification/compiler-parent.json', lambda d: d.update(ParentGateResultSHA256='0' * 64), False)
        reject('incomplete compiler proof', 'verification/compiler-parent.json', lambda d: d['MatchedInputs'].pop('src/Sharpest.Compiler/Frontend.cs'), False)
        def duplicate_path(data):
            key = next(iter(data['SHA256']))
            alternate = key.replace('\\', '/') if '\\' in key else key.replace('/', '\\')
            data['SHA256'][alternate] = data['SHA256'][key]
        reject('duplicate normalized path', 'provenance.json', duplicate_path, False)
        for relative in ('sources/src/Sharpest.Compiler/Frontend.cs', 'native/release/sharpest.dll'):
            path = candidate / relative
            old = path.read_bytes()
            path.write_bytes(old + b'corruption')
            try:
                verify(candidate, eng)
            except ValueError:
                rejected.append('changed bytes: ' + relative)
            else:
                raise ValueError('changed fingerprint accepted: ' + relative)
            finally:
                path.write_bytes(old)
        # Positive GC metadata must survive analysis, rather than being filtered out.
        path = candidate / timing
        old = path.read_bytes()
        data = json.loads(gzip.decompress(old))
        data['Samples'][0]['ManagedAllocatedBytes'] += 128
        data['Samples'][0]['ManagedCollections'][1] += 1
        path.write_bytes(gzip.compress(json.dumps(data).encode()))
        api = runpy.run_path(str(eng / 'analyze-multi-source-borrow-costs.py'))
        positive = api['analyze'](candidate)
        if positive['ManagedAllocatedBytesDuringTimedCalls'] != original['ManagedAllocatedBytesDuringTimedCalls'] + 128 or \
           positive['ManagedCollectionsDuringTimedCalls'][1] != original['ManagedCollectionsDuringTimedCalls'][1] + 1:
            raise ValueError('positive GC samples lost')
        path.write_bytes(old)
    if verify(root, eng) != original:
        raise ValueError('original evidence changed')
    return dict(ExactOrderedResamplesVerified=len(direct), RejectedMutations=len(rejected), Checks=rejected,
                PositiveManagedGCRecordRetained=True, OriginalEvidenceUnmodified=True)


def write_parent_proof(root, parent):
    api = runpy.run_path(str(Path(__file__).resolve().parent / 'analyze-multi-source-borrow-costs.py'))
    origin = api['read'](root / 'provenance.json')
    inputs = {row['Input']: row['SHA256'] for row in api['read'](parent / 'tested-inputs.json')}
    matched = {key.removeprefix('sources/'): value for key, value in api['fingerprints'](origin).items()
               if key.startswith('sources/') and key.removeprefix('sources/') in inputs}
    proof = dict(ParentGateDirectory=Path(os.path.relpath(parent, root)).as_posix(),
                 ParentCommit=origin['ParentCommit'], ParentGateResultSHA256=api['sha'](parent / 'result.json'),
                 ParentTestedInputsSHA256=api['sha'](parent / 'tested-inputs.json'), MatchedInputs=matched,
                 FreshFullCompilerRegression=False)
    (root / 'verification').mkdir(exist_ok=True)
    with (root / 'verification/compiler-parent.json').open('x', encoding='utf-8') as file:
        json.dump(proof, file, indent=2)
        file.write('\n')


def verify_archive(root):
    manifest = root / 'archive.json'
    if not manifest.exists():
        return
    api = runpy.run_path(str(Path(__file__).resolve().parent / 'analyze-multi-source-borrow-costs.py'))
    hashes = api['read'](manifest)['SHA256']
    expected = {path.relative_to(root).as_posix() for path in root.rglob('*')
                if path.is_file() and path != manifest}
    api['require'](set(hashes) == expected and all(api['sha'](root / key) == value for key, value in hashes.items()),
                   'final archive coverage/fingerprint mismatch')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--save', action='store_true')
    parser.add_argument('--parent-gate', type=Path, help='Create a new unchanged-compiler proof before checking.')
    args = parser.parse_args()
    verify_archive(args.directory.resolve())
    if args.parent_gate:
        write_parent_proof(args.directory.resolve(), args.parent_gate.resolve())
    result = check(args.directory.resolve())
    if args.save:
        with (args.directory / 'checks.json').open('x', encoding='utf-8') as file:
            json.dump(result, file, indent=2)
            file.write('\n')
    print(json.dumps(result, indent=2))
