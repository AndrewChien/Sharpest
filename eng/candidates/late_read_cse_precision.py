"""Prepare, preflight and replay the fixed eightfold CSE precision calibration.

Historical provenance is an explicit pinned external dependency, not copied into
each batch. Restore the full pilot and original preparation before replaying.
"""
import argparse
import datetime
import json
from pathlib import Path
import shutil
import subprocess

import late_read_cse_control as C
import late_read_cse_precision_plan as P
import late_read_cse_precision_read as R

B, M, T, O = C.B, C.M, C.T, C.O
ROOT = C.ROOT
need, read, digest, save = P.need, P.read, P.digest, P.save
PLAN_PIN = 'af5548728504e92343dba49daec055b7ac8901077cf689c7d9238c17024a6f68'
LEGACY_PIN = '71a26da3a4880322be889e40780ff8dde82a798b379e6512f5b745b93e127b35'
SOURCES = list(dict.fromkeys(C.SOURCES+['eng/candidates/'+n for n in P.SOURCES]+[
    'eng/candidates/late_read_cse_precision.py', 'eng/candidates/late_read_cse_precision_read.py',
    'eng/candidates/test_late_read_cse_precision.py']))


def same(actual, expected, message):
    need(R.encoded(actual) == R.encoded(expected), message)


def policy():
    return dict(kind='late-read-cse-fixed-precision-calibration', revision=1, format='SEQP0315', footer='ENDP0315',
        prospective_plan_sha256=PLAN_PIN, legacy_prepared_sha256=LEGACY_PIN, prospective=P.policy(),
        host='Derive the frozen six-role control host; change header/footer, validate the embedded fixed input (allow only the one-bit wrong expectation), and record multiplier/output bytes. Preserve the native batch loop, QPC, warmups, scheduling, result checks, observer and restoration.',
        reader='Dedicated new-format reader. Independent fixed cases, quotient/remainder budgets and schedule, actual PE exports, every result/guard, snapshots, original thresholds and restoration. No old/new format fallback.',
        preflight='Exactly 42 successes: all seven indices, normal and guarded, for each implementation; two wrong expectations and one invalid profile each (nine negatives). Checks use 128 calls, two samples and no warmups, never formal samples.',
        formal='Only after this protocol is committed, the worktree is clean and the complete preflight is frozen: 21 fresh guarded checks and three wrong expectations, then one group of seven timed processes per implementation in original interleaved order. Preserve failures; no automatic restart, extension, replacement or retry to pass.',
        criterion='All three groups must pass every original A/A endpoint and both short-window thresholds plus all execution/output checks. Passing establishes only this calibration batch feasibility. Candidate gates remain false; later candidate comparison requires a separate protocol and fresh samples.',
        provenance='The fixed planning package and legacy preparation retain their explicit pins. Full replays verify their external pilot/semantic/resource archives. Ordinary builds and portable models do not need those historical archives.',
        costs='Formal output buffer 8388640 bytes, 7 MiB larger than the old formal buffer; check buffer 544 bytes. No inference about program memory, reduced noise, power or future timings.',
        scope='Calibration only; no cross-implementation speed ratio, production change, candidate adoption, old qualification transfer, whole-language, process-memory, GC or compilation-speed acceptance.')


def host_source(raw):
    raw = C.host_source(raw)
    changes = [
        (b'assert!(r.is_empty());cases', b'assert!(r.is_empty());let mut fixed=*include_bytes!("precision-inputs.bin");'
            b'if bytes[20..24]!=fixed[20..24]{fixed[20]^=1;}assert_eq!(bytes.as_slice(),fixed.as_slice(),"Exact fixed calibration input");cases'),
        (b'SEQC0311', R.HEADER), (b'ENDC0311', R.FOOTER),
        (b'\\"Blocks\\":6,', b'\\"CalibrationMultiplier\\":8,\\"OutputBytes\\":{},\\"Blocks\\":6,'),
        (b'start,previous,warmups,samples', b'start,output.len()*4,previous,warmups,samples')]
    for before, after in changes:
        need(raw.count(before) == 1, 'Exact frozen calibration host anchor')
        raw = raw.replace(before, after)
    return raw


def build_args(compiler, folder):
    args = C.build_args(compiler, folder)
    args[args.index('--crate-name')+1] = 'sequence_precision_calibration_host'
    return args


def planning(folder, pin):
    need(pin == PLAN_PIN, 'Only the committed eightfold prospective plan')
    report = P.verify(folder, pin)
    expected = P.scaled_cases(M.cases(), 8)
    same(report['cases'], expected, 'Exact original tasks scaled before integer splitting')
    same(R.cases(), [{k: c[k] for k in M.cases()[0]} for c in expected], 'Independent calibration cases and oracle')
    need(all((folder/n).read_bytes() == R.bundle(wrong) for n, wrong in [('inputs.bin', False), ('wrong.bin', True)]),
        'Independent fixed calibration bundle')
    return report


