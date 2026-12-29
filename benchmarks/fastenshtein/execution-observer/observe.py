"""Prospective Win64 execution controls; never qualifies a compiler candidate."""
import argparse
import datetime
import hashlib
import json
from pathlib import Path, PurePosixPath
import platform
import shutil
import subprocess
import time

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
SOURCES = ['README.md', 'execution.rs', 'observer.rs', 'observe.py', 'test_observe.py']
PROFILES = {'normal': (0x20, 0), 'guarded': (0x8000, 2)}
PHASES = ['original', 'applied', 'start', 'end', 'restored']


def require(ok, message):
    if not ok:
        raise ValueError(message)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def save(path, value):
    with path.open('x', encoding='utf-8', newline='\n') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)


def sources():
    return {name: sha(HERE / name) for name in SOURCES}


def inventory(folder):
    return {p.relative_to(folder).as_posix(): sha(p) for p in sorted(folder.rglob('*'))
            if p.is_file() and p != folder / 'manifest.json'}


def pinned(folder, digest):
    require(len(digest) == 64 and all(c in '0123456789abcdef' for c in digest), 'Explicit lowercase manifest SHA-256')
    require(sha(folder / 'manifest.json') == digest, 'Pinned manifest')
    for name in read(folder / 'manifest.json'):
        path = PurePosixPath(name)
        require(not path.is_absolute() and '\\' not in name and ':' not in name and '..' not in path.parts,
                'Relative manifest path')
        require((folder / name).resolve().is_relative_to(folder.resolve()), 'Manifest path inside archive')
    require(inventory(folder) == read(folder / 'manifest.json'), 'Exact complete inventory')


def schedule():
    modes = ['busy', 'sleep', 'competition']
    return [dict(index=i, profile=profile, mode=modes[(turn+i) % 3])
            for i in range(7) for profile in (list(PROFILES) if i % 2 == 0 else list(reversed(PROFILES)))
            for turn in range(3)]


def policy():
    return dict(format='FSEX247A', profiles={n: list(v) for n, v in PROFILES.items()}, group=0, mask=4,
                boost_disabled=1, single_group_only=True, milliseconds=300, sleep_ms=200,
                sleep_signed_gap_min_ms=100, competition_cpu_min_ms=50, schedule=schedule(),
                no_retry=True, no_filter=True, compiler_qualification=False, cycle_time_conversion=False)


def settings(value):
    require(set(value) == {'class', 'relative_priority', 'boost_disabled', 'affinity', 'process_mask', 'system_mask', 'groups'},
            'Complete settings fields')
    affinity = value['affinity']
    require(set(affinity) == {'mask', 'group', 'reserved'} and affinity['reserved'] == [0, 0, 0], 'Affinity ABI')
    require(value['groups'] == 1 and affinity['group'] == 0 and 0 < affinity['mask'] < 2**64 and
            affinity['mask'] & value['process_mask'] == affinity['mask'] and
            value['process_mask'] & value['system_mask'] == value['process_mask'] and
            value['process_mask'] & 4 == 4 and 0 < value['system_mask'] < 2**64, 'Single group and allowed affinity')
    require(value['class'] in [0x40, 0x4000, 0x20, 0x8000, 0x80] and
            value['relative_priority'] in [-15, -2, -1, 0, 1, 2, 15] and value['boost_disabled'] in [0, 1],
            'Ordinary configured execution settings')


