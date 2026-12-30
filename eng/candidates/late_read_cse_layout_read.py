"""Strict read-only SEQT0318 reader; portable models need no historical archive."""
from collections import defaultdict
import datetime
from pathlib import Path
import struct

import late_read_cse_precision_read as P

A, B = P.A, P.B
need, read, digest, encoded = P.need, P.read, P.digest, P.encoded
cases, bundle, files, inventory = P.cases, P.bundle, P.files, P.inventory
IMPLEMENTATIONS = P.IMPLEMENTATIONS
LAYOUTS = ['sweep', 'cluster']
HEADER, FOOTER = b'SEQT0318', b'ENDT0318'


def arguments(inputs, index, mode, output, profile, implementation, layout, wrong=False):
    need(layout in LAYOUTS and type(wrong) is bool, 'Explicit temporal layout and expected-result control')
    return P.arguments(inputs, index, mode, output, profile, implementation, wrong)+[layout]


def sequence(index, layout):
    need(type(index) is int and index in range(7) and layout in LAYOUTS, 'Seven fixed temporal layout indices')
    original = list(B.schedule(index, False))
    if layout == 'sweep':
        return original
    groups = defaultdict(list)
    for row in original:
        groups[row[0]].append(row)
    return [row for group in groups.values() for row in group]


