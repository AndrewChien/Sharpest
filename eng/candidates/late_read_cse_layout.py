"""Prepare and preflight the committed temporal-layout protocol.

Complete historical replay needs the pinned round318 plan and round315
preparation with their external provenance restored. No formal runner yet.
"""
import argparse
from collections import defaultdict
import datetime
import json
from pathlib import Path
import shutil
import subprocess
import time

import late_read_cse_precision as X
import late_read_cse_layout_plan as Q
import late_read_cse_layout_read as R

ROOT, B, M, T, O = X.ROOT, X.B, X.M, X.T, X.O
need, read, digest, save = X.need, X.read, X.digest, X.save
PLAN_PIN = 'b1133cce5f9c3f071e0315dc321c4ee4f2b3e4798d0adbedf410102eddcea98f'
LEGACY_PIN = 'a725869fdc1c1c32ba02bf08ce9b7631d1d810eebf3e5b5de5ff2701371897f7'
SOURCES = list(dict.fromkeys(X.SOURCES+['eng/candidates/'+n for n in Q.SOURCES]+[
    'eng/candidates/late_read_cse_layout.py', 'eng/candidates/late_read_cse_layout_read.py',
    'eng/candidates/test_late_read_cse_layout.py']))


def same(actual, expected, message):
    need(R.encoded(actual) == R.encoded(expected), message)


def policy():
    return dict(kind='late-read-cse-temporal-layout-preflight', revision=1, format='SEQT0318', footer='ENDT0318',
        prospective_plan_sha256=PLAN_PIN, legacy_prepared_sha256=LEGACY_PIN, prospective=Q.policy(),
        carrier='One derived host for both layouts. Precompute 25920 four-u32 coordinates before warmups, '
            '414720 final payload bytes plus vector/allocator costs. Both paths use two equal-capacity vectors while constructing '
            'the schedule; the temporary original vector is dropped before warmups. Generation work differs by layout. '
            'Preserve actual batch calls, complete result checks, snapshots and restoration.',
        preflight='Exactly84 successes:seven indices,two layouts,two profiles,three implementations. '
            '128 logical calls,all six stages/twelve samples,no warmups. Two wrong expectations and one invalid profile '
            'per treatment,18 negatives. No retry or formal native timing.',
        storage='Raw binary streams retain every coordinate,result,guard and snapshot. JSON summaries omit duplicate '
            'raw rows/times and pin each stream by SHA-256; verification fully reparses all streams.',
        followup='A formal runner still requires implementation and validation before the separately committed clean-worktree '
            'entry:42 fresh guarded complete checks,six negatives,then the unique42-process batch under the round318 protocol.',
        scope='Preflight only;no new language tests,calibration pass,candidate gate,adoption,production change, '
            'Sharpest/Rust speed ratio,whole-language,process-memory,GC or compilation-speed acceptance.')


