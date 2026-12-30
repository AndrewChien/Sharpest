"""Plan two fixed temporal layouts without compiling or executing targets.

Historical planning/replay requires the complete pinned round316 archive.
Portable schedule and budget models do not require archived results.
"""
import argparse
from collections import Counter, defaultdict
import json
import math
from pathlib import Path
import struct

import late_read_cse_precision_audit as A

need, read, digest = A.need, A.read, A.digest
PILOT_PIN = '59a8c25f4749a22c8b7855be06804eb1f458a3987852b5f35366f52fbc1331d2'
LAYOUTS = ['sweep', 'cluster']
TREATMENTS = [(impl, layout) for impl in A.C.IMPLEMENTATIONS for layout in LAYOUTS]
SOURCES = ['late_read_cse_layout_plan.py', 'test_late_read_cse_layout_plan.py',
    'late_read_cse_precision_audit.py', 'late_read_cse_control_audit.py',
    'sequence_length_range_blocks_audit.py', 'sequence_length_range_audit.py']
HEADER, FOOTER = b'SCHED318', b'ENDS0318'
ROW = struct.Struct('<4I')


def encoded(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, indent=2, allow_nan=False).encode('utf-8')+b'\n'


def save(path, value):
    with path.open('xb') as f:
        f.write(encoded(value))


def policy():
    return dict(kind='late-read-cse-temporal-layout-plan', revision=1, pilot_manifest_sha256=PILOT_PIN,
        pilot_protocol_commit=A.COMMIT, layouts=LAYOUTS, implementations=A.C.IMPLEMENTATIONS,
        tasks=60, processes_per_implementation_layout=7, stages=6, samples=12, blocks=6,
        calibration_multiplier=8, warmups=2, check_calls=128, check_warmups=0, check_samples=12,
        formal_output_bytes=8388640, check_output_bytes=544, schedule_payload_bytes=25920*16,
        stream_format='SEQT0318', stream_footer='ENDT0318',
        contrast='Only task/stage temporal order differs. Sweep preserves the complete old stage-major schedule. '
            'Cluster stably groups that schedule by task in first-encounter order; each task retains exactly its old projection.',
        invariants='Same actual host for both layouts, batch loop, 60 tasks/oracles, eightfold logical budgets before splitting, '
            'same per-task role orders/mirrors/positions/directed adjacency, native ABI, selected DLLs, observations, output '
            'checks, QPC, warmups over all tasks before measurement, execution settings and actual restoration.',
        carrier='Future new-format host precomputes all 25920 four-u32 coordinates before warmups for both layouts '
            '(414720 payload bytes, vector metadata/allocator costs additional). Preserve all raw stream coordinates. '
            'Readers independently compare every ordinal to this plan. No native runner or host is supplied by this planning module.',
        units='One native process per implementation/layout/index; 42 formal processes, seven per group. '
            'Index is a matched execution block, not proof of statistical independence. Never resample tasks, stages, '
            'mirrors or blocks as independent processes. The two layouts are fresh processes with separate allocator state.',
        launch_order='Six implementation/layout treatments use the fixed Williams rotations for indices0..5; index6 reverses '
            'the base row. First six blocks balance every ordinal position and directed adjacent pair once; '
            'the seventh is explicitly unbalanced. No independence, randomization or environmental stationarity guarantee.',
        preflight='After this protocol is committed and a new host/reader/source package is frozen: all seven indices, '
            'both layouts and both normal/guarded profiles for all three implementations, 84 successes. '
            'Use 128 logical calls, all six stages/twelve samples and no warmups so that both temporal layouts are exercised. '
            'Two wrong expectations and one invalid profile per treatment,18 negatives. Preserve and stop on any unexpected result.',
        formal='Only after committed host/reader protocol and complete frozen preflight:42 fresh guarded full-schedule checks '
            'and six wrong expectations, then the one fixed42-process formal batch. No statistical early stopping, '
            'automatic retry, replacement, extension, budget changes or dropping any layout/implementation/task/phase.',
        statistics='All original twelve role-pair/full/early/late families and732 endpoints for each implementation/layout. '
            'Use the original seven-process exact bootstrap and tail1/29280 separately for each group; '
            '4392 total endpoints, no joint coverage claim across six groups, no finite-sample power/coverage guarantee.',
        criterion='Report feasibility of each group only if every interval is within[1/1.03,1.03], every raw block>=0.05ms '
            'and logical window>=1ms, all actual execution/output checks valid. Complete all groups even if an interval fails. '
            'All candidate/adoption/production/whole-language fields remain false even if all groups pass.',
        comparison='Prespecify all seven per-index cluster-minus-sweep process-log differences for every endpoint plus '
            'all raw timelines and stage/mirror spreads as descriptive diagnostics. No extra significance test or selecting '
            'the narrowest intervals as a new candidate gate. Time order, locality, warmup age and allocator/cache history '
            'change together; the contrast cannot identify one cause or establish cross-implementation speed.',
        followup='Any selected future measurement method requires a separately committed protocol, fresh samples, '
            'complete A/A, Rust main gates and parent protection. Original309/312/316 failures and non-adoption persist.',
        scope='Planning only: no new target execution/timing, calibration pass, candidate gate, production change, '
            'Sharpest/Rust speed ratio, process-memory, GC, compilation-speed or whole-language acceptance.')


