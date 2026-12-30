"""Strict, read-only SEQP0315 reader using independent schedule/PE primitives.

Restore the explicitly pinned historical provenance before full batch replay.
This reader accepts only the fixed eightfold calibration, never an old stream.
"""
import datetime
import json
from pathlib import Path
import struct

import sequence_length_range_blocks_audit as B

A = B.A
need, read, digest = A.need, A.read, A.digest
IMPLEMENTATIONS = ['parent', 'candidate', 'rust']
HEADER, FOOTER = b'SEQP0315', b'ENDP0315'


def encoded(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':'), allow_nan=False).encode('utf-8')


def cases():
    return [dict(c, calls=c['calls']*8) for c in A.cases()]


def bundle(wrong=False):
    need(type(wrong) is bool, 'Explicit expected-result control')
    rows = cases()
    if wrong:
        rows[0]['expected'] ^= 1
    return struct.pack('<i', 60)+b''.join(struct.pack('<5i', *[c[k] for k in
        ['export', 'count', 'seed', 'calls', 'expected']]) for c in rows)


def files(implementation):
    need(implementation in IMPLEMENTATIONS, 'Known calibration implementation')
    return [implementation+'-'+family+'.dll' for _ in range(6) for family in ['lists', 'arrays']]


def arguments(inputs, index, mode, output, profile, implementation, wrong=False):
    need(type(index) is int and index in range(7) and mode in ['check', 'time'], 'Fixed calibration process and mode')
    return list(map(str, [inputs/'host.exe', *[inputs/n for n in files(implementation)],
        inputs/('wrong.bin' if wrong else 'inputs.bin'), index, mode, output, profile]))


def inventory(inputs):
    return {p.name: digest(p) for p in sorted(inputs.iterdir()) if p.is_file()}