def host_source(raw):
    raw = X.host_source(raw)
    coordinates = b'''fn coordinates(index:u32,layout:&str)->Vec<[u32;4]> {
    let mut state=SEED+index;let mut original=Vec::with_capacity(25920);
    for pair in 0..6 {for ci in shuffled(CASES,&mut state){for block in 0..BLOCKS {
        let order=orders(index,ci)[(pair+block)%BLOCKS];for mirror in 0..2 {
            let mut sides=order;if mirror==1{sides.reverse();}for side in sides {
                original.push([ci as u32,(pair*2+mirror) as u32,block as u32,side as u32]);
            }
        }
    }}}
    let mut result=Vec::with_capacity(original.len());
    if layout=="sweep" {result.extend_from_slice(&original);}else{
        let mut seen=[false;CASES];for row in &original {let ci=row[0] as usize;if !seen[ci] {
            seen[ci]=true;result.extend(original.iter().filter(|r|r[0]==row[0]).copied());
        }}
    }
    assert_eq!(result.len(),25920);result
}
'''
    start = raw.index(b'    let mut state=SEED+index;let mut rows=0u32;')
    body = raw.index(b'            let c=&cases[ci];', start)
    end = raw.index(b'    assert!(cases==inputs', body)
    need(raw[end-16:end].rstrip().endswith(b'}}}}'), 'Exact original four-loop suffix')
    before = raw[start:body]
    after = raw[body:end]
    need(after.count(b'    }}}}') == 1 and after.count(b'        }\n') == 1, 'Exact original layout loop boundaries')
    raw = raw[:start]+b'    let mut rows=0u32;\n    for &[ci,sample,block,side] in &schedule {\n'+\
        b'        let (ci,block,side)=(ci as usize,block as usize,side as usize);\n'+\
        after.replace(b'(pair*2+mirror) as i32', b'sample as i32').replace(b'        }\n    }}}}', b'    }')+raw[end:]
    need(before.count(b'for pair') == 1, 'One replaced original coordinate generator')
    changes = [
        (b'#[derive(PartialEq,Eq)]', coordinates+b'#[derive(PartialEq,Eq)]'),
        (b'assert_eq!(args.len(),18)', b'assert_eq!(args.len(),19)'),
        (b'let profile=execution::profile', b'let layout=args[18].as_str();assert!(matches!(layout,"sweep"|"cluster"),"Expected sweep or cluster layout");\n    let profile=execution::profile'),
        (b'let samples=if testing{2}else{12};', b'let samples=12;'),
        (b'    for c in &cases {let calls=', b'    let schedule=coordinates(index,layout);\n    for c in &cases {let calls='),
        (b'SEQP0315', R.HEADER), (b'ENDP0315', R.FOOTER),
        (b'\\"CalibrationMultiplier\\":8,', b'\\"Layout\\":{},\\"Schedule\\":{},\\"ScheduleRows\\":{},\\"ScheduleBytes\\":{},\\"CalibrationMultiplier\\":8,'),
        (b'start,output.len()*4,previous', b'start,js(layout),schedule.as_ptr() as usize,schedule.len(),schedule.len()*mem::size_of::<[u32;4]>(),output.len()*4,previous')]
    for before, after in changes:
        need(raw.count(before) == 1, 'Exact frozen temporal-layout host anchor')
        raw = raw.replace(before, after)
    return raw


def build_args(compiler, folder):
    args = X.build_args(compiler, folder)
    args[args.index('--crate-name')+1] = 'sequence_temporal_layout_host'
    return args


def planning(folder, pin):
    need(pin == PLAN_PIN, 'Only the committed complete temporal-layout plan')
    result = Q.verify(folder, pin)
    need(result['calibration_executed'] is False and result['candidate_gate'] is False, 'Planning grants no qualification')
    for layout in R.LAYOUTS:
        for index in range(7):
            same(R.sequence(index, layout), main_sequence(index, layout), 'Independent complete temporal coordinate generation')
            Q.parse((folder/'schedules'/f'{layout}-{index}.bin').read_bytes(), index, layout)
    return result


def main_sequence(index, layout):
    rows = list(B.sequence(index, False))
    ranks = {ci: at for at, ci in enumerate(dict.fromkeys(r[0] for r in rows))}
    return rows if layout == 'sweep' else sorted(rows, key=lambda row: ranks[row[0]])


def prepare(source, legacy, folder, pin):
    need(not folder.exists(), 'New temporal preparation; preserve previous attempts')
    planning(source, pin)
    original = X.prepared(legacy, LEGACY_PIN, False)
    need(all(digest(ROOT/n) == digest(legacy/'source'/n) for n in X.SOURCES), 'Original calibration dependencies unchanged')
    need(all(digest(ROOT/n) == value for n, value in original['production'].items()), 'Validated production unchanged')
    folder.mkdir(parents=True, exist_ok=False)
    shutil.copytree(source, folder/'planning')
    for name in SOURCES:
        target = folder/'source'/name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT/name, target)
    for name in [X.C.HOST, X.C.EXECUTION]:
        target = folder/'generated'/name
        target.parent.mkdir(parents=True, exist_ok=True)
        raw = (folder/'source'/name).read_bytes()
        target.write_bytes(host_source(raw) if name == X.C.HOST else raw)
    shutil.copy2(source/'inputs.bin', folder/'generated/eng/candidates/precision-inputs.bin')
    (folder/'build').mkdir()
    plan = dict(policy=policy(), recorded_directory=str(folder), legacy_directory=str(legacy),
        sources=M.source_map(folder/'source'), production=original['production'], compiler=original['compiler'],
        compiler_sha256=original['compiler_sha256'], planning_report_sha256=digest(source/'report.json'))
    need(digest(Path(plan['compiler'])) == plan['compiler_sha256'], 'Same actual native compiler')
    save(folder/'plan.json', plan)
    B.S.command(folder, build_args(plan['compiler'], folder), 'host-build.log')
    need(digest(Path(plan['compiler'])) == plan['compiler_sha256'], 'Native compiler unchanged after build')
    for impl in R.IMPLEMENTATIONS:
        inputs = folder/'inputs'/impl
        inputs.mkdir(parents=True)
        shutil.copy2(folder/'build/host.exe', inputs/'host.exe')
        for name in sorted(set(R.files(impl))):
            shutil.copy2(legacy/'inputs'/impl/name, inputs/name)
        for name in ['inputs.bin', 'wrong.bin']:
            shutil.copy2(source/name, inputs/name)
    save(folder/'manifest.json', Q.inventory(folder))
    prepared(folder, digest(folder/'manifest.json'))
    print('prepared_manifest_sha256', digest(folder/'manifest.json'), flush=True)


