"""Freeze a prospective precision calibration plan; restore pinned pilot evidence first.

This module never compiles or runs a native program. It preserves the old failed
intervals and prepares exact prospective inputs, not new performance evidence.
"""
import argparse
from fractions import Fraction
import itertools
import json
import math
from pathlib import Path
import statistics
import struct

import late_read_cse_control_diagnose as D

need, read, digest = D.need, D.read, D.digest
SOURCES = ['late_read_cse_precision_plan.py', 'test_late_read_cse_precision_plan.py',
    'late_read_cse_control_diagnose.py', 'sequence_length_range_blocks_diagnose.py',
    'late_read_cse_control_audit.py', 'sequence_length_range_blocks_audit.py', 'sequence_length_range_audit.py',
    'test_late_read_cse_control_audit.py']
PILOT_PIN = 'e0aa57c6f7e7051811a955d78a896ecceb3025e80c8fc48f513964dc834a64a3'
AUDITOR_PIN = 'b6520d8e52d3d1307073675157dd6645a0f2d22a2ea57e16266beb9bf9b0a44b'
COMMIT = 'bd4ab4c895ceb9e9e2c43ac1c6d20fdf6458a31c'


def policy():
    return dict(kind='late-read-cse-prospective-precision-calibration', revision=1,
        pilot_manifest_sha256=PILOT_PIN, pilot_protocol_commit=COMMIT, auditor_manifest_sha256=AUDITOR_PIN,
        implementations=['parent', 'candidate', 'rust'], processes_per_implementation=7,
        stages=6, samples=12, blocks=6, cases=60, warmups=2, check_calls=128,
        target_pilot_minimum_block_ms=2, maximum_output_bytes=64*1024*1024,
        multiplier_selection='Smallest power of two whose linear pilot minimum-block extrapolation reaches 2 ms, common to all sixty tasks and all three implementations. Selection uses only the committed pilot; never adapt after new calibration starts.',
        schedule='Preserve every original task, oracle, seven load indices, case shuffle, six-block immediate mirrors, role/position and adjacency balance. Same-implementation six-role groups remain separate; no cross-implementation speed ratios.',
        statistic='Preserve seven-process exact multinomial bootstrap, all twelve families and 732 endpoints per implementation; each tail 1/29280. The nominal tail allocation is not a finite-sample coverage or power guarantee.',
        criterion='Every original-format positive block >=0.05 ms and logical window >=1 ms, every case and aggregate A/A interval in [1/1.03,1.03], all actual outputs/modules/settings/restoration valid; every implementation must pass. No endpoint or phase exclusions.',
        execution='Future runner must commit this protocol, then freeze a derived host and scaled input bundle, complete independent parser/budget models and all original normal/guarded preflight controls before one formal batch. Before that batch run seven fresh guarded checks and one wrong expectation per implementation. No native runner is implemented by this planning module.',
        stopping='Exactly one formal seven-process group per implementation in the original interleaved implementation order; no statistical early stopping, extension, replacement or retry to pass. Execution/validation errors retain the incomplete batch and stop; a complete failed calibration also stops without candidate timing.',
        candidate_separation='A completed passing calibration establishes feasibility only for its own data. Any later candidate comparison requires a separately committed protocol and fresh complete checks, A/A, Rust primary and parent-protection gates; never reuse calibration samples as candidate observations.',
        costs='Pilot-derived linear work estimates are planning scenarios only, not runtime predictions, deadlines, confidence intervals or evidence of reduced noise. Larger host output storage changes carrier cache/memory footprint; preserve and disclose it.',
        scope='No target execution, new timing, power guarantee, production change, candidate adoption, old qualification transfer, whole-language, process-memory, GC or compilation-speed acceptance.')


def compositions():
    values = []
    for indices in itertools.combinations_with_replacement(range(7), 7):
        counts = tuple(indices.count(i) for i in range(7))
        weight = math.factorial(7)//math.prod(math.factorial(n) for n in counts)
        values.append((counts, weight))
    need(len(values) == 1716 and sum(w for _, w in values) == 7**7, 'Exact seven-process multinomial population')
    return values


def boundary(logs, weights):
    need(len(logs) == 7 and all(type(v) in [int, float] and math.isfinite(v) for v in logs), 'Seven finite original process logs')
    distribution = sorted((math.exp(sum(c*v for c, v in zip(counts, logs))/7), counts, w) for counts, w in weights)
    total = 7**7
    lower_rank = total//29280
    upper_rank = ((29280-1)*total+29280-1)//29280-1
    limits = []
    for rank in [lower_rank, upper_rank]:
        mass = 0
        for value, counts, weight in distribution:
            if mass+weight > rank:
                limits.append(dict(ratio=value, zero_based_rank=rank, representative_counts=list(counts),
                    representative_weight=weight, mass_before_representative=mass,
                    mass_through_representative=mass+weight))
                break
            mass += weight
    return dict(ratio=math.exp(statistics.mean(logs)), lower=limits[0], upper=limits[1],
        process_log_range=max(logs)-min(logs))


