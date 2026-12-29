"""Read-only replay of FSCH245A timing records; never grants qualification."""
import argparse
import gzip
import importlib.util
import json
import math
from pathlib import Path, PurePosixPath
import statistics
import struct

ROOT = Path(__file__).resolve().parents[3]
spec = importlib.util.spec_from_file_location('fixed_protocol', ROOT / 'benchmarks/fastenshtein/nested-fixed/protocol.py')
P = importlib.util.module_from_spec(spec)
spec.loader.exec_module(P)
C = P.P
require, sha, read = C.require, C.sha, C.read


def archive_inventory(folder, expected):
    require(len(expected) == 64 and all(c in '0123456789abcdef' for c in expected), 'Explicit lowercase archive SHA-256')
    require(sha(folder / 'manifest.json') == expected, 'Pinned archive manifest')
    manifest = read(folder / 'manifest.json')
    for name in manifest:
        path = PurePosixPath(name)
        require(not path.is_absolute() and '\\' not in name and ':' not in name and '..' not in path.parts, 'Relative archive member')
        require((folder / name).resolve().is_relative_to(folder.resolve()), 'Archive member stays inside root')
    require(C.inventory(folder) == manifest, 'Every pinned archive byte and member')
    return manifest


def exact(stream, count):
    value = stream.read(count)
    require(len(value) == count, 'Complete binary field')
    return value


def record(stream):
    size = struct.unpack('<I', exact(stream, 4))[0]
    require(0 < size < 100000, 'Bounded metadata')
    return json.loads(exact(stream, size))


def summarize_group(index, epoch, case, sample, begin, finish, thread, process, frequency, chunks):
    totals = [sum(x['ticks'] for x in chunks if x['side'] == side) for side in range(5)]
    roles = []
    for side, name in enumerate(C.SIDES):
        own = [x for x in chunks if x['side'] == side]
        values = [x['ticks'] / frequency * 1000 for x in own]
        largest = max(own, key=lambda x: x['ticks'])
        roles.append(dict(name=name, service_ms=totals[side] / frequency * 1000,
                          median_chunk_ms=statistics.median(values), max_chunk_ms=max(values),
                          largest_chunk_share=largest['ticks'] / totals[side],
                          max_chunk_ordinal=largest['ordinal'], buffer=own[0]['buffer']))
    wall = (finish - begin) / frequency * 1000
    # GetThreadTimes accounting is not a per-window exact off-CPU clock. Keep
    # signed differences; neither clamp, filter nor correct any wall timings.
    return dict(process=index, epoch=epoch, case=case, sample=sample, wall_ms=wall,
                thread_ms=thread / 10000, process_ms=process / 10000,
                wall_minus_thread_ms=wall - thread / 10000, roles=roles)