def prepared(folder, pin, current=True):
    R.A.inventory(folder, pin)
    plan = read(folder/'plan.json')
    same(plan['policy'], policy(), 'Exact temporal-layout execution protocol')
    same(plan['sources'], M.source_map(folder/'source'), 'Frozen complete temporal sources')
    need(set(plan['sources']) == set(SOURCES), 'Exact temporal source population')
    if current:
        need(all(digest(ROOT/n) == value for n, value in plan['sources'].items()), 'Current sources match temporal preparation')
        need(all(digest(ROOT/n) == value for n, value in plan['production'].items()), 'Current validated production unchanged')
    planning(folder/'planning', PLAN_PIN)
    need(plan['planning_report_sha256'] == digest(folder/'planning/report.json'), 'Committed planning report identity')
    legacy = Path(plan['legacy_directory'])
    original = X.prepared(legacy, LEGACY_PIN, False)
    same(plan['production'], original['production'], 'Same complete semantic/resource provenance')
    need(all(plan[k] == original[k] for k in ['compiler', 'compiler_sha256']), 'Original actual compiler identity')
    need(all(digest(folder/'source'/n) == digest(legacy/'source'/n) for n in X.SOURCES), 'Unchanged prior calibration dependencies')
    need(M.source_map(folder/'generated') == {X.C.HOST: digest(folder/'generated'/X.C.HOST),
        X.C.EXECUTION: digest(folder/'generated'/X.C.EXECUTION),
        'eng/candidates/precision-inputs.bin': digest(folder/'generated/eng/candidates/precision-inputs.bin')}, 'Only declared generated host files')
    need((folder/'generated'/X.C.HOST).read_bytes() == host_source((folder/'source'/X.C.HOST).read_bytes()) and
        (folder/'generated'/X.C.EXECUTION).read_bytes() == (folder/'source'/X.C.EXECUTION).read_bytes() and
        (folder/'generated/eng/candidates/precision-inputs.bin').read_bytes() == R.bundle(), 'Exact derived host, observer and fixed input')
    command = read(folder/'host-build.log.command.json')
    need(command['command'] == build_args(plan['compiler'], Path(plan['recorded_directory'])) and command['exit_code'] == 0 and
        command['pid'] > 0, 'Actual temporal host build')
    for impl in R.IMPLEMENTATIONS:
        inputs = folder/'inputs'/impl
        need(set(p.name for p in inputs.iterdir()) == {'host.exe', 'inputs.bin', 'wrong.bin', *R.files(impl)} and
            digest(inputs/'host.exe') == digest(folder/'build/host.exe'), 'Only common host and selected implementation')
        need(all(digest(inputs/n) == digest(legacy/'inputs'/impl/n) for n in set(R.files(impl))), 'Exact validated ordinary ABI libraries')
        need(all((inputs/n).read_bytes() == R.bundle(wrong) for n, wrong in [('inputs.bin', False), ('wrong.bin', True)]), 'Exact fixed input bytes')
    return plan