def prepare(source, legacy, folder, pin):
    need(not folder.exists(), 'New calibration preparation; preserve previous attempts')
    proposal = planning(source, pin)
    original = C.prepared(legacy, LEGACY_PIN, False)
    need(all(digest(ROOT/n) == digest(legacy/'source'/n) for n in C.SOURCES), 'All original carrier and validation sources unchanged')
    production = read(legacy/'origin/validation.json')['production']
    need(all(digest(ROOT/n) == value for n, value in production.items()), 'Validated production src/tests unchanged')
    folder.mkdir(parents=True, exist_ok=False)
    shutil.copytree(source, folder/'planning')
    for name in SOURCES:
        target = folder/'source'/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT/name, target)
    for name in [C.HOST, C.EXECUTION]:
        target = folder/'generated'/name
        target.parent.mkdir(parents=True, exist_ok=True)
        raw = (folder/'source'/name).read_bytes()
        target.write_bytes(host_source(raw) if name == C.HOST else raw)
    shutil.copy2(source/'inputs.bin', folder/'generated/eng/candidates/precision-inputs.bin')
    (folder/'build').mkdir()
    plan = dict(policy=policy(), recorded_directory=str(folder), legacy_directory=str(legacy),
        sources=M.source_map(folder/'source'), production=production, compiler=original['compiler'],
        compiler_sha256=original['compiler_sha256'], schedules=[B.schedule_check(i) for i in range(7)],
        planning_report_sha256=digest(source/'report.json'), formal_result_checks=proposal['formal_result_checks'])
    need(digest(Path(plan['compiler'])) == plan['compiler_sha256'], 'Same actual native host compiler')
    save(folder/'plan.json', plan)
    B.S.command(folder, build_args(plan['compiler'], folder), 'host-build.log')
    need(digest(Path(plan['compiler'])) == plan['compiler_sha256'], 'Host compiler unchanged after build')
    for impl in M.MODULES:
        inputs = folder/'inputs'/impl
        inputs.mkdir(parents=True)
        shutil.copy2(folder/'build/host.exe', inputs/'host.exe')
        for name in sorted(set(R.files(impl))):
            shutil.copy2(legacy/'inputs'/impl/name, inputs/name)
        for name in ['inputs.bin', 'wrong.bin']:
            shutil.copy2(source/name, inputs/name)
    save(folder/'manifest.json', P.inventory(folder))
    prepared(folder, digest(folder/'manifest.json'))
    print('prepared_manifest_sha256', digest(folder/'manifest.json'), flush=True)


def prepared(folder, pin, current=True):
    R.A.inventory(folder, pin)
    plan = read(folder/'plan.json')
    same(plan['policy'], policy(), 'Exact fixed calibration execution protocol')
    same(plan['sources'], M.source_map(folder/'source'), 'Frozen complete calibration sources')
    need(set(plan['sources']) == set(SOURCES), 'Exact calibration source population')
    if current:
        need(all(digest(ROOT/n) == value for n, value in plan['sources'].items()), 'Current sources match frozen calibration protocol')
    proposal = planning(folder/'planning', PLAN_PIN)
    need(plan['planning_report_sha256'] == digest(folder/'planning/report.json') and
        plan['formal_result_checks'] == proposal['formal_result_checks'], 'Committed prospective input and work identity')
    legacy = Path(plan['legacy_directory'])
    original = C.prepared(legacy, LEGACY_PIN, False)
    same(plan['production'], read(legacy/'origin/validation.json')['production'], 'Same full semantic/resource provenance')
    if current:
        need(all(digest(ROOT/n) == value for n, value in plan['production'].items()), 'Current validated production unchanged')
    need(all(plan[k] == original[k] for k in ['compiler', 'compiler_sha256']), 'Original actual host compiler identity')
    same(plan['schedules'], [B.schedule_check(i) for i in range(7)], 'Original balanced full schedule')
    need(all(digest(folder/'source'/n) == digest(legacy/'source'/n) for n in C.SOURCES), 'Original control and validation dependencies unchanged')
    need((folder/'generated'/C.HOST).read_bytes() == host_source((folder/'source'/C.HOST).read_bytes()) and
        (folder/'generated'/C.EXECUTION).read_bytes() == (folder/'source'/C.EXECUTION).read_bytes() and
        (folder/'generated/eng/candidates/precision-inputs.bin').read_bytes() == R.bundle(), 'Only explicit new host and embedded fixed input')
    need(set(M.source_map(folder/'generated')) == {C.HOST, C.EXECUTION, 'eng/candidates/precision-inputs.bin'}, 'Only declared generated host files')
    command = read(folder/'host-build.log.command.json')
    need(command['command'] == build_args(plan['compiler'], Path(plan['recorded_directory'])) and
        command['exit_code'] == 0 and command['pid'] > 0, 'Actual fixed calibration host build')
    for impl in M.MODULES:
        inputs = folder/'inputs'/impl
        need(set(p.name for p in inputs.iterdir()) == {'host.exe', 'inputs.bin', 'wrong.bin', *R.files(impl)} and
            digest(inputs/'host.exe') == digest(folder/'build/host.exe'), 'Only fixed calibration host and implementation')
        need(all(digest(inputs/n) == digest(legacy/'inputs'/impl/n) for n in set(R.files(impl))), 'Exact validated ordinary ABI libraries')
        need(all((inputs/n).read_bytes() == R.bundle(wrong) for n, wrong in [('inputs.bin', False), ('wrong.bin', True)]),
            'Exact fixed calibration input bytes')
    return plan