def parse_process(stream, index, launch, cases, recorded, exports, executable_ranges, smoke=False):
    require(exact(stream, 8) == b'FSCH245A', 'FSCH245A format')
    meta = record(stream)
    epochs, samples, warmups = (1, 1, 1) if smoke else (5, 25, 8)
    require((meta['Carrier'], meta['Mode'], meta['ProcessIndex'], meta['Warmups'], meta['Samples'],
             meta['Epochs'], meta['SamplesPerEpoch'], meta['ChunksPerSide']) ==
            ('Native', 'smoke' if smoke else 'formal', index, warmups, samples, epochs, 1 if smoke else 5, 48), 'Exact process policy')
    require(meta['PID'] == launch['pid'] and meta['PID'] > 0 and meta['TID'] > 0, 'Actual process identity')
    import datetime
    start, end = [datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc', 'completed_utc']]
    created = meta['ProcessCreationFileTime'] / 10000000 - 11644473600
    require(start.timestamp() - .2 <= created <= end.timestamp(), 'Process creation belongs to launch')
    require(meta['AffinityMask'] == 4 and meta['PreviousAffinityMask'] & 4 and meta['ClrModuleHandles'] == [0] * 3, 'Native affinity and CLR state')
    frequency = meta['Frequency']
    require(frequency > 0 and meta['StartQpc'] > 0, 'Positive native clock')
    capacity = max(c['Calls'] for c in cases)
    buffers = meta['OutputBuffers']
    require(meta['OutputCapacity'] == capacity and len(buffers) == 5 and
            all(0 < a < a + capacity * 4 < 2**64 and a % 4 == 0 for a in buffers) and
            all(a + capacity * 4 <= b for a, b in zip(sorted(buffers), sorted(buffers)[1:])), 'Five full disjoint buffers')
    require(meta['Host'] == str(recorded / 'inputs/host.exe') and
            any(a <= meta['LoopEntry'] - meta['HostBase'] < b for a, b in executable_ranges), 'Actual carrier loop address')
    rows, times, epoch_metadata = [], {}, []
    schedule = C.groups(index, samples)
    last, outputs, chunk_count = meta['StartQpc'], 0, 0
    for epoch in range(epochs):
        em = record(stream)
        require(em['Epoch'] == epoch and em['LoadOrder'] == C.load_order(index, epoch) and em['StartQpc'] >= last, 'Exact epoch and loading order')
        require(len(em['Modules']) == 5 and len({m['Base'] for m in em['Modules']}) == 5, 'Five distinct actual modules')
        for side, module in enumerate(em['Modules']):
            slot = C.load_order(index, epoch).index(side)
            require(module['Name'] == C.SIDES[side] and module['Base'] == C.PE.BASES[slot] and
                    module['Export'] - module['Base'] == exports[C.SIDES[side]]['RVA'] and
                    module['Path'] == str(C.fixed_path(recorded / 'inputs', slot, C.SIDES[side])), 'Actual fixed module and export')
        last = em['StartQpc']
        per_epoch = samples // epochs
        for case, sample in schedule[epoch * per_epoch * 46:(epoch + 1) * per_epoch * 46]:
            ci, si, begin, finish, thread, process, first_cpu, last_cpu = C.GROUP.unpack(exact(stream, C.GROUP.size))
            require((ci, si) == (case, sample), 'Exact case/sample sequence')
            require(last <= begin < finish and thread >= 0 and process >= 0 and first_cpu == last_cpu == 2, 'Group clocks, accounting and CPU')
            last, cursor, chunks = finish, begin, []
            for ordinal, expected in enumerate(C.chunks(index, case, sample, cases[case]['Calls'])):
                side, offset, count, buffer, gap, duration = C.CHUNK.unpack(exact(stream, C.CHUNK.size))
                require((side, offset, count, buffer) == expected, 'Every exact chunk order, count and buffer')
                require(gap >= 0 and duration > 0, 'Positive chunk duration and nonnegative gap')
                chunks.append(dict(ordinal=ordinal, side=side, ticks=duration, buffer=buffer))
                cursor += gap + duration
                chunk_count += 1
            require(cursor == finish, 'Exact group span including gaps')
            for side in range(5):
                runs = struct.unpack('<I', exact(stream, 4))[0]
                require(0 < runs <= cases[case]['Calls'], 'Bounded complete output runs')
                count, previous = 0, None
                for _ in range(runs):
                    value, length = struct.unpack('<iI', exact(stream, 8))
                    require(length > 0 and value == cases[case]['Expected'] and value != previous, 'Every complete timed output')
                    count += length
                    previous = value
                require(count == cases[case]['Calls'], 'Exact complete output count')
                outputs += count
                times[case, sample, side] = sum(x['ticks'] for x in chunks if x['side'] == side)
            rows.append(summarize_group(index, epoch, case, sample, begin, finish, thread, process, frequency, chunks))
        closure = record(stream)
        require(closure['Epoch'] == epoch and closure['CompletedQpc'] >= last and
                closure['UnloadedHandles'] == [0] * 5 and closure['ClrModuleHandles'] == [0] * 3, 'Actual complete unload')
        last = closure['CompletedQpc']
        em['closure'] = closure
        epoch_metadata.append(em)
    require(exact(stream, 8) == b'FSCHEND!', 'Native footer')
    groups, chunks, finish = struct.unpack('<IIq', exact(stream, 16))
    require((groups, chunks) == (46 * samples, 46 * samples * 240) and finish >= last and not stream.read(1), 'Complete native record without trailing bytes')
    require(smoke or not C.layout_failures(epoch_metadata, index), 'All roles visit identical five bases')
    return dict(rows=rows, times=times, epochs=epoch_metadata, outputs=outputs, chunks=chunk_count, metadata=meta)


def accounting(rows):
    return dict(groups=len(rows), wall_ms=sum(r['wall_ms'] for r in rows),
                thread_ms=sum(r['thread_ms'] for r in rows), process_ms=sum(r['process_ms'] for r in rows),
                signed_wall_minus_thread_ms=sum(r['wall_minus_thread_ms'] for r in rows))


def diagnose(archive, manifest_sha256):
    manifest = archive_inventory(archive, manifest_sha256)
    outer = archive / 'qualification'
    plan = read(outer / 'plan.json')
    require(plan['kind'] == 'qualification' and plan['policy'] == P.policy() and plan['sources'] == C.sources(), 'Supported unchanged fixed qualification sources')
    for prefix in [outer / 'source', outer / 'timing/source']:
        require(all(sha(prefix / n) == d for n, d in plan['sources'].items()), 'Exact frozen sources')
    folder = outer / 'timing'
    inner_plan = read(folder / 'plan.json')
    require(inner_plan['kind'] == 'formal' and inner_plan['policy'] == C.policy() and inner_plan['sources'] == C.sources(), 'Exact full-budget timing policy')
    cases = C.timing_cases(folder / 'prepared')
    require(inner_plan['cases'] == cases and (folder / 'inputs/inputs.bin').read_bytes() == C.encode(cases), 'All original tasks, answers and calls')
    require(all(sha(folder / 'inputs' / n) == d for n, d in inner_plan['input_sha256'].items()), 'Actual timing input bytes')
    launches = read(folder / 'launches.json')
    require(launches['plan_sha256'] == sha(folder / 'plan.json') and len(launches['launches']) == 7, 'Complete exact launch plan')
    recorded = Path(inner_plan['recorded_directory'])
    exports = {side: C.export_summary((folder / 'inputs' / (side + '.dll')).read_bytes()) for side in C.SIDES}
    ranges = C.NATIVE.COST.executable_ranges((folder / 'inputs/host.exe').read_bytes())
    parsed, prior, pids = [], None, set()
    import datetime
    for index, launch in enumerate(launches['launches']):
        require(read(folder / f'{index}.launch.json') == launch, 'Exact per-process launch')
        command = [str(recorded / 'inputs/host.exe'), *[str(recorded / 'inputs' / (s + '.dll')) for s in C.SIDES],
                   str(recorded / 'inputs/inputs.bin'), str(index), str(recorded / f'{index}.bin'), 'formal']
        require((launch['index'], launch['command'], launch['exit_code']) == (index, command, 0), 'Actual unchanged native invocation')
        start, end = [datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc', 'completed_utc']]
        require(start < end and launch['elapsed_seconds'] > 0 and (prior is None or prior <= start) and launch['pid'] not in pids, 'Sequential independent actual processes')
        prior = end
        pids.add(launch['pid'])
        with gzip.open(folder / f'{index}.bin.gz', 'rb') as stream:
            parsed.append(parse_process(stream, index, launch, cases, recorded, exports, ranges))
    rows = [r for p in parsed for r in p['rows']]
    minimum = min(role['service_ms'] for r in rows for role in r['roles'])
    stats = C.analyze([p['times'] for p in parsed], minimum)
    for family in stats['families'].values():
        for row, case in zip(family['cases'], cases):
            row['name'] = case['Name']
    saved = read(archive / 'round245/qualification.json')
    require(all(saved['carrier'][k] == v for k, v in stats.items()), 'Every original interval, statistic and qualification failure exactly rederived')
    require([p['epochs'] for p in parsed] == saved['carrier']['epoch_metadata'], 'Every original actual address and closure')
    require(sum(p['outputs'] for p in parsed) == 32335422000 and sum(p['chunks'] for p in parsed) == 1932000, 'Full unfiltered formal budget')
    controls = []
    for case in range(46):
        stages = []
        for process in range(7):
            for epoch in range(5):
                group = [r for r in parsed[process]['rows'] if r['case'] == case and r['epoch'] == epoch]
                ratio = math.exp(statistics.median(math.log(r['roles'][1]['service_ms'] / r['roles'][0]['service_ms']) for r in group))
                stages.append(dict(process=process, epoch=epoch, duplicate_before=ratio, **accounting(group)))
        controls.append(dict(case=case, name=cases[case]['Name'], stages=stages))
    return dict(kind='offline-diagnostic-only', eligible=False, adopted=False, new_sampling=False,
                original_eligible=saved['eligible'], original_qualified=saved['carrier']['qualified'],
                archive_manifest_sha256=manifest_sha256, archive_files=len(manifest),
                original_report_sha256=sha(archive / 'round245/qualification.json'),
                outputs=sum(p['outputs'] for p in parsed), chunks=sum(p['chunks'] for p in parsed),
                qualification_failures=stats['qualification_failures'],
                baseline_protection_failures=stats['protection_failures'],
                process_accounting=[dict(process=i, **accounting(p['rows'])) for i, p in enumerate(parsed)],
                epoch_accounting=[dict(process=i, epoch=e, **accounting([r for r in p['rows'] if r['epoch'] == e])) for i, p in enumerate(parsed) for e in range(5)],
                all_control_stages=controls, groups=rows,
                scope='All original wall-service sums and failures retained. CPU accounting and chunk summaries are descriptive, not corrected timing, off-CPU attribution, resampling, qualification or adoption. Native code is not executed. No performance, RSS, GC or build-speed acceptance.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('archive', type=Path)
    parser.add_argument('--manifest-sha256', required=True)
    args = parser.parse_args()
    print(json.dumps(diagnose(args.archive.resolve(), args.manifest_sha256), ensure_ascii=False, indent=2))