def thread_record(row, profile, launch, frequency, worker=False):
    require(set(row) == set(PHASES) | {'steps', 'checksum'}, 'Complete thread record')
    require(isinstance(row['steps'], int) and row['steps'] > 0 and 0 <= row['checksum'] < 2**64, 'Actual busy work')
    # Every step applies the same affine u64 recurrence 256 times. This checks
    # retained work independently without replaying hundreds of millions of iterations.
    def compose(a, b):
        return (a[0]*b[0] % 2**64, (a[0]*b[1]+a[1]) % 2**64)
    result, power, count = (1, 0), (6364136223846793005, 1), row['steps']*256
    while count:
        if count & 1:
            result = compose(power, result)
        power = compose(power, power)
        count >>= 1
    require(row['checksum'] == (result[0]+result[1]) % 2**64, 'Complete busy-work checksum')
    first = row['original']
    start_utc, end_utc = [datetime.datetime.fromisoformat(launch[k]).timestamp() for k in ['started_utc', 'completed_utc']]
    require(start_utc < end_utc, 'Positive launch window')
    last = None
    for phase in PHASES:
        snap = row[phase]
        require(set(snap) == {'qpc', 'pid', 'tid', 'processor', 'settings', 'thread_times', 'process_times', 'cycles'},
                'Complete raw snapshot fields')
        require(snap['pid'] == launch['pid'] == first['pid'] and snap['pid'] > 0 and snap['tid'] == first['tid'] > 0,
                'Actual PID and stable thread')
        require(len(snap['qpc']) == 2 and 0 < snap['qpc'][0] <= snap['qpc'][1] and
                (last is None or last['qpc'][1] <= snap['qpc'][0]), 'Ordered bracketed snapshot QPC')
        require(isinstance(snap['cycles'], int) and snap['cycles'] >= 0, 'Raw thread cycles')
        settings(snap['settings'])
        require(len(snap['processor']) == 2 and snap['processor'][0] == 0 and
                0 <= snap['processor'][1] < 64 and snap['settings']['affinity']['mask'] & (1 << snap['processor'][1]),
                'Observed processor belongs to affinity')
        for field in ['thread_times', 'process_times']:
            times = snap[field]
            # ExitTime for a running process/thread is undefined by Win32.
            # Retain the raw u64 field; never infer liveness or timing from it.
            require(len(times) == 4 and all(isinstance(t, int) and 0 <= t < 2**64 for t in times),
                    'Raw live FILETIME counters')
            created = times[0] / 10000000 - 11644473600
            require(start_utc-.2 <= created <= end_utc, 'Creation belongs to actual launch')
            if last:
                require(times[0] == last[field][0] and all(times[k] >= last[field][k] for k in [2, 3]),
                        'Stable creation and monotone CPU counters')
        if last:
            require(snap['cycles'] >= last['cycles'], 'Monotone raw thread cycles')
        if phase in ['applied', 'start', 'end']:
            require((snap['settings']['class'], snap['settings']['relative_priority'], snap['settings']['boost_disabled']) ==
                    (*PROFILES[profile], 1) and snap['settings']['affinity']['mask'] == 4 and snap['processor'] == [0, 2],
                    'Actual requested settings and CPU2')
            require(snap['settings'] == row['applied']['settings'], 'Settings retained over complete window')
        require(all(snap['settings'][k] == first['settings'][k] for k in ['process_mask', 'system_mask', 'groups']),
                'Process affinity unchanged')
        last = snap
    require(row['restored']['settings'] == first['settings'], 'Complete configuration restored')
    if worker:
        require(all(row[p]['settings']['class'] == PROFILES[profile][0] for p in PHASES), 'Worker leaves process class alone')
    a, b = row['start'], row['end']
    wall = (b['qpc'][0]-a['qpc'][1])/frequency*1000
    cpu = sum(b['thread_times'][k]-a['thread_times'][k] for k in [2, 3])/10000
    require(wall > 0 and b['cycles'] > a['cycles'], 'Positive work window and cycle progress')
    return dict(wall_ms=wall, thread_ms=cpu, signed_wall_minus_thread_ms=wall-cpu,
                raw_cycle_delta=b['cycles']-a['cycles'], steps=row['steps'], tid=first['tid'])