def choose_multiplier(minimum_ticks, frequency):
    need(type(minimum_ticks) is type(frequency) is int and minimum_ticks > 0 and frequency > 0,
        'Positive integer pilot minimum ticks and actual frequency')
    multiplier = 1
    while minimum_ticks*multiplier*1000 < 2*frequency:
        multiplier *= 2
    return multiplier


def scaled_cases(cases, multiplier):
    need(type(multiplier) is int and multiplier >= 1 and multiplier & (multiplier-1) == 0 and
        len(cases) == 60 and len({c['name'] for c in cases}) == 60, 'One power-of-two factor and all sixty tasks')
    output = []
    for case in cases:
        need(type(case['calls']) is int and case['calls'] >= 6, 'Original positive six-block call budget')
        calls = case['calls']*multiplier
        need(calls < 2**31 and (calls+8)*4 <= policy()['maximum_output_bytes'], 'Scaled ABI calls and carrier output capacity')
        portions = [calls*(b+1)//6-calls*b//6 for b in range(6)]
        need(min(portions) > 0 and sum(portions) == calls, 'All scaled integer calls preserved')
        output.append(dict(case, original_calls=case['calls'], calls=calls, block_calls=portions))
    return output


def bundle(cases, wrong=False):
    need(len(cases) == 60 and type(wrong) is bool, 'Exact fixed calibration input population')
    values = [dict(c) for c in cases]
    if wrong:
        values[0]['expected'] ^= 1
    return struct.pack('<i', 60)+b''.join(struct.pack('<5i', *[c[k] for k in ['export', 'count', 'seed', 'calls', 'expected']]) for c in values)


def source_ids():
    return {name: digest(Path(__file__).parent/name) for name in SOURCES}


def analyze(folder, pin, auditor_root):
    need(pin == PILOT_PIN, 'Only the committed pilot may select this prospective budget')
    audit = D.pinned_auditor(auditor_root, AUDITOR_PIN)
    checked = audit.audit(folder, pin, COMMIT)
    original = read(folder/'report.json')
    weights = compositions()
    output, minima = {}, []
    for impl in policy()['implementations']:
        group = original['implementations'][impl]
        endpoints, failures = [], []
        for name, family in group['diagnostic']['families'].items():
            for row in family['cases']+[dict(name='all', **family['all'])]:
                reconstructed = boundary(row['process_logs'], weights)
                need(all(math.isclose(reconstructed[k]['ratio'] if k != 'ratio' else reconstructed[k], row[k], rel_tol=1e-13, abs_tol=1e-15)
                    for k in ['ratio', 'lower', 'upper']), 'Every original bootstrap point and boundary retained')
                failed = row['lower'] < 1/1.03 or row['upper'] > 1.03
                if failed:
                    failures.append((name, row['name']))
                endpoints.append(dict(comparison=name, original=row, failed=failed, bootstrap=reconstructed))
        need(len(endpoints) == 732 and failures == [(r['comparison'], r['name']) for r in group['diagnostic']['interval_failures']],
            'All original endpoints and failures retained')
        processes = []
        for i, process in enumerate(group['processes']):
            frequency = process['metadata']['Frequency']
            durations = [r['finish']-r['start'] for r in process['rows']]
            minimum = min(durations)
            minima.append((Fraction(minimum, frequency), impl, i, minimum, frequency))
            launch = read(folder/impl/f'time-{i}.launch.json')
            processes.append(dict(process=i, frequency=frequency, minimum_block_ticks=minimum,
                all_timed_ticks=sum(durations), recorded_launch_seconds=launch['elapsed_seconds']))
        output[impl] = dict(endpoints=endpoints, failures=len(failures), pilot_processes=processes)
    _, impl, index, ticks, frequency = min(minima)
    multiplier = choose_multiplier(ticks, frequency)
    cases = scaled_cases(audit.A.cases(), multiplier)
    old_buffer = (max(c['original_calls'] for c in cases)+8)*4
    new_buffer = (max(c['calls'] for c in cases)+8)*4
    for group in output.values():
        for process in group['pilot_processes']:
            process.update(scaled_timed_work_seconds=multiplier*process['all_timed_ticks']/process['frequency'],
                all_launch_linear_scenario_seconds=multiplier*process['recorded_launch_seconds'],
                unchanged_nonwindow_linear_scenario_seconds=process['recorded_launch_seconds']+
                    (multiplier-1)*process['all_timed_ticks']/process['frequency'])
    need(multiplier == 8, 'Frozen pilot deterministically selects the single eightfold proposal')
    audit.A.inventory(folder, pin)
    need(digest(auditor_root/'manifest.json') == AUDITOR_PIN and all(digest(auditor_root/n) == value
        for n, value in read(auditor_root/'manifest.json').items()), 'Frozen independent audit sources unchanged')
    return dict(policy=policy(), sources=source_ids(), pilot_manifest_sha256=pin, pilot_report_sha256=digest(folder/'report.json'),
        independent_pilot_audit=checked, implementations=output, call_multiplier=multiplier,
        limiting_pilot_block=dict(implementation=impl, process=index, ticks=ticks, frequency=frequency,
            ms=ticks*1000/frequency, linear_scaled_ms=ticks*multiplier*1000/frequency),
        cases=cases, original_host_output_bytes=old_buffer, prospective_host_output_bytes=new_buffer,
        host_output_delta_bytes=new_buffer-old_buffer, formal_processes=21, formal_raw_blocks=544320,
        formal_logical_windows=90720, formal_result_checks=sum(c['calls'] for c in cases)*12*6*7*3,
        candidate_gate=False, adopted=False, production_change=False, native_runs=0,
        limitations='Pilot quantiles and composition references are descriptive. Tied boundaries use the lexicographically first rank-containing composition, not a unique causal process. '
            'The 2 ms target and linear cost scenarios are experimental planning choices; future windows and precision are unknown. '
            'This plan cannot be consumed by the old runner or parser as though it were an already validated execution protocol. '
            'Future host/reader/preflight and formal execution remain required. No old interval, sample, gate or frozen source is modified.')


def save(path, value):
    with path.open('x', encoding='utf-8', newline='\n') as f:
        f.write(serialized(value))


def serialized(value):
    return json.dumps(value, ensure_ascii=False, indent=2)+'\n'


def inventory(folder):
    return {p.relative_to(folder).as_posix(): digest(p) for p in sorted(folder.rglob('*')) if p.is_file() and p != folder/'manifest.json'}


def prepare(origin, pin, auditor_root, folder):
    need(not folder.exists(), 'New prospective plan directory; preserve previous attempts')
    report = analyze(origin, pin, auditor_root)
    folder.mkdir(parents=True, exist_ok=False)
    save(folder/'report.json', report)
    save(folder/'origin.json', dict(pilot_directory=str(origin), auditor_directory=str(auditor_root)))
    for wrong, name in [(False, 'inputs.bin'), (True, 'wrong.bin')]:
        with (folder/name).open('xb') as f:
            f.write(bundle(report['cases'], wrong))
    save(folder/'manifest.json', inventory(folder))
    return report


def verify(folder, pin, origin=None, auditor_root=None):
    need(digest(folder/'manifest.json') == pin and inventory(folder) == read(folder/'manifest.json'), 'Exact prospective plan inventory')
    paths = read(folder/'origin.json')
    report = analyze(origin or Path(paths['pilot_directory']), PILOT_PIN, auditor_root or Path(paths['auditor_directory']))
    need(serialized(report).encode('utf-8') == (folder/'report.json').read_bytes() and all((folder/name).read_bytes() == bundle(report['cases'], wrong)
        for wrong, name in [(False, 'inputs.bin'), (True, 'wrong.bin')]), 'Exact independently replayed prospective plan and inputs')
    need(digest(folder/'manifest.json') == pin and inventory(folder) == read(folder/'manifest.json'), 'Plan archive unchanged after replay')
    return report


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['prepare', 'verify'])
    parser.add_argument('folder', type=Path)
    parser.add_argument('--manifest-sha256', required=True)
    parser.add_argument('--origin', type=Path)
    parser.add_argument('--auditor-root', type=Path)
    args = parser.parse_args()
    if args.action == 'prepare':
        need(args.origin is not None and args.auditor_root is not None, 'Explicit pinned pilot and frozen independent auditor required')
        report = prepare(args.origin.resolve(), args.manifest_sha256, args.auditor_root.resolve(), args.folder.resolve())
        print(json.dumps(dict(plan_manifest_sha256=digest(args.folder/'manifest.json'), call_multiplier=report['call_multiplier'], native_runs=0), indent=2))
    else:
        report = verify(args.folder.resolve(), args.manifest_sha256, args.origin.resolve() if args.origin else None,
            args.auditor_root.resolve() if args.auditor_root else None)
        print(json.dumps(dict(call_multiplier=report['call_multiplier'], native_runs=0, candidate_gate=False), indent=2))
