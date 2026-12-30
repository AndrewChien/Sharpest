"""Independent stdlib audit of the committed eightfold calibration.

No main runner/reader imports or target execution. Full semantic/resource and
prerequisite preflight replay remain linked through the pinned main tool.
"""
import argparse
import datetime
import json
from pathlib import Path
import struct

import late_read_cse_control_audit as C

B, A = C.B, C.A
need, read, digest = A.need, A.read, A.digest
PREFLIGHT_PIN = 'cce1cd8dd5e9561c2e012950598e19076d0402836da5b583b5fabca726bbbdec'
PREPARED_PIN = 'a725869fdc1c1c32ba02bf08ce9b7631d1d810eebf3e5b5de5ff2701371897f7'
PLAN_PIN = 'af5548728504e92343dba49daec055b7ac8901077cf689c7d9238c17024a6f68'
COMMIT = 'cb4fe239b55679084bf589d60705893886ce62ed'


def encoded(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':'), allow_nan=False).encode('utf-8')


def exact_value(actual, expected, message):
    need(encoded(actual) == encoded(expected), message)


def tasks():
    rows = A.cases()
    for row in rows:
        row['calls'] *= 8
    return rows


def bundles():
    rows = tasks()
    payload = struct.pack('<i', 60)+b''.join(struct.pack('<5i', *[r[k] for k in
        ['export', 'count', 'seed', 'calls', 'expected']]) for r in rows)
    wrong = bytearray(payload)
    struct.pack_into('<i', wrong, 20, rows[0]['expected'] ^ 1)
    return payload, bytes(wrong)