def check_order():
    return [(i, profile, row['implementation'], row['layout']) for i in range(7)
        for profile in (list(O.PROFILES) if i % 2 == 0 else list(reversed(O.PROFILES))) for row in Q.launch_order(i)]


def invoke(inputs, impl, layout, index, profile, path, wrong=False):
    args = R.arguments(inputs, index, 'check', path, profile, impl, layout, wrong)
    before = R.inventory(inputs)
    started = datetime.datetime.now(datetime.timezone.utc).isoformat()
    tick, qpc = time.perf_counter(), T.qpc()
    with path.with_suffix('.log').open('xb') as log:
        process = subprocess.Popen(args, stdout=log, stderr=subprocess.STDOUT, cwd=ROOT)
        code = process.wait()
    launch = dict(index=index, layout=layout, profile=profile, command=args, pid=process.pid, exit_code=code,
        started_utc=started, completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
        elapsed_seconds=time.perf_counter()-tick, qpc_before=qpc, qpc_after=T.qpc(), frequency=T.frequency(),
        inputs_before=before, inputs_after=R.inventory(inputs))
    save(path.with_suffix('.launch.json'), launch)
    need(before == launch['inputs_after'], 'Stable actual temporal inputs')
    need(code != 0 if wrong or profile not in O.PROFILES else code == 0, 'Temporal process failed; preserve without retry')
    return launch


def negative(folder, recorded, impl, layout, profile, wrong=True):
    path = folder/('wrong-'+profile+'.bin' if wrong else 'invalid.bin')
    launch = read(path.with_suffix('.launch.json'))
    need(launch['command'] == R.arguments(recorded/'prepared/inputs', 0, 'check', recorded/path.name, profile, impl, layout, wrong) and
        launch['index'] == 0 and launch['layout'] == layout and launch['profile'] == profile and launch['pid'] > 0 and
        launch['exit_code'] != 0 and launch['inputs_before'] == launch['inputs_after'] == R.inventory(folder/'prepared/inputs'),
        'Actual temporal negative invocation')
    message = 'Every logical result must match' if wrong else 'Expected normal or guarded profile'
    need(message in path.with_suffix('.log').read_text(encoding='utf-8', errors='replace'), 'Actual temporal refusal reason')
    need(path.exists() and R.FOOTER not in path.read_bytes() if wrong else not path.exists(), 'No successful temporal footer')
    return launch


def summary(process):
    return {k: v for k, v in process.items() if k not in ['rows', 'times', 'short_slices', 'short_windows']}


def collect(local, recorded, impl, layout, index, profile):
    path = local/f'check-{index}-{profile}.bin'
    launch = read(path.with_suffix('.launch.json'))
    process = R.parse(path, launch, recorded, index, profile, True, impl, layout)
    same([(r['case'], r['sample'], r['block'], r['side']) for r in process['rows']], main_sequence(index, layout),
        'Independent main coordinate reconstruction')
    ticks, calls = defaultdict(int), defaultdict(int)
    for r in process['rows']:
        key = r['case'], r['sample'], r['side']
        need(r['calls'] == B.portion(128, r['block']), 'Independent main check split budget')
        ticks[key] += r['finish']-r['start']
        calls[key] += r['calls']
    need(len(ticks) == 4320 and set(calls.values()) == {128} and process['times'] ==
        {key: value/process['metadata']['Frequency'] for key, value in ticks.items()}, 'Independent complete logical reconstruction')
    return summary(process), launch