def validate(value, expected, launch):
    require(set(value) == {'format', 'profile', 'mode', 'index', 'frequency', 'duration_ms', 'sleep_ms', 'main', 'worker'},
            'Complete control record')
    require(value['format'] == 'FSEX247A' and all(value[k] == v for k, v in expected.items()), 'Exact prospective control')
    require(value['profile'] in PROFILES and value['mode'] in ['busy', 'sleep', 'competition'] and
            value['index'] in range(7) and value['frequency'] > 0 and value['duration_ms'] == 300 and
            value['sleep_ms'] == (200 if value['mode'] == 'sleep' else 0), 'Fixed profile, control and duration')
    main = thread_record(value['main'], value['profile'], launch, value['frequency'])
    require(main['wall_ms'] >= 300, 'Complete minimum 300ms main window')
    failures = []
    worker = None
    if value['mode'] == 'competition':
        worker = thread_record(value['worker'], value['profile'], launch, value['frequency'], worker=True)
        require(worker['tid'] != main['tid'], 'Distinct actual worker thread')
        w, m = value['worker'], value['main']
        require(w['applied']['qpc'][1] <= m['start']['qpc'][0] and
                m['start']['qpc'][1] <= w['start']['qpc'][0] < m['end']['qpc'][0] and
                m['end']['qpc'][1] <= w['end']['qpc'][0] and
                w['restored']['qpc'][1] <= m['restored']['qpc'][0], 'Actual ready, overlapping work, stop, join and restoration order')
        require(all(w[p]['process_times'][0] == m[p]['process_times'][0] for p in PHASES), 'Shared actual process creation')
        if min(main['thread_ms'], worker['thread_ms']) < 50:
            failures.append('competition: both actual threads require at least 50ms accounted CPU')
    else:
        require(value['worker'] is None, 'No undeclared worker')
    if value['mode'] == 'sleep' and main['signed_wall_minus_thread_ms'] < 100:
        failures.append('sleep: signed wall minus accounted CPU requires at least 100ms')
    return dict(**expected, main=main, worker=worker, failures=failures)


def command(args, folder, name):
    with (folder / (name+'.log')).open('xb') as log:
        completed = subprocess.run(list(map(str, args)), stdout=log, stderr=subprocess.STDOUT, cwd=ROOT)
    save(folder / (name+'.json'), dict(command=list(map(str, args)), exit_code=completed.returncode))
    require(completed.returncode == 0, 'Command failed; preserve '+name)


def prepare(folder):
    require(platform.system() == 'Windows', 'Native Windows controls only')
    require(not subprocess.check_output(['git', 'status', '--porcelain', '--', str(HERE)], cwd=ROOT).strip(),
            'Commit prospective sources before controls')
    folder.mkdir(parents=True, exist_ok=False)
    frozen = folder / 'source'
    frozen.mkdir()
    for name in SOURCES:
        shutil.copy2(HERE / name, frozen / name)
    compiler = Path(subprocess.check_output(['rustup', 'which', 'rustc'], text=True).strip())
    version = subprocess.check_output([str(compiler), '-vV'], text=True)
    require('host: x86_64-pc-windows-msvc' in version, 'Explicit Windows x64 MSVC Rust toolchain')
    save(folder / 'plan.json', dict(policy=policy(), sources=sources(), compiler_path=str(compiler),
         compiler_sha256=sha(compiler), rustc_version=version, platform=platform.platform(),
         revision=subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip()))
    flags = ['--edition=2024', '--target', 'x86_64-pc-windows-msvc', '-D', 'warnings',
             '-C', 'opt-level=3', '-C', 'codegen-units=1', '-C', 'target-cpu=x86-64']
    command([compiler, frozen / 'observer.rs', *flags, '-C', 'panic=abort', '-o', folder / 'observer.exe'], folder, 'build')
    command([compiler, '--test', frozen / 'execution.rs', *flags, '-o', folder / 'abi-tests.exe'], folder, 'build-tests')
    command([folder / 'abi-tests.exe'], folder, 'abi-tests')
    require(sources() == read(folder / 'plan.json')['sources'], 'Unchanged build sources')
    save(folder / 'manifest.json', inventory(folder))
    print(sha(folder / 'manifest.json'), flush=True)