def parse(path, launch, recorded, index, profile, checking, implementation):
    need(type(checking) is bool and profile in ['normal', 'guarded'], 'Explicit calibration mode and profile')
    inputs = path.parent/'prepared/inputs'
    expected_args = arguments(recorded/'prepared/inputs', index, 'check' if checking else 'time',
        recorded/path.name, profile, implementation)
    need(encoded([launch[k] for k in ['index', 'profile', 'command', 'exit_code']]) ==
        encoded([index, profile, expected_args, 0]), 'Actual calibration invocation')
    begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc', 'completed_utc']]
    need(begin < end and launch['elapsed_seconds'] > 0 and 0 < launch['qpc_before'] < launch['qpc_after'] and
        launch['frequency'] > 0, 'Actual calibration launch clocks')
    identity = inventory(inputs)
    need(set(p.name for p in inputs.iterdir()) == {'host.exe', 'inputs.bin', 'wrong.bin', *files(implementation)} and
        launch['inputs_before'] == launch['inputs_after'] == identity, 'Exact immutable calibration input identities')
    need(all((inputs/name).read_bytes() == bundle(wrong) for name, wrong in [('inputs.bin', False), ('wrong.bin', True)]),
        'Fixed eightfold input bundles; checks still execute 128 calls')
    rows, records, results, short = cases(), [], 0, []
    with path.open('rb') as f:
        need(A.exact(f, 8) == HEADER, 'Calibration stream header')
        m = A.obj(f)
        load = [(index+j) % 6 for j in range(6)] if index < 6 else [5, 4, 3, 2, 1, 0]
        output_bytes = (128+8)*4 if checking else (max(c['calls'] for c in rows)+8)*4
        need(encoded([m[k] for k in ['Carrier', 'Index', 'Testing', 'Warmups', 'Samples', 'Blocks',
            'LoadOrder', 'Clr', 'Affinity', 'CalibrationMultiplier', 'OutputBytes']]) == encoded(
            ['Native', index, checking, 0 if checking else 2, 2 if checking else 12, 6, load, [0, 0, 0], 4, 8, output_bytes]),
            'Exact fixed calibration native protocol and output capacity')
        original, applied = [m['Execution'][k] for k in ['Original', 'Applied']]
        need(set(m['Execution']) == {'Profile', 'Original', 'Applied'} and m['Execution']['Profile'] == profile and
            m['PID'] == launch['pid'] == original['pid'] > 0 and m['TID'] == original['tid'] > 0 and
            m['Creation'] == original['process_times'][0] and m['Frequency'] == launch['frequency'] and
            m['PreviousAffinity'] == original['settings']['affinity']['mask'], 'Calibration metadata identity')
        A.snapshot(original, original, None, launch)
        A.snapshot(applied, original, original, launch, profile, applied)
        need(applied['qpc'][1] <= m['Start'] <= launch['qpc_after'], 'Applied before calibration start')
        need(m['Host'] == expected_args[0] and m['HostBase'] > 0 and
            any(a <= m['Loop']-m['HostBase'] < b for a, b in A.pe(inputs/'host.exe')[0]), 'Actual common calibration loop')
        modules = m['Modules']
        need(len(modules) == 6 and all(len(p) == 2 and p == modules[0] for p in modules) and
            len({v['Base'] for p in modules for v in p}) == 2 and m['Output'] > 0 and m['Output'] % 4 == 0,
            'Six calibration roles share two actual libraries and aligned output')
        for family, module in enumerate(modules[0]):
            name = implementation+('-lists.dll' if family == 0 else '-arrays.dll')
            code, exports = A.pe(inputs/name)
            names = ['prefix', 'grow'] if family == 0 else ['full', 'spare', 'entries']
            need(module['Base'] > 0 and module['Path'] == str(recorded/'prepared/inputs'/name) and
                [v-module['Base'] for v in module['Exports']] == [exports[n] for n in names] and
                all(any(a <= v-module['Base'] < b for a, b in code) for v in module['Exports']), 'Exact calibration PE export RVAs')
        previous, last = applied, m['Start']
        for ordinal, expected in enumerate(B.schedule(index, checking)):
            ci, sample, block, side, calls, start, finish, tc, pc, first, endcpu = struct.unpack('<5i4q2I', A.exact(f, 60))
            total = 128 if checking else rows[ci]['calls'] if ci in range(60) else 0
            q, r = divmod(total, 6)
            need((ci, sample, block, side) == expected and calls == q+((block+1)*r//6-block*r//6),
                'Entire independent calibration schedule and integer budget')
            need(last <= start <= finish <= launch['qpc_after'] and (checking or start < finish) and
                min(tc, pc) >= 0 and first == endcpu == 2, 'Ordered calibration ticks and CPU2')
            need(struct.unpack('<IiI', A.exact(f, 12)) == (1, rows[ci]['expected'], calls) and
                struct.unpack('<8i', A.exact(f, 32)) == (0x5A5A5A5A,)*8, 'Every actual calibration output and guard')
            before, after = A.obj(f), A.obj(f)
            A.snapshot(before, original, previous, launch, profile, applied)
            A.snapshot(after, original, before, launch, profile, applied)
            need(last <= before['qpc'][0] <= before['qpc'][1] <= start <= finish <= after['qpc'][0], 'Calibration snapshot brackets')
            thread = sum(after['thread_times'][j]-before['thread_times'][j] for j in [2, 3])
            process = sum(after['process_times'][j]-before['process_times'][j] for j in [2, 3])
            need((tc, pc) == (thread, process) and max(tc, pc)/1e7 <= launch['elapsed_seconds']+.1, 'Calibration CPU accounting')
            wall = (finish-start)*1000/m['Frequency']
            records.append(dict(ordinal=ordinal, position=ordinal % 6, case=ci, sample=sample, block=block, side=side, calls=calls,
                start=start, finish=finish, before_qpc=before['qpc'], after_qpc=after['qpc'], wall_ms=wall,
                observation_ms=(after['qpc'][1]-before['qpc'][0])*1000/m['Frequency'], thread_ticks=thread, process_ticks=process,
                signed_wall_minus_thread_ms=wall-thread/10000, raw_cycle_delta=after['cycles']-before['cycles']))
            if not checking and wall < .05:
                short.append(dict(process=index, name=rows[ci]['name'], sample=sample, block=block, side=f'role-{side}', ms=wall))
            results += calls
            previous, last = after, finish
        need(A.exact(f, 8) == FOOTER, 'Calibration success footer')
        count, finish, mask = struct.unpack('<IqQ', A.exact(f, 20))
        restored = A.obj(f)
        A.snapshot(restored, original, previous, launch)
        need(count == len(records) and mask == m['PreviousAffinity'] and
            last <= restored['qpc'][0] <= restored['qpc'][1] <= finish <= launch['qpc_after'] and
            restored['settings'] == original['settings'] and not f.read(1), 'Complete calibration EOF and actual restoration')
    times = B.logical(records, rows, checking, m['Frequency'])
    windows = [dict(process=index, name=rows[ci]['name'], sample=s, side=f'role-{k}', ms=t*1000)
        for (ci, s, k), t in times.items() if not checking and t < .001]
    stages = [dict(stage=j, per_role_seconds=[sum(r['finish']-r['start'] for r in records if r['sample']//2 == j and r['side'] == k)/m['Frequency']
        for k in range(6)]) for j in range(1 if checking else 6)]
    return dict(index=index, profile=profile, identity=[m['PID'], m['Creation']], metadata=m, slices=len(records), logical_windows=len(times),
        results=results, snapshots=2*len(records)+3, rows=records, stages=stages, times=times, short_slices=short, short_windows=windows)