def analyze(folder):
    plan = read(folder/'plan.json')
    same(plan['policy'], policy(), 'Explicit temporal preflight policy')
    need(plan['phase'] == 'preflight', 'Only temporal preflight; formal runner not supplied')
    prepared(folder/'prepared', plan['prepared_sha256'], False)
    recorded, last, identities = Path(plan['recorded_directory']), None, set()
    groups = {impl+'/'+layout: dict(checks=[], negative_processes=3) for impl in R.IMPLEMENTATIONS for layout in R.LAYOUTS}

    def chronology(launch):
        nonlocal last
        begin, end = [datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc', 'completed_utc']]
        need((last is None or last <= begin) and begin < end and launch['elapsed_seconds'] > 0 and
            0 < launch['qpc_before'] < launch['qpc_after'] and launch['frequency'] > 0, 'Sequential temporal launches and clocks')
        last = end

    for index, profile, impl, layout in check_order():
        local = folder/impl/layout
        need(R.inventory(local/'prepared/inputs') == R.inventory(folder/'prepared/inputs'/impl), 'Same prepared temporal inputs')
        process, launch = collect(local, recorded/impl/layout, impl, layout, index, profile)
        chronology(launch)
        identity = tuple(process['identity'])
        need(identity not in identities, 'Fresh temporal preflight process')
        identities.add(identity)
        groups[impl+'/'+layout]['checks'].append(process)
    for impl in R.IMPLEMENTATIONS:
        for layout in R.LAYOUTS:
            for profile in O.PROFILES:
                chronology(negative(folder/impl/layout, recorded/impl/layout, impl, layout, profile))
            chronology(negative(folder/impl/layout, recorded/impl/layout, impl, layout, 'realtime', False))
    for group in groups.values():
        group.update(check_processes=len(group['checks']), check_slices=sum(p['slices'] for p in group['checks']),
            check_results=sum(p['results'] for p in group['checks']), all_settings_restored=True)
        need((group['check_processes'], group['check_slices'], group['check_results']) == (14, 362880, 7741440),
            'Every temporal treatment complete')
    return dict(phase='preflight', kind=policy()['kind'], groups=groups, preflight_passed=True,
        check_processes=84, negative_processes=18, new_language_tests=0, calibration_executed=False, calibration_passed=False,
        candidate_gate=False, adopted=False, production_change=False, whole_language_acceptance=False)


def verify(folder, pin):
    R.A.inventory(folder, pin)
    result = analyze(folder)
    same(result, read(folder/'report.json'), 'Exact complete temporal preflight replay and scalar types')
    R.A.inventory(folder, pin)
    return result


def run(source, folder, pin):
    need(not folder.exists(), 'One new temporal preflight; preserve failures without retry')
    prepared(source, pin)
    folder.mkdir(parents=True, exist_ok=False)
    shutil.copytree(source, folder/'prepared')
    save(folder/'plan.json', dict(phase='preflight', policy=policy(), recorded_directory=str(folder), prepared_sha256=pin))
    T.snapshot(folder, 'before.json')
    for impl in R.IMPLEMENTATIONS:
        for layout in R.LAYOUTS:
            shutil.copytree(folder/'prepared/inputs'/impl, folder/impl/layout/'prepared/inputs')
    for index, profile, impl, layout in check_order():
        local = folder/impl/layout
        path = local/f'check-{index}-{profile}.bin'
        invoke(local/'prepared/inputs', impl, layout, index, profile, path)
        collect(local, local, impl, layout, index, profile)
        print('Completed temporal check', impl, layout, index, profile, flush=True)
    for impl in R.IMPLEMENTATIONS:
        for layout in R.LAYOUTS:
            local = folder/impl/layout
            for profile in O.PROFILES:
                invoke(local/'prepared/inputs', impl, layout, 0, profile, local/('wrong-'+profile+'.bin'), True)
                negative(local, local, impl, layout, profile)
            invoke(local/'prepared/inputs', impl, layout, 0, 'realtime', local/'invalid.bin')
            negative(local, local, impl, layout, 'realtime', False)
    T.snapshot(folder, 'after.json')
    prepared(source, pin)
    save(folder/'report.json', analyze(folder))
    save(folder/'manifest.json', Q.inventory(folder))
    print('preflight_manifest_sha256', digest(folder/'manifest.json'), flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['prepare', 'preflight', 'verify'])
    parser.add_argument('paths', nargs='+', type=Path)
    parser.add_argument('--manifest-sha256', required=True)
    args = parser.parse_args()
    paths = [p.resolve() for p in args.paths]
    need(len(paths) == (3 if args.action == 'prepare' else 1 if args.action == 'verify' else 2), 'Explicit pinned source(s) and new destination')
    if args.action == 'prepare':
        prepare(*paths, args.manifest_sha256)
    elif args.action == 'preflight':
        run(*paths, args.manifest_sha256)
    else:
        result = verify(paths[0], args.manifest_sha256)
        print(json.dumps({k: v for k, v in result.items() if k != 'groups'}, indent=2))
