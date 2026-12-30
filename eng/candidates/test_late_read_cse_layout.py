"""Portable host/reader/preflight models; synthetic streams are not native evidence."""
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

import late_read_cse_layout as X

R = X.R


def object_bytes(value):
    raw = R.encoded(value)
    return struct.pack('<I', len(raw))+raw


def fixture(folder, index=0, layout='sweep', checking=True, profile='normal'):
    inputs = folder/'prepared/inputs'
    inputs.mkdir(parents=True)
    for name in ['host.exe', 'parent-lists.dll', 'parent-arrays.dll']:
        (inputs/name).write_bytes(b'portable synthetic PE model only')
    for wrong, name in [(False, 'inputs.bin'), (True, 'wrong.bin')]:
        (inputs/name).write_bytes(R.bundle(wrong))
    creation = int((datetime.datetime(2026, 12, 31, tzinfo=datetime.timezone.utc).timestamp()+11644473600)*10**7)
    settings = dict(process_mask=255, system_mask=255, groups=[0], affinity=dict(mask=4, group=0, reserved=[0, 0, 0]),
        relative_priority=0 if profile == 'normal' else 2, boost_disabled=1, **{'class': 0x20 if profile == 'normal' else 0x8000})

    def snapshot(tick, cycles):
        return dict(qpc=[tick, tick+1], pid=10, tid=11, processor=[0, 2], settings=copy.deepcopy(settings),
            thread_times=[creation, 0, 0, 0], process_times=[creation, 0, 0, 0], cycles=cycles)

    original, applied = snapshot(90, 0), snapshot(100, 1)
    pair = [dict(Base=10000, Path=str(inputs/'parent-lists.dll'), Exports=[10100, 10110]),
        dict(Base=20000, Path=str(inputs/'parent-arrays.dll'), Exports=[20120, 20130, 20140])]
    m = dict(Carrier='Native', Index=index, Testing=checking, Warmups=0 if checking else 2, Samples=12, Blocks=6,
        LoadOrder=[(index+j) % 6 for j in range(6)] if index < 6 else [5, 4, 3, 2, 1, 0], Clr=[0, 0, 0],
        Layout=layout, Schedule=50000, ScheduleRows=25920, ScheduleBytes=414720, Affinity=4,
        CalibrationMultiplier=8, OutputBytes=544 if checking else 8388640, PID=10, TID=11, Creation=creation,
        Frequency=10**7, Start=110, PreviousAffinity=4, Host=str(inputs/'host.exe'), HostBase=30000, Loop=30100,
        Output=40000, Modules=[copy.deepcopy(pair) for _ in range(6)], Execution=dict(Profile=profile, Original=original, Applied=applied))
    data = bytearray(R.HEADER+object_bytes(m))
    row_offset = len(data)
    cases = R.cases()
    for ordinal, (ci, sample, block, side) in enumerate(X.main_sequence(index, layout)):
        calls = X.B.portion(128 if checking else cases[ci]['calls'], block)
        tick = 200+ordinal*10
        data.extend(struct.pack('<5i4q2I', ci, sample, block, side, calls, tick+2, tick+3, 0, 0, 2, 2))
        data.extend(struct.pack('<IiI8i', 1, cases[ci]['expected'], calls, *([0x5A5A5A5A]*8)))
        data.extend(object_bytes(snapshot(tick, ordinal*2+2)))
        data.extend(object_bytes(snapshot(tick+4, ordinal*2+3)))
    footer_offset = len(data)
    data.extend(R.FOOTER+struct.pack('<IqQ', 25920, 500001, 4)+object_bytes(snapshot(500000, 100000)))
    path = folder/(f'check-{index}-{profile}.bin' if checking else f'time-{index}.bin')
    path.write_bytes(data)
    launch = dict(index=index, layout=layout, profile=profile, command=R.arguments(inputs, index, 'check' if checking else 'time',
        path, profile, 'parent', layout), exit_code=0, pid=10, started_utc='2026-12-31T00:00:00+00:00',
        completed_utc='2026-12-31T00:00:01+00:00', elapsed_seconds=1, qpc_before=1, qpc_after=1000000,
        frequency=10**7, inputs_before=R.inventory(inputs), inputs_after=R.inventory(inputs))
    return path, launch, data, m, row_offset, footer_offset


def pe_model(path):
    return [(100, 1000)], {name: 100+10*i for i, name in enumerate(['prefix', 'grow', 'full', 'spare', 'entries'])}