def negative(folder, recorded, impl, profile, wrong=True):
    path = folder/('wrong-'+profile+'.bin' if wrong else 'invalid.bin')
    launch = read(path.with_suffix('.launch.json'))
    need(launch['command'] == R.arguments(recorded/'prepared/inputs', 0, 'check', recorded/path.name, profile, impl, wrong) and
        launch['index'] == 0 and launch['profile'] == profile and launch['pid'] > 0 and launch['exit_code'] != 0 and
        launch['inputs_before'] == launch['inputs_after'] == R.inventory(folder/'prepared/inputs'), 'Actual calibration negative invocation')
    message = 'Every logical result must match' if wrong else 'Expected normal or guarded profile'
    need(message in path.with_suffix('.log').read_text(encoding='utf-8', errors='replace'), 'Actual calibration refusal reason')
    need(path.exists() and R.FOOTER not in path.read_bytes() if wrong else not path.exists(), 'Refused before successful calibration footer')
    return launch


def analyze(folder):
    plan = read(folder/'plan.json')
    same(plan['policy'], policy(), 'Explicit fixed calibration phase policy')
    need(plan['phase'] in ['preflight', 'time'], 'Known calibration phase')
    timing = plan['phase'] == 'time'
    prepared(folder/'prepared', plan['prepared_sha256'], False)
    if timing:
        prior = verify(folder/'preflight', plan['preflight_sha256'])
        need(prior['phase'] == 'preflight' and prior['preflight_passed'] and
            read(folder/'preflight/plan.json')['prepared_sha256'] == plan['prepared_sha256'] and
            len(plan['protocol_commit']) == 40 and all(c in '0123456789abcdef' for c in plan['protocol_commit']),
            'Same complete frozen preflight and committed execution protocol')
    recorded, last, identities = Path(plan['recorded_directory']), None, set()
    checks, timed = {n: [] for n in M.MODULES}, {n: [] for n in M.MODULES}

    def chronology(launch):
        nonlocal last
        begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc', 'completed_utc']]
        need((last is None or last <= begin) and begin < end and launch['elapsed_seconds'] > 0 and
            0 < launch['qpc_before'] < launch['qpc_after'] and launch['frequency'] > 0, 'Sequential calibration launches and clocks')
        last = end

    def collect(index, profile, impl, checking):
        local = folder/impl
        name = f'check-{index}-{profile}.bin' if checking else f'time-{index}.bin'
        launch = read(local/Path(name).with_suffix('.launch.json'))
        chronology(launch)
        need(R.inventory(local/'prepared/inputs') == R.inventory(folder/'prepared/inputs'/impl), 'Same prepared actual calibration inputs')
        process = R.parse(local/name, launch, recorded/impl, index, profile, checking, impl)
        identity = tuple(process['identity'])
        need(identity not in identities, 'Fresh independent calibration process')
        identities.add(identity)
        need([(r['case'], r['sample'], r['block'], r['side']) for r in process['rows']] == list(B.sequence(index, checking)) and
            process['times'] == B.aggregate(process['rows'], R.cases(), checking, process['metadata']['Frequency']),
            'Independent main schedule and complete integer-budget reconstruction')
        return process

    for index, profile, impl in C.schedule(timing):
        checks[impl].append(collect(index, profile, impl, True))
    for impl in M.MODULES:
        for profile in (['guarded'] if timing else list(O.PROFILES)):
            chronology(negative(folder/impl, recorded/impl, impl, profile))
        if not timing:
            chronology(negative(folder/impl, recorded/impl, impl, 'realtime', False))
    if timing:
        for index, _, impl in C.schedule(True):
            timed[impl].append(collect(index, 'guarded', impl, False))
    strip = lambda p: {k: v for k, v in p.items() if k not in ['times', 'short_slices', 'short_windows']}
    report = dict(phase=plan['phase'], kind=policy()['kind'], new_language_tests=0, candidate_gate=False,
        adopted=False, production_change=False, whole_language_acceptance=False, preflight_passed=True,
        calibration_executed=timing, calibration_passed=False, implementations={})
    for impl in M.MODULES:
        group = dict(checks=[strip(p) for p in checks[impl]], check_processes=len(checks[impl]), negative_processes=1 if timing else 3,
            check_slices=sum(p['slices'] for p in checks[impl]), check_results=sum(p['results'] for p in checks[impl]), all_settings_restored=True)
        if timing:
            group.update(processes=[strip(p) for p in timed[impl]], timed_processes=7, diagnostic=C.diagnostic(timed[impl]))
        report['implementations'][impl] = group
    if timing:
        report['calibration_passed'] = all(not group['diagnostic'][key] for group in report['implementations'].values()
            for key in ['interval_failures', 'short_slices', 'short_windows'])
    return report


