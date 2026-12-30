"""Portable fixed-calibration models; no historical archives or native execution."""
import copy
import datetime
import json
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

import late_read_cse_precision as X

R = X.R


def object_bytes(value):
    raw = R.encoded(value)
    return struct.pack('<I', len(raw))+raw


def fixture(folder):
    inputs = folder/'prepared/inputs'
    inputs.mkdir(parents=True)
    for name in ['host.exe', 'parent-lists.dll', 'parent-arrays.dll']:
        (inputs/name).write_bytes(b'portable model; PE parsing exercised separately by native preflight')
    for wrong, name in [(False, 'inputs.bin'), (True, 'wrong.bin')]:
        (inputs/name).write_bytes(R.bundle(wrong))
    creation = int((datetime.datetime(2026, 12, 31, tzinfo=datetime.timezone.utc).timestamp()+11644473600)*10**7)
    settings = dict(process_mask=255, system_mask=255, groups=[0], affinity=dict(mask=4, group=0, reserved=[0, 0, 0]),
        relative_priority=0, boost_disabled=1, **{'class': 0x20})

    def snapshot(tick, cycles):
        return dict(qpc=[tick, tick+1], pid=10, tid=11, processor=[0, 2], settings=copy.deepcopy(settings),
            thread_times=[creation, 0, 0, 0], process_times=[creation, 0, 0, 0], cycles=cycles)

    original, applied = snapshot(90, 0), snapshot(100, 1)
    pair = [dict(Base=10000, Path=str(inputs/'parent-lists.dll'), Exports=[10100, 10110]),
        dict(Base=20000, Path=str(inputs/'parent-arrays.dll'), Exports=[20120, 20130, 20140])]
    m = dict(Carrier='Native', Index=0, Testing=True, Warmups=0, Samples=2, Blocks=6, LoadOrder=list(range(6)), Clr=[0, 0, 0],
        Affinity=4, CalibrationMultiplier=8, OutputBytes=544, PID=10, TID=11, Creation=creation, Frequency=10**7, Start=110,
        PreviousAffinity=4, Host=str(inputs/'host.exe'), HostBase=30000, Loop=30100, Output=40000, Modules=[copy.deepcopy(pair) for _ in range(6)],
        Execution=dict(Profile='normal', Original=original, Applied=applied))
    data = bytearray(R.HEADER+object_bytes(m))
    row_offset = len(data)
    cases = R.cases()
    for ordinal, (ci, sample, block, side) in enumerate(R.B.schedule(0, True)):
        calls = 128*(block+1)//6-128*block//6
        tick = 200+ordinal*10
        data.extend(struct.pack('<5i4q2I', ci, sample, block, side, calls, tick+2, tick+3, 0, 0, 2, 2))
        data.extend(struct.pack('<IiI8i', 1, cases[ci]['expected'], calls, *([0x5A5A5A5A]*8)))
        data.extend(object_bytes(snapshot(tick, ordinal*2+2)))
        data.extend(object_bytes(snapshot(tick+4, ordinal*2+3)))
    footer_offset = len(data)
    data.extend(R.FOOTER+struct.pack('<IqQ', 4320, 50001, 4)+object_bytes(snapshot(50000, 10000)))
    path = folder/'check-0-normal.bin'
    path.write_bytes(data)
    launch = dict(index=0, profile='normal', command=R.arguments(inputs, 0, 'check', path, 'normal', 'parent'), exit_code=0,
        pid=10, started_utc='2026-12-31T00:00:00+00:00', completed_utc='2026-12-31T00:00:01+00:00', elapsed_seconds=1,
        qpc_before=1, qpc_after=1000000, frequency=10**7, inputs_before=R.inventory(inputs), inputs_after=R.inventory(inputs))
    return path, launch, data, m, row_offset, footer_offset


def pe_model(path):
    return [(100, 1000)], {name: 100+10*i for i, name in enumerate(['prefix', 'grow', 'full', 'spare', 'entries'])}