def prepared(folder, digest, match_current=True):
    pinned(folder, digest)
    plan = read(folder / 'plan.json')
    require(plan['policy'] == policy() and set(plan['sources']) == set(SOURCES) and
            all(sha(folder / 'source' / n) == d for n, d in plan['sources'].items()), 'Exact frozen prepared protocol')
    if match_current:
        require(plan['sources'] == sources(), 'Exact current sources before native execution')
    return plan


def run(preparation, folder, digest):
    prepared(preparation, digest)
    folder.mkdir(parents=True, exist_ok=False)
    shutil.copytree(preparation, folder / 'prepared')
    save(folder / 'plan.json', dict(policy=policy(), prepared_sha256=digest, recorded_directory=str(folder)))
    for number, item in enumerate(schedule()):
        args = [folder / 'prepared/observer.exe', item['profile'], item['mode'], item['index']]
        start = datetime.datetime.now(datetime.timezone.utc).isoformat()
        tick = time.perf_counter()
        with (folder / f'{number}.json').open('xb') as output, (folder / f'{number}.log').open('xb') as errors:
            process = subprocess.Popen(list(map(str, args)), cwd=ROOT, stdout=output, stderr=errors)
            code = process.wait()
        save(folder / f'{number}.launch.json', dict(command=list(map(str, args)), pid=process.pid, exit_code=code,
             started_utc=start, completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(), seconds=time.perf_counter()-tick))
        # Structural/control failures are collected at the end; never retry a process.
        print('Completed observer control', number, item, 'exit', code, flush=True)
    require(sources() == read(preparation / 'plan.json')['sources'], 'Unchanged run sources')
    save(folder / 'manifest.json', inventory(folder))
    print('batch_manifest_sha256', sha(folder / 'manifest.json'), flush=True)


def verify(folder, digest):
    pinned(folder, digest)
    plan = read(folder / 'plan.json')
    require(plan['policy'] == policy(), 'Unchanged prospective policy')
    # Explicit pins authenticate the original frozen build. Read-only replay
    # need not pretend the current reader was an input to that earlier build.
    prepared(folder / 'prepared', plan['prepared_sha256'], match_current=False)
    rows, failures, pids, prior = [], [], set(), None
    recorded = Path(plan['recorded_directory'])
    for number, item in enumerate(schedule()):
        launch = read(folder / f'{number}.launch.json')
        require(launch['command'] == list(map(str, [recorded / 'prepared/observer.exe', item['profile'], item['mode'], item['index']])),
                'Exact actual invocation')
        begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc', 'completed_utc']]
        require(begin < end and (prior is None or prior <= begin) and launch['seconds'] > 0 and
                launch['pid'] > 0 and launch['pid'] not in pids, 'Sequential independent actual processes')
        pids.add(launch['pid'])
        prior = end
        if launch['exit_code'] != 0:
            failures.append(dict(process=number, reason='Native process failed; raw stdout/stderr retained', **item))
            continue
        row = validate(read(folder / f'{number}.json'), item, launch)
        rows.append(row)
        failures.extend(dict(process=number, reason=f, **item) for f in row['failures'])
    return dict(kind='execution-observation-controls-only', eligible=False, adopted=False,
                compiler_sampling=False, processes=42, valid_records=len(rows), controls_passed=not failures,
                failures=failures, rows=rows)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['prepare', 'run', 'verify'])
    parser.add_argument('paths', type=Path, nargs='+')
    parser.add_argument('--manifest-sha256')
    args = parser.parse_args()
    paths = [p.resolve() for p in args.paths]
    if args.action == 'prepare':
        require(len(paths) == 1 and args.manifest_sha256 is None, 'prepare <new-directory>')
        prepare(paths[0])
    else:
        require(args.manifest_sha256 is not None, 'Explicit independently recorded manifest digest required')
        if args.action == 'run':
            require(len(paths) == 2, 'run <prepared> <new-batch> --manifest-sha256 <prepared-digest>')
            run(*paths, args.manifest_sha256)
        else:
            require(len(paths) == 1, 'verify <batch> --manifest-sha256 <batch-digest>')
            print(json.dumps(verify(paths[0], args.manifest_sha256), ensure_ascii=False, indent=2))