def verify(folder, pin):
    R.A.inventory(folder, pin)
    report = analyze(folder)
    same(report, read(folder/'report.json'), 'Exact read-only calibration replay including discrete JSON types')
    R.A.inventory(folder, pin)
    return report


def run(source, folder, pin, timing=False):
    need(not folder.exists(), 'One new calibration batch directory; preserve failures without retry')
    if timing:
        need(not subprocess.check_output(['git', 'status', '--porcelain'], cwd=ROOT), 'Committed clean protocol before one calibration batch')
        commit = subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip()
        prior = verify(source, pin)
        need(prior['phase'] == 'preflight' and prior['preflight_passed'], 'Complete frozen calibration preflight required')
        prep, prep_pin = source/'prepared', read(source/'plan.json')['prepared_sha256']
    else:
        prep, prep_pin = source, pin
    prepared(prep, prep_pin)
    folder.mkdir(parents=True, exist_ok=False)
    shutil.copytree(prep, folder/'prepared')
    plan = dict(phase='time' if timing else 'preflight', policy=policy(), recorded_directory=str(folder), prepared_sha256=prep_pin)
    if timing:
        shutil.copytree(source, folder/'preflight')
        plan.update(preflight_sha256=pin, protocol_commit=commit)
    save(folder/'plan.json', plan)
    T.snapshot(folder, 'before.json')
    for impl in M.MODULES:
        shutil.copytree(folder/'prepared/inputs'/impl, folder/impl/'prepared/inputs')
    for index, profile, impl in C.schedule(timing):
        path = folder/impl/f'check-{index}-{profile}.bin'
        launch = C.invoke(path.parent/'prepared/inputs', impl, index, profile, path)
        R.parse(path, launch, path.parent, index, profile, True, impl)
        print('Completed calibration check', impl, index, profile, flush=True)
    for impl in M.MODULES:
        for profile in (['guarded'] if timing else list(O.PROFILES)):
            C.invoke(folder/impl/'prepared/inputs', impl, 0, profile, folder/impl/('wrong-'+profile+'.bin'), True)
            negative(folder/impl, folder/impl, impl, profile)
        if not timing:
            C.invoke(folder/impl/'prepared/inputs', impl, 0, 'realtime', folder/impl/'invalid.bin')
            negative(folder/impl, folder/impl, impl, 'realtime', False)
    if timing:
        for index, _, impl in C.schedule(True):
            path = folder/impl/f'time-{index}.bin'
            launch = C.invoke(path.parent/'prepared/inputs', impl, index, 'guarded', path, timing=True)
            R.parse(path, launch, path.parent, index, 'guarded', False, impl)
            print('Completed calibration timed process', impl, index, flush=True)
    T.snapshot(folder, 'after.json')
    prepared(prep, prep_pin)
    save(folder/'report.json', analyze(folder))
    save(folder/'manifest.json', P.inventory(folder))
    print('calibration_manifest_sha256', digest(folder/'manifest.json'), flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['prepare', 'preflight', 'time', 'verify'])
    parser.add_argument('paths', nargs='+', type=Path)
    parser.add_argument('--manifest-sha256', required=True)
    args = parser.parse_args()
    paths = [p.resolve() for p in args.paths]
    need(len(paths) == (3 if args.action == 'prepare' else 1 if args.action == 'verify' else 2), 'Explicit pinned source(s) and new destination')
    if args.action == 'prepare':
        prepare(*paths, args.manifest_sha256)
    elif args.action == 'verify':
        report = verify(paths[0], args.manifest_sha256)
        print(json.dumps({k: v for k, v in report.items() if k != 'implementations'}, indent=2))
    else:
        run(*paths, args.manifest_sha256, timing=args.action == 'time')