class TemporalLayoutTests(unittest.TestCase):
    def test_host_preserves_calls_warmups_observer_and_changes_only_declared_layout_contract(self):
        raw = (X.ROOT/X.X.C.HOST).read_bytes()
        old, new = X.X.host_source(raw), X.host_source(raw)
        for begin, end in [(b'#[inline(never)]', b'fn main()'), (b'    for c in &cases {let calls=', b'    let entries=')]:
            self.assertEqual(old[old.index(begin):old.index(end)], new[new.index(begin):new.index(end)])
        begin, end = b'            let c=&cases[ci];', b'    assert!(cases==inputs'
        body = old[old.index(begin):old.index(end)].replace(b'(pair*2+mirror) as i32', b'sample as i32').replace(b'        }\n    }}}}', b'    }')
        self.assertEqual(body, new[new.index(begin):new.index(end)])
        self.assertLess(new.index(b'let schedule=coordinates(index,layout);'), new.index(b'    for c in &cases {let calls='))
        self.assertIn(b'let mut result=Vec::with_capacity(original.len());', new)
        self.assertIn(b'let samples=12;', new)
        self.assertIn(b'Expected sweep or cluster layout', new)
        for magic in [b'SEQP0315', b'ENDP0315', b'SEQR0297', b'ENDR0297']:
            self.assertNotIn(magic, new)
        for bad in [new, raw.replace(b'let samples=if testing{2}else{12};', b'changed')]:
            with self.assertRaises(ValueError):
                X.host_source(bad)

    def test_all_fourteen_schedules_both_modes_and_input_bundles_match_plan(self):
        for index in range(7):
            for layout in R.LAYOUTS:
                expected = X.Q.schedule(index, layout)
                self.assertEqual(R.sequence(index, layout), expected)
                self.assertEqual(X.main_sequence(index, layout), expected)
        self.assertEqual(R.bundle(), X.Q.A.bundles()[0])
        self.assertEqual(R.bundle(True), X.Q.A.bundles()[1])

    def test_four_full_synthetic_streams_cover_both_layouts_modes_profiles_and_last_index(self):
        for index, layout, checking, profile in [(0, 'sweep', True, 'normal'), (6, 'cluster', True, 'guarded'),
                (6, 'sweep', False, 'guarded'), (0, 'cluster', False, 'normal')]:
            with tempfile.TemporaryDirectory() as tmp, patch.object(R.A, 'pe', side_effect=pe_model):
                folder = Path(tmp)
                path, launch, _, _, _, _ = fixture(folder, index, layout, checking, profile)
                p = R.parse(path, launch, folder, index, profile, checking, 'parent', layout)
                self.assertEqual((p['slices'], p['logical_windows'], p['results'], p['snapshots']),
                    (25920, 4320, 552960 if checking else 4776652224, 51843))
                self.assertEqual(len(p['stages']), 6)
                self.assertEqual(len(p['short_slices']), 0 if checking else 25920)
                self.assertEqual(len(p['short_windows']), 0 if checking else 4320)
                s = X.summary(p)
                self.assertNotIn('rows', s)
                self.assertNotIn('times', s)
                self.assertEqual(s['stream_sha256'], R.digest(path))

    def test_old_formats_coordinate_budget_result_guard_footer_and_trailing_corruption_refused(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(R.A, 'pe', side_effect=pe_model):
            folder = Path(tmp)
            path, launch, raw, _, row, footer = fixture(folder)
            broken = [b'SEQP0315'+raw[8:], b'SEQR0297'+raw[8:], raw[:footer]+b'ENDP0315'+raw[footer+8:], raw[:-1], raw+b'x']
            for offset in [row, row+4, row+16, row+64, row+72]:
                changed = bytearray(raw)
                changed[offset] ^= 1
                broken.append(changed)
            for i, data in enumerate(broken):
                path.write_bytes(data)
                with self.subTest(i=i), self.assertRaises(ValueError):
                    R.parse(path, launch, folder, 0, 'normal', True, 'parent', 'sweep')

    def test_layout_metadata_types_storage_exports_settings_and_actual_invocation_refused(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(R.A, 'pe', side_effect=pe_model):
            folder = Path(tmp)
            path, launch, raw, meta, row, _ = fixture(folder)
            variants = [dict(meta, **{k: v}) for k, v in [('Layout', 'cluster'), ('Schedule', 0), ('Schedule', True),
                ('ScheduleRows', 25920.0), ('ScheduleBytes', 414720.0), ('Samples', 2), ('Testing', 1), ('OutputBytes', 8388640)]]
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
                    R.parse(path, launch, folder, 0, 'normal', True, 'parent', 'sweep')
            path.write_bytes(raw)
            for bad in [dict(launch, layout='cluster'), dict(launch, index=True), dict(launch, exit_code=False)]:
                with self.assertRaises(ValueError):
                    R.parse(path, bad, folder, 0, 'normal', True, 'parent', 'sweep')

    def test_complete_preflight_order_and_no_formal_runner_or_qualification(self):
        order = X.check_order()
        self.assertEqual(len(order), len(set(order)))
        self.assertEqual(set(order), {(i, p, impl, layout) for i in range(7) for p in ['normal', 'guarded']
            for impl in R.IMPLEMENTATIONS for layout in R.LAYOUTS})
        self.assertEqual(len(order), 84)
        self.assertEqual(X.policy()['prospective'], X.Q.policy())
        self.assertIn('18 negatives', X.policy()['preflight'])
        self.assertIn('No formal runner yet', X.__doc__)
        self.assertEqual(len(X.SOURCES), len(set(X.SOURCES)))

    def test_fixed_arguments_explicit_layout_indices_and_wrong_control(self):
        for impl in R.IMPLEMENTATIONS:
            for layout in R.LAYOUTS:
                args = R.arguments(Path('in'), 6, 'check', Path('out'), 'normal', impl, layout)
                self.assertEqual(args[-1], layout)
                self.assertEqual(len(args), 19)
        for index, mode, impl, layout, wrong in [(True, 'check', 'rust', 'sweep', False), (7, 'check', 'rust', 'sweep', False),
                (0, 'other', 'rust', 'sweep', False), (0, 'check', 'other', 'sweep', False),
                (0, 'check', 'rust', 'other', False), (0, 'check', 'rust', 'sweep', 1)]:
            with self.assertRaises(ValueError):
                R.arguments(Path('in'), index, mode, Path('out'), 'normal', impl, layout, wrong)

    def test_logical_reconstruction_rejects_missing_duplicate_budget_and_nonpositive_formal_ticks(self):
        rows = [dict(case=ci, sample=s, block=b, side=k, calls=X.B.portion(128, b), start=10, finish=10)
            for ci, s, b, k in R.sequence(0, 'cluster')]
        self.assertEqual(len(R.logical(rows, R.cases(), True, 10**7)), 4320)
        for bad in [rows[:-1], [rows[1]]+rows[1:], [dict(rows[0], calls=999)]+rows[1:]]:
            with self.assertRaises(ValueError):
                R.logical(bad, R.cases(), True, 10**7)
        with self.assertRaises(ValueError):
            R.logical(rows, R.cases(), False, 10**7)
        with self.assertRaises(ValueError):
            R.logical(rows, R.cases(), True, 0)

    def test_wrong_planning_pin_and_existing_destination_refused_before_history(self):
        with patch.object(X.Q, 'verify') as verify:
            with self.assertRaises(ValueError):
                X.planning(Path('absent'), '0'*64)
            verify.assert_not_called()
        with tempfile.TemporaryDirectory() as tmp, patch.object(X, 'planning') as planning:
            with self.assertRaises(ValueError):
                X.prepare(Path('absent'), Path('absent'), Path(tmp), X.PLAN_PIN)
            planning.assert_not_called()

    def test_failed_native_launch_stops_without_retry_and_keeps_incomplete_batch(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            for impl in R.IMPLEMENTATIONS:
                (root/'prep/inputs'/impl).mkdir(parents=True)
            with patch.object(X, 'prepared'), patch.object(X.T, 'snapshot'), patch.object(X, 'invoke', side_effect=RuntimeError('stop')) as invoke:
                with self.assertRaisesRegex(RuntimeError, 'stop'):
                    X.run(root/'prep', root/'batch', '0'*64)
                self.assertEqual(invoke.call_count, 1)
                self.assertTrue((root/'batch/plan.json').is_file())
                self.assertFalse((root/'batch/manifest.json').exists())

    def test_report_comparison_preserves_json_discrete_types(self):
        for bad in [dict(passed=0), dict(passed=False, count=0.0)]:
            with self.assertRaises(ValueError):
                X.same(bad, dict(passed=False, count=0), 'types')

    def test_imports_are_readonly_without_target_execution_or_native_load(self):
        code = '''
import os, runpy, sys
sys.dont_write_bytecode = True
def hook(event, args):
    if event in {'ctypes.dlopen', 'subprocess.Popen', 'os.system'}:
        raise RuntimeError(event)
    if event == 'open':
        mode, flags = args[1:3]
        if (isinstance(mode, str) and any(c in mode for c in 'wax+')) or flags & (os.O_WRONLY|os.O_RDWR|os.O_CREAT|os.O_TRUNC|os.O_APPEND):
            raise RuntimeError('write')
sys.addaudithook(hook)
sys.path.insert(0, SOURCE)
runpy.run_path(PATH)
'''.replace('SOURCE', repr(str(Path(X.__file__).parent)))
        for path in [X.__file__, R.__file__]:
            result = subprocess.run([sys.executable, '-B', '-X', 'utf8', '-c', code.replace('PATH', repr(path))], capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stderr)


if __name__ == '__main__':
    unittest.main()
