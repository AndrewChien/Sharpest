"""Portable layout protocol models; no historical archive or native target needed."""
from collections import Counter, defaultdict
from pathlib import Path
import struct
import subprocess
import sys
import unittest
from unittest.mock import patch

import late_read_cse_layout_plan as Q


class LayoutPlanTests(unittest.TestCase):
    def test_all_fourteen_complete_schedules_preserve_each_task_projection(self):
        for index in range(7):
            old = list(Q.A.B.schedule(index, False))
            projected = defaultdict(list)
            for row in old:
                projected[row[0]].append(row)
            for layout in Q.LAYOUTS:
                rows = Q.schedule(index, layout)
                info = Q.validate(rows, index, layout)
                self.assertEqual(info['rows'], 25920)
                self.assertEqual(info['logical_windows'], 4320)
                self.assertEqual(info['immediate_mirrors'], 2160)
                self.assertEqual(rows, old if layout == 'sweep' else
                    [r for task in projected.values() for r in task])
                if layout == 'cluster':
                    self.assertEqual(info['stage_start_ordinal_gaps'], dict(minimum=72, maximum=72))
                else:
                    self.assertGreater(info['stage_start_ordinal_gaps']['minimum'], 72)
            self.assertNotEqual(Q.schedule(index, 'sweep'), Q.schedule(index, 'cluster'))

    def test_explicit_format_all_indices_layouts_and_all_corruption_classes(self):
        for index in range(7):
            for layout in Q.LAYOUTS:
                raw = Q.bundle(index, layout)
                self.assertEqual(len(raw), 414752)
                self.assertEqual(Q.parse(raw, index, layout), Q.validate(Q.schedule(index, layout), index, layout))
        raw = Q.bundle(0, 'sweep')
        broken = [b'SEQP0315'+raw[8:], raw[:-8]+b'ENDP0315', raw[:-1], raw+b'x']
        for at in [8, 12, 16, 20, 24]:
            changed = bytearray(raw)
            struct.pack_into('<I', changed, at, 0xFFFFFFFF)
            broken.append(bytes(changed))
        broken.extend([raw[:24]+raw[40:56]+raw[40:],
            raw[:24]+raw[40:56]+raw[24:40]+raw[56:]])
        for value in broken:
            with self.assertRaises(ValueError):
                Q.parse(value, 0, 'sweep')
        with self.assertRaises(ValueError):
            Q.parse(raw, 0, 'cluster')
        with self.assertRaises(ValueError):
            Q.parse(raw, 1, 'sweep')

    def test_missing_duplicate_reordered_and_noninteger_rows_refused(self):
        rows = Q.schedule(0, 'cluster')
        swapped_tasks = rows[432:864]+rows[:432]+rows[864:]
        changed_mirror = rows[:6]+rows[6:12][::-1]+rows[12:]
        boolean = [(True, *rows[0][1:])]+rows[1:]
        for changed in [rows[:-1], [rows[1]]+rows[1:], swapped_tasks, changed_mirror, boolean,
                [list(rows[0])]+rows[1:]]:
            with self.assertRaises(ValueError):
                Q.validate(changed, 0, 'cluster')
        with self.assertRaises(ValueError):
            Q.validate(Q.schedule(0, 'sweep'), 0, 'cluster')

    def test_six_treatments_position_and_adjacency_balance_and_seventh_block(self):
        positions, adjacency = Counter(), Counter()
        all_launches = []
        for index in range(7):
            launches = Q.launch_order(index)
            labels = [(v['implementation'], v['layout']) for v in launches]
            self.assertEqual(set(labels), set(Q.TREATMENTS))
            self.assertEqual([v['index'] for v in launches], [index]*6)
            all_launches.extend(launches)
            if index < 6:
                positions.update((label, at) for at, label in enumerate(labels))
                adjacency.update(zip(labels, labels[1:]))
        self.assertEqual((len(positions), set(positions.values())), (36, {1}))
        self.assertEqual((len(adjacency), set(adjacency.values())), (30, {1}))
        last = [(v['implementation'], v['layout']) for v in Q.launch_order(6)]
        self.assertEqual(last, [Q.TREATMENTS[v] for v in [3, 4, 2, 5, 1, 0]])
        positions.update((label, at) for at, label in enumerate(last))
        adjacency.update(zip(last, last[1:]))
        self.assertEqual(set(positions.values()), {1, 2})
        self.assertEqual(set(adjacency.values()), {1, 2})
        self.assertEqual(len(all_launches), 42)

    def test_integer_split_budgets_include_warmups_checks_and_observations(self):
        cases = Q.A.tasks()
        for calls in [128]+[c['calls'] for c in cases]:
            split = [calls*(b+1)//6-calls*b//6 for b in range(6)]
            self.assertEqual(sum(split), calls)
            self.assertLessEqual(max(split)-min(split), 1)
            self.assertTrue(all(type(v) is int and v > 0 for v in split))
        formal = Q.budgets(42)
        self.assertEqual(formal, dict(processes=42, slices=1088640, logical_windows=181440,
            results=200619393408, snapshots=2177406, warmup_results=33436565568))
        check = Q.budgets(84, True)
        self.assertEqual(check, dict(processes=84, slices=2177280, logical_windows=362880,
            results=46448640, snapshots=4354812, warmup_results=0))

    def test_cost_scenario_preserves_failed_scope_and_never_claims_power(self):
        launches = [dict(elapsed_seconds=10, exit_code=0) for _ in range(21)]
        cost = Q.costs(launches, [100]*21)
        self.assertEqual(cost['two_layout_linear_native_seconds'], 420)
        self.assertEqual(cost['two_layout_linear_raw_stream_bytes'], 4200)
        self.assertEqual(cost['schedule_file_bytes'], 5806528)
        self.assertEqual(cost['total_new_native_processes'], 192)
        policy = Q.policy()
        self.assertEqual(policy['stream_format'], 'SEQT0318')
        self.assertEqual(policy['check_samples'], 12)
        self.assertIn('not proof of statistical independence', policy['units'])
        self.assertIn('no finite-sample power/coverage guarantee', policy['statistics'])
        self.assertIn('remain false', policy['criterion'])
        for bad in [[], launches[:-1], [dict(elapsed_seconds=float('nan'), exit_code=0)]*21,
                [dict(elapsed_seconds=10, exit_code=1)]*21]:
            with self.assertRaises(ValueError):
                Q.costs(bad, [100]*21)

    def test_bad_coordinates_budgets_and_pilot_pin_refused_before_archive_access(self):
        for index in [True, -1, 7, 0.0]:
            with self.assertRaises(ValueError):
                Q.schedule(index, 'sweep')
            with self.assertRaises(ValueError):
                Q.launch_order(index)
        for count, checking in [(True, False), (0, False), (1, 0)]:
            with self.assertRaises(ValueError):
                Q.budgets(count, checking)
        with patch.object(Q, 'report') as report:
            with self.assertRaisesRegex(ValueError, 'fixed complete round316'):
                Q.plan(Path('absent-source'), '0'*64, Path('absent-output'))
            report.assert_not_called()
        with patch.object(Q.A.A, 'inventory', side_effect=ValueError('Pinned archive manifest')):
            with patch.object(Q, 'report') as report:
                with self.assertRaisesRegex(ValueError, 'Pinned archive manifest'):
                    Q.verify(Path('absent-output'), '0'*64)
                report.assert_not_called()

    def test_import_is_readonly_and_has_no_runner_or_native_dependency(self):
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
for name in ['late_read_cse_precision', 'late_read_cse_precision_read', 'late_read_cse_precision_plan']:
    if name in sys.modules:
        raise RuntimeError('runner dependency: '+name)
'''.replace('SOURCE', repr(str(Path(Q.__file__).parent))).replace('PATH', repr(Q.__file__))
        result = subprocess.run([sys.executable, '-B', '-X', 'utf8', '-c', code], capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stderr)


if __name__ == '__main__':
    unittest.main()