def binary(folder, recorded, name, implementation, index, checking, rows, saved):
    need(type(index) is int and index in range(7) and type(checking) is bool and
        implementation in C.IMPLEMENTATIONS, 'Fixed independent precision process')
    launch = read(folder/Path(name).with_suffix('.launch.json'))
    inputs = folder/'prepared/inputs'
    args = C.arguments(recorded, name, implementation, index, 'guarded', checking)
    exact_value([launch[k] for k in ['command', 'index', 'profile', 'exit_code']],
        [args, index, 'guarded', 0], 'Actual independent precision invocation')
    need(launch['inputs_before'] == launch['inputs_after'] == {p.name: digest(p) for p in inputs.iterdir() if p.is_file()},
        'Immutable actual precision input identities')
    records, count_results = [], 0
    with (folder/name).open('rb') as f:
        need(A.exact(f, 8) == b'SEQP0315', 'Independent precision header')
        m = A.obj(f)
        load = [(index+j) % 6 for j in range(6)] if index < 6 else [5, 4, 3, 2, 1, 0]
        capacity = 544 if checking else 8388640
        exact_value([m[k] for k in ['Carrier', 'Index', 'Testing', 'Warmups', 'Samples', 'Blocks', 'LoadOrder',
            'Clr', 'Affinity', 'CalibrationMultiplier', 'OutputBytes']],
            ['Native', index, checking, 0 if checking else 2, 2 if checking else 12, 6, load, [0, 0, 0], 4, 8, capacity],
            'Independent fixed native precision protocol')
        original, applied = [m['Execution'][k] for k in ['Original', 'Applied']]
        need(set(m['Execution']) == {'Profile', 'Original', 'Applied'} and m['Execution']['Profile'] == 'guarded' and
            m['PID'] == launch['pid'] == original['pid'] > 0 and m['TID'] == original['tid'] > 0 and
            m['Creation'] == original['process_times'][0] and m['Frequency'] == launch['frequency'] > 0 and
            m['PreviousAffinity'] == original['settings']['affinity']['mask'], 'Independent precision metadata identity')
        A.snapshot(original, original, None, launch)
        A.snapshot(applied, original, original, launch, 'guarded', applied)
        need(applied['qpc'][1] <= m['Start'] <= launch['qpc_after'], 'Applied before independent precision start')
        need(m['Host'] == args[0] and m['HostBase'] > 0 and
            any(a <= m['Loop']-m['HostBase'] < b for a, b in A.pe(inputs/'host.exe')[0]), 'Independent actual common native loop')
        modules = m['Modules']
        need(len(modules) == 6 and all(len(p) == 2 and p == modules[0] for p in modules) and
            len({v['Base'] for pair in modules for v in pair}) == 2 and m['Output'] > 0 and m['Output'] % 4 == 0,
            'Independent same-implementation six-role module layout')
        for family, module in enumerate(modules[0]):
            name_dll = implementation+('-lists.dll' if family == 0 else '-arrays.dll')
            code, exports = A.pe(inputs/name_dll)
            names = ['prefix', 'grow'] if family == 0 else ['full', 'spare', 'entries']
            need(module['Base'] > 0 and module['Path'] == str(recorded/'prepared/inputs'/name_dll) and
                [v-module['Base'] for v in module['Exports']] == [exports[n] for n in names] and
                all(any(a <= v-module['Base'] < b for a, b in code) for v in module['Exports']), 'Independent precision PE export RVAs')
        previous, last = applied, m['Start']
        for ordinal, expected in enumerate(B.schedule(index, checking)):
            ci, sample, block, side, calls, start, finish, tc, pc, first, final_cpu = struct.unpack('<5i4q2I', A.exact(f, 60))
            need((ci, sample, block, side) == expected, 'Entire independent precision schedule')
            total = 128 if checking else rows[ci]['calls']
            need(calls == (total*(block+1)//6)-(total*block//6), 'Independent exact precision block budget')
            need(last <= start <= finish <= launch['qpc_after'] and (checking or start < finish) and
                min(tc, pc) >= 0 and first == final_cpu == 2, 'Independent precision raw ticks and CPU2')
            need(struct.unpack('<IiI', A.exact(f, 12)) == (1, rows[ci]['expected'], calls) and
                struct.unpack('<8i', A.exact(f, 32)) == (0x5A5A5A5A,)*8, 'Independent every actual precision result and guard')
            before, after = A.obj(f), A.obj(f)
            A.snapshot(before, original, previous, launch, 'guarded', applied)
            A.snapshot(after, original, before, launch, 'guarded', applied)
            need(last <= before['qpc'][0] <= before['qpc'][1] <= start <= finish <= after['qpc'][0], 'Independent precision snapshot brackets')
            thread = sum(after['thread_times'][j]-before['thread_times'][j] for j in [2, 3])
            process = sum(after['process_times'][j]-before['process_times'][j] for j in [2, 3])
            need((tc, pc) == (thread, process) and max(tc, pc)/1e7 <= launch['elapsed_seconds']+.1, 'Independent precision CPU deltas')
            wall = (finish-start)*1000/m['Frequency']
            records.append(dict(ordinal=ordinal, position=ordinal % 6, case=ci, sample=sample, block=block, side=side, calls=calls,
                start=start, finish=finish, before_qpc=before['qpc'], after_qpc=after['qpc'], wall_ms=wall,
                observation_ms=(after['qpc'][1]-before['qpc'][0])*1000/m['Frequency'], thread_ticks=thread, process_ticks=process,
                signed_wall_minus_thread_ms=wall-thread/10000, raw_cycle_delta=after['cycles']-before['cycles']))
            count_results += calls
            previous, last = after, finish
        need(A.exact(f, 8) == b'ENDP0315', 'Independent precision footer')
        count, finish, mask = struct.unpack('<IqQ', A.exact(f, 20))
        restored = A.obj(f)
        A.snapshot(restored, original, previous, launch)
        need(count == len(records) and mask == m['PreviousAffinity'] and
            last <= restored['qpc'][0] <= restored['qpc'][1] <= finish <= launch['qpc_after'] and
            restored['settings'] == original['settings'] and not f.read(1), 'Independent precision EOF and actual restoration')
    times = B.logical(records, rows, checking, m['Frequency'])
    stages = [dict(stage=j, per_role_seconds=[sum(r['finish']-r['start'] for r in records if r['sample']//2 == j and r['side'] == k)/m['Frequency']
        for k in range(6)]) for j in range(1 if checking else 6)]
    parsed = dict(index=index, profile='guarded', identity=[m['PID'], m['Creation']], metadata=m, slices=len(records),
        logical_windows=len(times), results=count_results, snapshots=2*len(records)+3, rows=records, stages=stages)
    C.same(saved, parsed)
    return parsed, times


def outcome(groups):
    need(set(groups) == set(C.IMPLEMENTATIONS), 'All three precision implementations')
    return all(not group[k] for group in groups.values() for k in ['interval_failures', 'short_slices', 'short_windows'])


def audit(folder, pin, commit):
    need(commit == COMMIT, 'The submitted fixed-precision protocol commit')
    A.inventory(folder, pin)
    plan, report = read(folder/'plan.json'), read(folder/'report.json')
    need(plan['phase'] == 'time' and plan['protocol_commit'] == COMMIT and plan['prepared_sha256'] == PREPARED_PIN and
        plan['preflight_sha256'] == PREFLIGHT_PIN, 'Committed fixed preparation and complete preflight')
    A.inventory(folder/'prepared', PREPARED_PIN)
    A.inventory(folder/'preflight', PREFLIGHT_PIN)
    preparation, prior = read(folder/'prepared/plan.json'), read(folder/'preflight/plan.json')
    exact_value(plan['policy'], preparation['policy'], 'Exact independently pinned execution policy')
    exact_value(prior['policy'], plan['policy'], 'Same independent preflight policy')
    need(prior['phase'] == 'preflight' and prior['prepared_sha256'] == PREPARED_PIN and
        plan['policy']['prospective_plan_sha256'] == PLAN_PIN and
        [plan['policy'][k] for k in ['kind', 'format', 'footer']] ==
        ['late-read-cse-fixed-precision-calibration', 'SEQP0315', 'ENDP0315'], 'Explicit fixed precision scope')
    need(set(report['implementations']) == set(C.IMPLEMENTATIONS) and report['phase'] == 'time' and
        report['kind'] == plan['policy']['kind'] and type(report['new_language_tests']) is int and report['new_language_tests'] == 0 and
        report['preflight_passed'] is True and report['calibration_executed'] is True and
        all(report[k] is False for k in ['candidate_gate', 'adopted', 'production_change', 'whole_language_acceptance']), 'Calibration scope without qualification transfer')
    rows = tasks()
    for impl in C.IMPLEMENTATIONS:
        inputs = folder/impl/'prepared/inputs'
        need({p.name for p in inputs.iterdir()} == {'host.exe', 'inputs.bin', 'wrong.bin', impl+'-lists.dll', impl+'-arrays.dll'},
            'Exact precision input population')
        need(all((inputs/name).read_bytes() == payload for name, payload in zip(['inputs.bin', 'wrong.bin'], bundles())),
            'Independent whole eightfold input bundles')
        need({p.name: digest(p) for p in inputs.iterdir()} ==
            {p.name: digest(p) for p in (folder/'prepared/inputs'/impl).iterdir()}, 'Same prepared actual precision carrier')
    last = max(datetime.datetime.fromisoformat(read(path)['completed_utc']) for impl in C.IMPLEMENTATIONS
        for path in (folder/'preflight'/impl).glob('*.launch.json'))
    identities, processes, times = set(), {n: [] for n in C.IMPLEMENTATIONS}, {n: [] for n in C.IMPLEMENTATIONS}
    recorded = Path(plan['recorded_directory'])

    def chronology(launch):
        nonlocal last
        begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc', 'completed_utc']]
        need(last <= begin < end and launch['elapsed_seconds'] > 0 and
            0 < launch['qpc_before'] < launch['qpc_after'] and launch['frequency'] > 0, 'Independent sequential precision launches')
        last = end

    for checking in [True, False]:
        if not checking:
            for impl in C.IMPLEMENTATIONS:
                path = folder/impl/'wrong-guarded.bin'
                launch = read(path.with_suffix('.launch.json'))
                chronology(launch)
                inputs = path.parent/'prepared/inputs'
                need(launch['command'] == C.arguments(recorded/impl, path.name, impl, 0, 'guarded', True, True) and
                    launch['exit_code'] != 0 and launch['pid'] > 0 and launch['index'] == 0 and launch['profile'] == 'guarded' and
                    launch['inputs_before'] == launch['inputs_after'] == {p.name: digest(p) for p in inputs.iterdir()} and
                    b'ENDP0315' not in path.read_bytes() and 'Every logical result must match' in
                    path.with_suffix('.log').read_text(encoding='utf-8', errors='replace'), 'Independent actual precision negative control')
        for index in range(7):
            order = [2, 1, 0] if index == 6 else [(index+j) % 3 for j in range(3)]
            for at in order:
                impl = C.IMPLEMENTATIONS[at]
                group = report['implementations'][impl]
                name = f'check-{index}-guarded.bin' if checking else f'time-{index}.bin'
                chronology(read(folder/impl/Path(name).with_suffix('.launch.json')))
                parsed, logical = binary(folder/impl, recorded/impl, name, impl, index, checking, rows,
                    group['checks' if checking else 'processes'][index])
                identity = tuple(parsed['identity'])
                need(identity not in identities, 'Fresh independent precision process')
                identities.add(identity)
                if not checking:
                    processes[impl].append(parsed)
                    times[impl].append(logical)
    summaries, decisions = {}, {}
    for impl in C.IMPLEMENTATIONS:
        group = report['implementations'][impl]
        exact_value([group[k] for k in ['check_processes', 'timed_processes', 'negative_processes', 'check_slices', 'check_results', 'all_settings_restored']],
            [7, 7, 1, 30240, 645120, True], 'All independent precision process counts')
        need(len(group['checks']) == len(group['processes']) == 7, 'All seven independent checks and measurements')
        families, failures = C.families(times[impl], rows)
        diagnostic = group['diagnostic']
        C.same(diagnostic['families'], families)
        C.same(diagnostic['interval_failures'], failures)
        short = [dict(process=i, name=rows[r['case']]['name'], sample=r['sample'], block=r['block'], side=f"role-{r['side']}", ms=r['wall_ms'])
            for i, p in enumerate(processes[impl]) for r in p['rows'] if r['wall_ms'] < .05]
        windows = [dict(process=i, name=rows[ci]['name'], sample=s, side=f'role-{k}', ms=t*1000)
            for i, p in enumerate(times[impl]) for (ci, s, k), t in p.items() if t < .001]
        C.same(diagnostic['short_slices'], short)
        C.same(diagnostic['short_windows'], windows)
        phases = C.phase_work(processes[impl])
        need(set(diagnostic['phase_work']) == set(phases)|{'limitations'} and
            'descriptive only' in diagnostic['phase_work']['limitations'], 'Independent descriptive-only precision phase work')
        C.same({k: v for k, v in diagnostic['phase_work'].items() if k != 'limitations'}, phases)
        need(all(diagnostic[k] is False for k in ['candidate_gate', 'adopted', 'production_change', 'whole_language_acceptance']),
            'No independent precision candidate qualification')
        decisions[impl] = dict(interval_failures=failures, short_slices=short, short_windows=windows)
        minima = [(r['finish']-r['start'], i, r['ordinal']) for i, p in enumerate(processes[impl]) for r in p['rows']]
        tick, index, ordinal = min(minima)
        summaries[impl] = dict(processes=7, slices=sum(p['slices'] for p in processes[impl]), logical_windows=sum(len(p) for p in times[impl]),
            results=sum(p['results'] for p in processes[impl]), snapshots=sum(p['snapshots'] for p in processes[impl]), endpoints=732,
            interval_failures=len(failures), aggregate_failures=sum(v['name'] == 'all' for v in failures), short_slices=len(short), short_windows=len(windows),
            minimum_block=dict(ticks=tick, process=index, ordinal=ordinal, frequency=processes[impl][index]['metadata']['Frequency']))
    passed = outcome(decisions)
    need(report['calibration_passed'] is passed, 'Exact independent three-implementation calibration decision')
    A.inventory(folder, pin)
    return dict(phase='time', protocol_commit=COMMIT, implementations=summaries, endpoints=2196,
        fresh_checks=21, negative_controls=3, timed_processes=21, calibration_passed=passed, candidate_gate=False, adopted=False,
        scope='Independent native carrier/PE/output/snapshot/budget/interval/failure/phase audit. No cross-implementation speed ratio. Complete semantic/resource provenance and prerequisite preflight replay remain with the pinned main tool.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder', type=Path)
    parser.add_argument('--manifest-sha256', required=True)
    parser.add_argument('--protocol-commit', required=True)
    args = parser.parse_args()
    print(json.dumps(audit(args.folder.resolve(), args.manifest_sha256, args.protocol_commit), indent=2))