def logical(records, rows, checking, frequency):
    need(type(checking) is bool and len(records) == 25920 and frequency > 0, 'Full twelve-sample layout population')
    groups = defaultdict(dict)
    for r in records:
        ci, sample, block, side = [r[k] for k in ['case', 'sample', 'block', 'side']]
        need(ci in range(60) and sample in range(12) and block in range(6) and side in range(6), 'Legal layout identity')
        total = 128 if checking else rows[ci]['calls']
        quotient, remainder = divmod(total, 6)
        need(r['calls'] == quotient+((block+1)*remainder//6-block*remainder//6) and
            r['start'] <= r['finish'] and (checking or r['start'] < r['finish']), 'Layout integer budget and raw ticks')
        key = ci, sample, side
        need(block not in groups[key], 'No duplicate layout block')
        groups[key][block] = r
    need(len(groups) == 4320, 'All layout logical windows')
    result = {}
    for key, blocks in groups.items():
        need(set(blocks) == set(range(6)) and sum(r['calls'] for r in blocks.values()) ==
            (128 if checking else rows[key[0]]['calls']), 'All six layout blocks preserve each logical budget')
        result[key] = sum(r['finish']-r['start'] for r in blocks.values())/frequency
    return result


def parse(path, launch, recorded, index, profile, checking, implementation, layout):
    need(type(checking) is bool and profile in ['normal', 'guarded'], 'Explicit layout mode and profile')
    inputs = path.parent/'prepared/inputs'
    expected_args = arguments(recorded/'prepared/inputs', index, 'check' if checking else 'time',
        recorded/path.name, profile, implementation, layout)
    need(encoded([launch[k] for k in ['index', 'profile', 'layout', 'command', 'exit_code']]) ==
        encoded([index, profile, layout, expected_args, 0]), 'Actual temporal layout invocation')
    begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc', 'completed_utc']]
    need(begin < end and launch['elapsed_seconds'] > 0 and 0 < launch['qpc_before'] < launch['qpc_after'] and
        launch['frequency'] > 0, 'Actual layout launch clocks')
    identity = inventory(inputs)
    need(set(p.name for p in inputs.iterdir()) == {'host.exe', 'inputs.bin', 'wrong.bin', *files(implementation)} and
        launch['inputs_before'] == launch['inputs_after'] == identity, 'Exact immutable layout inputs')
    need(all((inputs/name).read_bytes() == bundle(wrong) for name, wrong in [('inputs.bin', False), ('wrong.bin', True)]),
        'Fixed eightfold layout bundles; checks execute 128 calls')
    rows, records, results, short = cases(), [], 0, []
    with path.open('rb') as f:
        need(A.exact(f, 8) == HEADER, 'Temporal layout stream header')
        m = A.obj(f)
        load = [(index+j) % 6 for j in range(6)] if index < 6 else [5, 4, 3, 2, 1, 0]
        output_bytes = (128+8)*4 if checking else (max(c['calls'] for c in rows)+8)*4
        need(encoded([m[k] for k in ['Carrier', 'Index', 'Testing', 'Warmups', 'Samples', 'Blocks',
            'LoadOrder', 'Clr', 'Affinity', 'CalibrationMultiplier', 'OutputBytes', 'Layout', 'ScheduleRows', 'ScheduleBytes']]) == encoded(
            ['Native', index, checking, 0 if checking else 2, 12, 6, load, [0, 0, 0], 4, 8, output_bytes,
                layout, 25920, 414720]), 'Exact native layout protocol, schedule payload and output capacity')
        need(type(m['Schedule']) is int and m['Schedule'] > 0 and m['Schedule'] % 4 == 0, 'Actual aligned native layout storage')
        original, applied = [m['Execution'][k] for k in ['Original', 'Applied']]
        need(set(m['Execution']) == {'Profile', 'Original', 'Applied'} and m['Execution']['Profile'] == profile and
            m['PID'] == launch['pid'] == original['pid'] > 0 and m['TID'] == original['tid'] > 0 and
            m['Creation'] == original['process_times'][0] and m['Frequency'] == launch['frequency'] and
            m['PreviousAffinity'] == original['settings']['affinity']['mask'], 'Layout metadata identity')
        A.snapshot(original, original, None, launch)
        A.snapshot(applied, original, original, launch, profile, applied)
        need(applied['qpc'][1] <= m['Start'] <= launch['qpc_after'], 'Applied before layout start')
        need(m['Host'] == expected_args[0] and m['HostBase'] > 0 and
            any(a <= m['Loop']-m['HostBase'] < b for a, b in A.pe(inputs/'host.exe')[0]), 'Actual common native layout loop')
        modules = m['Modules']
        need(len(modules) == 6 and all(len(p) == 2 and p == modules[0] for p in modules) and
            len({v['Base'] for p in modules for v in p}) == 2 and m['Output'] > 0 and m['Output'] % 4 == 0,
            'Six layout roles share two actual libraries and aligned output')
        for family, module in enumerate(modules[0]):
            name = implementation+('-lists.dll' if family == 0 else '-arrays.dll')
            code, exports = A.pe(inputs/name)
            names = ['prefix', 'grow'] if family == 0 else ['full', 'spare', 'entries']
            need(module['Base'] > 0 and module['Path'] == str(recorded/'prepared/inputs'/name) and
                [v-module['Base'] for v in module['Exports']] == [exports[n] for n in names] and
                all(any(a <= v-module['Base'] < b for a, b in code) for v in module['Exports']), 'Exact temporal layout PE export RVAs')
        previous, last = applied, m['Start']
        for ordinal, expected in enumerate(sequence(index, layout)):
            ci, sample, block, side, calls, start, finish, tc, pc, first, endcpu = struct.unpack('<5i4q2I', A.exact(f, 60))
            total = 128 if checking else rows[ci]['calls'] if ci in range(60) else 0
            q, r = divmod(total, 6)
            need((ci, sample, block, side) == expected and calls == q+((block+1)*r//6-block*r//6),
                'Entire independent layout schedule and integer budget')
            need(last <= start <= finish <= launch['qpc_after'] and (checking or start < finish) and
                min(tc, pc) >= 0 and first == endcpu == 2, 'Ordered layout ticks and CPU2')
            need(struct.unpack('<IiI', A.exact(f, 12)) == (1, rows[ci]['expected'], calls) and
                struct.unpack('<8i', A.exact(f, 32)) == (0x5A5A5A5A,)*8, 'Every actual layout output and guard')
            before, after = A.obj(f), A.obj(f)
            A.snapshot(before, original, previous, launch, profile, applied)
            A.snapshot(after, original, before, launch, profile, applied)
            need(last <= before['qpc'][0] <= before['qpc'][1] <= start <= finish <= after['qpc'][0], 'Layout snapshot brackets')
            thread = sum(after['thread_times'][j]-before['thread_times'][j] for j in [2, 3])
            process = sum(after['process_times'][j]-before['process_times'][j] for j in [2, 3])
            need((tc, pc) == (thread, process) and max(tc, pc)/1e7 <= launch['elapsed_seconds']+.1, 'Layout CPU accounting')
            wall = (finish-start)*1000/m['Frequency']
            records.append(dict(ordinal=ordinal, position=ordinal % 6, case=ci, sample=sample, block=block, side=side, calls=calls,
                start=start, finish=finish, before_qpc=before['qpc'], after_qpc=after['qpc'], wall_ms=wall,
                observation_ms=(after['qpc'][1]-before['qpc'][0])*1000/m['Frequency'], thread_ticks=thread, process_ticks=process,
                signed_wall_minus_thread_ms=wall-thread/10000, raw_cycle_delta=after['cycles']-before['cycles']))
            if not checking and wall < .05:
                short.append(dict(process=index, name=rows[ci]['name'], sample=sample, block=block, side=f'role-{side}', ms=wall))
            results += calls
            previous, last = after, finish
        need(A.exact(f, 8) == FOOTER, 'Temporal layout success footer')
        count, finish, mask = struct.unpack('<IqQ', A.exact(f, 20))
        restored = A.obj(f)
        A.snapshot(restored, original, previous, launch)
        need(count == len(records) and mask == m['PreviousAffinity'] and
            last <= restored['qpc'][0] <= restored['qpc'][1] <= finish <= launch['qpc_after'] and
            restored['settings'] == original['settings'] and not f.read(1), 'Complete layout EOF and actual restoration')
    times = logical(records, rows, checking, m['Frequency'])
    windows = [dict(process=index, name=rows[ci]['name'], sample=s, side=f'role-{k}', ms=t*1000)
        for (ci, s, k), t in times.items() if not checking and t < .001]
    stages = [dict(stage=j, per_role_seconds=[sum(r['finish']-r['start'] for r in records if r['sample']//2 == j and r['side'] == k)/m['Frequency']
        for k in range(6)]) for j in range(6)]
    return dict(index=index, layout=layout, profile=profile, identity=[m['PID'], m['Creation']], metadata=m,
        stream_sha256=digest(path), stream_bytes=path.stat().st_size, slices=len(records), logical_windows=len(times),
        results=results, snapshots=2*len(records)+3, rows=records, stages=stages, times=times, short_slices=short, short_windows=windows)