class PrecisionCalibrationTests(unittest.TestCase):
    def test_derivation_keeps_native_loop_warmups_schedule_and_observer(self):
        raw = (X.ROOT/X.C.HOST).read_bytes()
        control, derived = X.C.host_source(raw), X.host_source(raw)
        for begin, end in [(b'#[inline(never)]', b'fn main()'), (b'let mut output=', b'let entries='),
                           (b'let mut state=SEED+index;let mut rows=', b'let restored=guard.finish()')]:
            self.assertEqual(control[control.index(begin):control.index(end)], derived[derived.index(begin):derived.index(end)])
        self.assertIn(b'include_bytes!("precision-inputs.bin")', derived)
        self.assertIn(b'fixed[20]^=1', derived)
        self.assertIn(b'CalibrationMultiplier', derived)
        self.assertIn(b'output.len()*4', derived)
        for magic in [b'SEQR0297', b'ENDR0297', b'SEQC0311', b'ENDC0311']:
            self.assertNotIn(magic, derived)
        for bad in [derived, raw.replace(b'start,previous,warmups,samples', b'changed'), raw+b'SEQR0297']:
            with self.assertRaises(ValueError):
                X.host_source(bad)

    def test_all_independent_cases_bundles_and_split_budgets_match_committed_proposal(self):
        planned = X.P.scaled_cases(X.M.cases(), 8)
        self.assertEqual(R.cases(), [{k: c[k] for k in X.M.cases()[0]} for c in planned])
        for wrong in [False, True]:
            self.assertEqual(R.bundle(wrong), X.P.bundle(planned, wrong))
        self.assertEqual([i for i, (a, b) in enumerate(zip(R.bundle(), R.bundle(True))) if a != b], [20])
        self.assertEqual((max(c['calls'] for c in R.cases())+8)*4, 8388640)
        for total in [128]+[c['calls'] for c in R.cases()]:
            q, r = divmod(total, 6)
            self.assertEqual([q+((b+1)*r//6-b*r//6) for b in range(6)], [X.B.portion(total, b) for b in range(6)])
        self.assertNotEqual([X.B.portion(64, b)*8 for b in range(6)], [X.B.portion(512, b) for b in range(6)])

    def test_all_original_schedules_and_both_budget_modes_reconstruct_independently(self):
        cases = R.cases()
        for index in range(7):
            for checking in [False, True]:
                schedule = list(R.B.schedule(index, checking))
                self.assertEqual(schedule, list(X.B.sequence(index, checking)))
                records = [dict(case=ci, sample=s, block=b, side=k, calls=X.B.portion(128 if checking else cases[ci]['calls'], b),
                    start=100, finish=100+b+k+1) for ci, s, b, k in schedule]
                self.assertEqual(R.B.logical(records, cases, checking, 10**7), X.B.aggregate(records, cases, checking, 10**7))
                bad = copy.deepcopy(records)
                bad[0]['calls'] += 1
                with self.assertRaises(ValueError):
                    R.B.logical(bad, cases, checking, 10**7)

    def test_known_implementations_indices_and_fixed_mode_arguments(self):
        for impl in R.IMPLEMENTATIONS:
            args = R.arguments(Path('inputs'), 6, 'time', Path('time.bin'), 'guarded', impl)
            self.assertEqual(args, X.B.arguments(Path('inputs'), 6, 'time', Path('time.bin'), 'guarded', implementation=impl))
        for index, mode, impl in [(True, 'check', 'rust'), (7, 'time', 'rust'), (0, 'adaptive', 'rust'), (0, 'check', 'other')]:
            with self.assertRaises(ValueError):
                R.arguments(Path('in'), index, mode, Path('out'), 'normal', impl)

    def test_complete_portable_check_stream_and_actual_snapshot_contract(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(R.A, 'pe', side_effect=pe_model):
            folder = Path(tmp)
            path, launch, _, _, _, _ = fixture(folder)
            p = R.parse(path, launch, folder, 0, 'normal', True, 'parent')
            self.assertEqual((p['slices'], p['logical_windows'], p['results'], p['snapshots']), (4320, 720, 92160, 8643))
            self.assertEqual(p['times'], X.B.aggregate(p['rows'], R.cases(), True, 10**7))
            self.assertEqual((p['short_slices'], p['short_windows']), ([], []))

    def test_old_format_budget_output_guards_missing_footer_and_trailing_data_refused(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(R.A, 'pe', side_effect=pe_model):
            folder = Path(tmp)
            path, launch, raw, _, row, footer = fixture(folder)
            broken = []
            for magic in [b'SEQC0311', b'SEQR0297']:
                broken.append(magic+raw[8:])
            for offset in [row, row+16, row+64, row+72]:
                changed = bytearray(raw)
                changed[offset] ^= 1
                broken.append(changed)
            broken += [raw[:footer]+b'ENDC0311'+raw[footer+8:], raw[:-1], raw+b'x']
            for i, data in enumerate(broken):
                path.write_bytes(data)
                with self.subTest(i=i), self.assertRaises(ValueError):
                    R.parse(path, launch, folder, 0, 'normal', True, 'parent')

    def test_protocol_scalar_types_exports_settings_and_unscaled_inputs_refused(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(R.A, 'pe', side_effect=pe_model):
            folder = Path(tmp)
            path, launch, raw, meta, row, _ = fixture(folder)
            variants = []
            for key, value in [('CalibrationMultiplier', 8.0), ('OutputBytes', 8388640), ('Warmups', 2), ('Testing', 1)]:
                variants.append(dict(meta, **{key: value}))
            changed = copy.deepcopy(meta)
            for pair in changed['Modules']:
                pair[0]['Exports'][0] += 1
            variants.append(changed)
            changed = copy.deepcopy(meta)
            changed['Execution']['Applied']['settings']['class'] = 0x8000
            variants.append(changed)
            for i, m in enumerate(variants):
                path.write_bytes(R.HEADER+object_bytes(m)+raw[row:])
                with self.subTest(i=i), self.assertRaises(ValueError):
                    R.parse(path, launch, folder, 0, 'normal', True, 'parent')
            path.write_bytes(raw)
            (folder/'prepared/inputs/inputs.bin').write_bytes(X.M.bundle())
            launch['inputs_before'] = launch['inputs_after'] = R.inventory(folder/'prepared/inputs')
            with self.assertRaisesRegex(ValueError, 'Fixed eightfold input'):
                R.parse(path, launch, folder, 0, 'normal', True, 'parent')

    def test_report_comparison_refuses_json_numeric_type_changes(self):
        X.same({'ok': False, 'count': 0}, {'count': 0, 'ok': False}, 'same')
        for bad in [{'ok': 0, 'count': 0}, {'ok': False, 'count': 0.0}, {'ok': False}]:
            with self.assertRaises(ValueError):
                X.same(bad, {'ok': False, 'count': 0}, 'changed')

    def test_wrong_plan_and_existing_destination_refused_before_execution(self):
        with patch.object(X.P, 'verify', side_effect=AssertionError('must not import/replay')):
            with self.assertRaises(ValueError):
                X.planning(Path('missing'), '0'*64)
            with tempfile.TemporaryDirectory() as tmp, self.assertRaises(ValueError):
                X.prepare(Path('missing'), Path('missing'), Path(tmp), X.PLAN_PIN)
        with patch.object(X.subprocess, 'check_output', return_value=b'dirty'), patch.object(X, 'verify') as replay:
            with tempfile.TemporaryDirectory() as tmp, self.assertRaises(ValueError):
                X.run(Path('missing'), Path(tmp)/'batch', '0'*64, timing=True)
            replay.assert_not_called()

    def test_failed_native_launch_stops_without_retry_and_preserves_batch(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            prep = root/'prep'
            for impl in R.IMPLEMENTATIONS:
                (prep/'inputs'/impl).mkdir(parents=True)
            with patch.object(X, 'prepared'), patch.object(X.T, 'snapshot'), patch.object(X.C, 'invoke', side_effect=RuntimeError('stop')) as invoke:
                with self.assertRaisesRegex(RuntimeError, 'stop'):
                    X.run(prep, root/'batch', '0'*64)
                self.assertEqual(invoke.call_count, 1)
                self.assertTrue((root/'batch/plan.json').is_file())
                self.assertFalse((root/'batch/manifest.json').exists())

    def test_policy_keeps_fixed_scope_costs_and_no_candidate_qualification(self):
        p = X.policy()
        self.assertEqual(p['prospective'], X.P.policy())
        self.assertEqual((p['format'], p['footer']), ('SEQP0315', 'ENDP0315'))
        self.assertIn('42 successes', p['preflight'])
        self.assertIn('21 fresh guarded checks', p['formal'])
        self.assertIn('Candidate gates remain false', p['criterion'])
        self.assertIn('8388640', p['costs'])
        self.assertEqual(len(X.SOURCES), len(set(X.SOURCES)))

    def test_imports_never_execute_load_or_write(self):
        code = '''
import os, runpy, sys
sys.dont_write_bytecode = True
def audit(event, args):
    if event in {'ctypes.dlopen', 'subprocess.Popen', 'os.system'}:
        raise RuntimeError('Unexpected execution: '+event)
    if event == 'open':
        mode, flags = args[1:3]
        if (isinstance(mode, str) and any(c in mode for c in 'wax+')) or flags & (os.O_WRONLY|os.O_RDWR|os.O_CREAT|os.O_TRUNC|os.O_APPEND):
            raise RuntimeError('Unexpected write')
sys.addaudithook(audit)
sys.path.insert(0, SOURCE)
runpy.run_path(PATH)
print('read-only import passed')
'''.replace('SOURCE', repr(str(Path(X.__file__).parent)))
        for file in [X.__file__, R.__file__]:
            result = subprocess.run([sys.executable, '-B', '-X', 'utf8', '-c', code.replace('PATH', repr(file))], capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertEqual(result.stdout.strip(), 'read-only import passed')


if __name__ == '__main__':
    unittest.main()