def schedule(index, layout):
    need(type(index) is int and index in range(7) and layout in LAYOUTS, 'Known layout and seven process indices')
    original = list(A.B.schedule(index, False))
    if layout == 'sweep':
        return original
    tasks = {}
    for row in original:
        tasks.setdefault(row[0], []).append(row)
    return [row for rows in tasks.values() for row in rows]


def validate(rows, index, layout):
    need(type(index) is int and index in range(7) and layout in LAYOUTS, 'Fixed layout validation coordinates')
    need(len(rows) == 25920 and all(type(r) is tuple and len(r) == 4 and all(type(v) is int for v in r) for r in rows),
        'Complete integer layout row population')
    need(set(rows) == {(ci, s, b, k) for ci in range(60) for s in range(12) for b in range(6) for k in range(6)},
        'Every task/sample/block/role exactly once')
    original = list(A.B.schedule(index, False))
    old_tasks, new_tasks = defaultdict(list), defaultdict(list)
    for row in original:
        old_tasks[row[0]].append(row)
    for row in rows:
        new_tasks[row[0]].append(row)
    need(dict(old_tasks) == dict(new_tasks) and list(old_tasks) == list(new_tasks), 'Exact old within-task projection and first-encounter order')
    if layout == 'sweep':
        need(rows == original, 'Exact original stage-major sweep')
    else:
        runs = [rows[0][0]]+[b[0] for a, b in zip(rows, rows[1:]) if a[0] != b[0]]
        need(runs == list(old_tasks), 'One contiguous six-stage run per task')
    position, adjacent = Counter(), Counter()
    for at in range(0, len(rows), 12):
        first, second = rows[at:at+6], rows[at+6:at+12]
        ci, sample, block, _ = first[0]
        need(sample % 2 == 0 and all(r[:3] == (ci, sample, block) for r in first) and
            all(r[:3] == (ci, sample+1, block) for r in second) and
            [r[3] for r in first] == [r[3] for r in second][::-1], 'Immediate same-task/block exact mirrors')
        for side_rows in [first, second]:
            roles = [r[3] for r in side_rows]
            position.update((ci, sample//2, k, p) for p, k in enumerate(roles))
            adjacent.update((ci, sample//2, a, b) for a, b in zip(roles, roles[1:]))
    need(len(position) == 60*6*36 and set(position.values()) == {2} and
        len(adjacent) == 60*6*30 and set(adjacent.values()) == {2}, 'All stage/task role-position and directed-adjacency balances')
    starts = {}
    for ordinal, (ci, sample, _, _) in enumerate(rows):
        if sample % 2 == 0:
            starts.setdefault((ci, sample//2), ordinal)
    gaps = []
    for ci in range(60):
        task_starts = [starts[ci, stage] for stage in range(6)]
        gaps.extend(b-a for a, b in zip(task_starts, task_starts[1:]))
    return dict(rows=len(rows), logical_windows=4320, tasks=60, stages=6, immediate_mirrors=2160,
        role_position_count=2, directed_adjacency_count=2, stage_start_ordinal_gaps=dict(minimum=min(gaps), maximum=max(gaps)))


def bundle(index, layout):
    rows = schedule(index, layout)
    validate(rows, index, layout)
    return HEADER+struct.pack('<4I', index, LAYOUTS.index(layout), 12, len(rows))+b''.join(ROW.pack(*r) for r in rows)+FOOTER


def parse(raw, index, layout):
    need(type(index) is int and index in range(7) and layout in LAYOUTS and len(raw) == 32+25920*16,
        'Fixed layout schedule size and coordinates')
    need(raw[:8] == HEADER and raw[-8:] == FOOTER and struct.unpack_from('<4I', raw, 8) ==
        (index, LAYOUTS.index(layout), 12, 25920), 'Exact explicit layout schedule header and footer')
    rows = list(ROW.iter_unpack(raw[24:-8]))
    return validate(rows, index, layout)


def launch_order(index):
    need(type(index) is int and index in range(7), 'Seven layout experiment blocks')
    base = [0, 1, 5, 2, 4, 3]
    order = base[::-1] if index == 6 else [(v+index) % 6 for v in base]
    return [dict(index=index, implementation=TREATMENTS[v][0], layout=TREATMENTS[v][1]) for v in order]


def budgets(processes, checking=False):
    need(type(processes) is int and processes > 0 and type(checking) is bool, 'Positive process budget and explicit check mode')
    cases = A.tasks()
    calls = 128*60 if checking else sum(c['calls'] for c in cases)
    return dict(processes=processes, slices=processes*25920, logical_windows=processes*4320,
        results=processes*calls*12*6, snapshots=processes*(2*25920+3),
        warmup_results=0 if checking else processes*calls*2*6)


def costs(launches, stream_bytes):
    need(len(launches) == len(stream_bytes) == 21 and all(type(n) is int and n > 0 for n in stream_bytes) and
        all(type(v['elapsed_seconds']) in [int, float] and math.isfinite(v['elapsed_seconds']) and v['elapsed_seconds'] > 0 and
            v['exit_code'] == 0 for v in launches), 'All original successful process costs')
    return dict(formal=budgets(42), fresh_checks=budgets(42, True), preflight=budgets(84, True),
        formal_negatives=6, preflight_negatives=18, total_new_native_processes=192,
        schedule_files=14, schedule_file_bytes=14*(32+25920*16),
        pilot_native_elapsed_seconds=sum(v['elapsed_seconds'] for v in launches),
        two_layout_linear_native_seconds=2*sum(v['elapsed_seconds'] for v in launches),
        two_layout_linear_raw_stream_bytes=2*sum(stream_bytes),
        limitation='Linear reuse of old native process durations/stream sizes only, not an estimate with uncertainty, '
            'timeout or performance claim. New layout/locality, host metadata, scheduling and actual machine state can '
            'change costs. Preflight/fresh checks, preparation, provenance replay, serialization and final analysis are extra.')


def report(source):
    checked = A.audit(source, PILOT_PIN, A.COMMIT)
    need(checked['calibration_passed'] is False and [checked['implementations'][i]['interval_failures']
        for i in A.C.IMPLEMENTATIONS] == [165, 193, 147], 'Original failed pilot retained')
    launches = [read(source/impl/f'time-{i}.launch.json') for impl in A.C.IMPLEMENTATIONS for i in range(7)]
    sizes = [(source/impl/f'time-{i}.bin').stat().st_size for impl in A.C.IMPLEMENTATIONS for i in range(7)]
    return dict(policy=policy(), pilot_audit=checked, costs=costs(launches, sizes),
        schedules={f'{layout}-{i}': validate(schedule(i, layout), i, layout) for layout in LAYOUTS for i in range(7)},
        formal_launches=[row for i in range(7) for row in launch_order(i)],
        calibration_executed=False, candidate_gate=False, adopted=False, production_change=False, whole_language_acceptance=False)


def inventory(folder):
    return {p.relative_to(folder).as_posix(): digest(p) for p in sorted(folder.rglob('*')) if p.is_file() and p != folder/'manifest.json'}


def plan(source, pin, folder):
    need(pin == PILOT_PIN, 'Only the fixed complete round316 pilot')
    need(not folder.exists(), 'New layout planning package, preserve previous attempts')
    result = report(source)
    folder.mkdir(parents=True, exist_ok=False)
    save(folder/'origin.json', dict(recorded_directory=str(source.resolve()), manifest_sha256=pin))
    save(folder/'report.json', result)
    (folder/'schedules').mkdir()
    for layout in LAYOUTS:
        for i in range(7):
            (folder/'schedules'/f'{layout}-{i}.bin').write_bytes(bundle(i, layout))
    for name, payload in zip(['inputs.bin', 'wrong.bin'], A.bundles()):
        (folder/name).write_bytes(payload)
    save(folder/'manifest.json', inventory(folder))
    print(json.dumps(dict(plan_manifest_sha256=digest(folder/'manifest.json'), costs=result['costs']), indent=2))


def verify(folder, pin):
    A.A.inventory(folder, pin)
    origin = read(folder/'origin.json')
    need(origin['manifest_sha256'] == PILOT_PIN, 'Fixed original layout pilot identity')
    expected = report(Path(origin['recorded_directory']))
    need(encoded(expected) == (folder/'report.json').read_bytes(), 'Byte-identical complete layout planning replay')
    for layout in LAYOUTS:
        for i in range(7):
            parse((folder/'schedules'/f'{layout}-{i}.bin').read_bytes(), i, layout)
    need(all((folder/name).read_bytes() == payload for name, payload in zip(['inputs.bin', 'wrong.bin'], A.bundles())),
        'Exact original eightfold inputs and one-bit negative input')
    A.A.inventory(folder, pin)
    return expected


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['plan', 'verify'])
    parser.add_argument('source', type=Path)
    parser.add_argument('destination', type=Path, nargs='?')
    parser.add_argument('--manifest-sha256', required=True)
    args = parser.parse_args()
    if args.action == 'plan':
        need(args.destination is not None, 'Explicit new layout planning destination')
        plan(args.source.resolve(), args.manifest_sha256, args.destination.resolve())
    else:
        need(args.destination is None, 'One pinned layout planning package')
        result = verify(args.source.resolve(), args.manifest_sha256)
        print(json.dumps(dict(policy=result['policy']['kind'], calibration_executed=result['calibration_executed'],
            candidate_gate=result['candidate_gate']), indent=2))
