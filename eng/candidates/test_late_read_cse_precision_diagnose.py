"""Portable fixed-calibration diagnosis models; no historical results or native runs."""
import copy
import json
import math
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

import late_read_cse_precision_diagnose as Q


def fixture():
    cases = [dict(name=f'task-{i}', export=i//12, count=[0, 1, 2, 17, 257, 4096][i//2 % 6],
        seed=15*(i % 2), calls=6) for i in range(60)]
    definitions = [(f'role-{a}/role-{b}', a, b, list(range(6))) for a, b in
        [(1, 0), (3, 2), (5, 4), (2, 0), (2, 4), (0, 4)]]
    definitions += [(f'role-{a}/role-{b}:'+phase, a, b, stages) for a, b in [(1, 0), (3, 2), (5, 4)]
        for phase, stages in [('early', [0, 1, 2]), ('late', [3, 4, 5])]]
    rows = []
    for ci in range(60):
        for stage in range(6):
            for block in range(6):
                for mirror in range(2):
                    for position in range(6):
                        ordinal = len(rows)
                        start = ordinal*10000+10
                        rows.append(dict(case=ci, sample=2*stage+mirror, block=block,
                            side=position if mirror == 0 else 5-position, ordinal=ordinal, position=position,
                            calls=1, start=start, finish=start+(stage+1)*100))
    processes = [dict(metadata=dict(Frequency=1000), rows=rows)]*7
    original = dict(families={})
    for name, _, _, _ in definitions:
        original['families'][name] = dict(cases=[dict(name=case['name'], ratio=1.0, lower=.99, upper=1.01,
            process_logs=[0.0]*7) for case in cases])
    return processes, original, cases, definitions


def source_fixture(root, broken=False):
    for i, key in enumerate(Q.AUDITOR_MODULES):
        code = "raise RuntimeError('broken import')" if broken and i == 3 else 'value = 7'
        (root/(key+'.py')).write_text(code, encoding='utf-8')
    (root/'test_late_read_cse_precision_audit.py').write_text('# no import', encoding='utf-8')
    files = {p.name: Q.digest(p) for p in root.iterdir() if p.name != 'manifest.json'}
    (root/'manifest.json').write_text(json.dumps(files), encoding='utf-8')
    return Q.digest(root/'manifest.json')


class PrecisionDiagnosticTests(unittest.TestCase):
    def test_complete_tasks_six_full_comparisons_all_processes_and_all_stage_pairs(self):
        data = fixture()
        profiles = Q.case_profiles(*data)
        self.assertEqual(len(profiles), 60)
        self.assertEqual(sum(len(p['comparisons']) for p in profiles), 360)
        self.assertEqual(sum(len(c['cells']) for p in profiles for c in p['comparisons']), 2520)
        self.assertEqual(sum(len(c['pairs']) for p in profiles for r in p['comparisons'] for c in r['cells']), 15120)
        self.assertEqual(sum(p['original_failures'] for p in profiles), 0)
        for p in profiles:
            self.assertEqual(len(p['endpoint_flags']), 12)
            self.assertEqual(p['logical_window_ms']['count'], 504)
            self.assertEqual(p['logical_window_ms']['minimum'], 600)
            self.assertEqual(p['logical_window_ms']['maximum'], 3600)
            self.assertEqual(p['comparisons'][0]['within_process_stage_log_range']['maximum'], 0)
            self.assertEqual(p['comparisons'][0]['absolute_mirror_split_log']['maximum'], 0)
            self.assertEqual(p['comparisons'][0]['phase_pattern'], 'neither')
            self.assertEqual(p['comparisons'][0]['opposite_phase_processes'], [])
        groups = Q.grouped_profiles(profiles)
        self.assertEqual(len(groups), 13)
        for field in ['export', 'count', 'seed']:
            self.assertEqual(sum(g['tasks'] for g in groups if g['field'] == field), 60)
            self.assertEqual(sum(g['task_endpoints'] for g in groups if g['field'] == field), 720)

    def test_full_early_and_late_logs_all_retained_with_opposite_phase_signs(self):
        processes, original, cases, definitions = fixture()
        for row in processes[0]['rows']:
            if row['side'] == 1:
                ticks = row['finish']-row['start']
                row['finish'] = row['start']+(ticks*2 if row['sample'] < 6 else ticks//2)
        for name, num, den, _ in definitions[:6]:
            if num != 1 and den != 1:
                continue
            for ci in range(60):
                rows = [r for r in processes[0]['rows'] if r['case'] == ci and r['side'] in [num, den]]
                cell = Q.D.D.cell(rows, num, den, 1000)
                original['families'][name]['cases'][ci]['process_logs'] = [cell['log']]*7
                for phase, stages in [('early', [0, 1, 2]), ('late', [3, 4, 5])]:
                    original['families'][name+':'+phase]['cases'][ci]['process_logs'] = [Q.D.D.central(cell['pairs'], stages)['log']]*7
        profiles = Q.case_profiles(processes, original, cases, definitions)
        for p in profiles:
            row = p['comparisons'][0]
            self.assertEqual(row['opposite_phase_processes'], list(range(7)))
            self.assertAlmostEqual(row['within_process_stage_log_range']['median'], 2*math.log(2))
            self.assertAlmostEqual(row['cells'][0]['early_log'], math.log(2))
            self.assertAlmostEqual(row['cells'][0]['late_log'], -math.log(2))

    def test_each_of_eight_phase_patterns_preserves_the_original_failures(self):
        good = dict(lower=.99, upper=1.01)
        bad = dict(lower=.99, upper=1.04)
        for full in [False, True]:
            for early in [False, True]:
                for late in [False, True]:
                    row = Q.phase_pattern(bad if full else good, bad if early else good, bad if late else good)
                    self.assertEqual([row[k] for k in ['full_failed', 'early_failed', 'late_failed']], [full, early, late])
                    self.assertEqual(row['phase_pattern'], 'both' if early and late else 'early' if early else 'late' if late else 'neither')

    def test_each_failed_endpoint_counted_once_per_dimension_including_zero_length(self):
        processes, original, cases, definitions = fixture()
        for name in ['role-1/role-0', 'role-1/role-0:early', 'role-1/role-0:late']:
            original['families'][name]['cases'][0]['upper'] = 1.04
        profiles = Q.case_profiles(processes, original, cases, definitions)
        self.assertEqual(profiles[0]['original_failures'], 3)
        self.assertEqual(profiles[0]['comparisons'][0]['phase_pattern'], 'both')
        groups = Q.grouped_profiles(profiles)
        for field, value in [('export', 0), ('count', 0), ('seed', 0)]:
            row = next(g for g in groups if g['field'] == field and g['value'] == value)
            self.assertEqual((row['interval_failures'], row['full_failures'], row['early_failures'], row['late_failures']), (3, 1, 1, 1))
            self.assertEqual(row['tasks_with_failure'], 1)

    def test_missing_tasks_changed_budget_and_changed_original_logs_refused(self):
        processes, original, cases, definitions = fixture()
        with self.assertRaises(ValueError):
            Q.case_profiles(processes[:6], original, cases, definitions)
        changed = copy.deepcopy(cases)
        changed[0]['calls'] = 7
        with self.assertRaisesRegex(ValueError, 'logical window'):
            Q.case_profiles(processes, original, changed, definitions)
        for name in ['role-1/role-0', 'role-1/role-0:late']:
            changed = copy.deepcopy(original)
            changed['families'][name]['cases'][0]['process_logs'][0] = .1
            with self.assertRaisesRegex(ValueError, 'process log preserved'):
                Q.case_profiles(processes, changed, cases, definitions)
        with self.assertRaises(ValueError):
            Q.grouped_profiles([dict(case=c) for c in cases[:-1]])

    def test_all_auditor_hashes_checked_before_any_import(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            pin = source_fixture(root, True)
            with self.assertRaisesRegex(ValueError, 'manifest before import'):
                Q.pinned_auditor(root, '0'*64)
            (root/(Q.AUDITOR_MODULES[0]+'.py')).write_text('changed', encoding='utf-8')
            with self.assertRaisesRegex(ValueError, 'source before import'):
                Q.pinned_auditor(root, pin)

    def test_pinned_import_restores_all_preexisting_module_objects_on_success_and_error(self):
        saved = {k: sys.modules[k] for k in Q.AUDITOR_MODULES if k in sys.modules}
        try:
            with tempfile.TemporaryDirectory() as tmp:
                root = Path(tmp)
                for broken in [False, True]:
                    for key in Q.AUDITOR_MODULES:
                        sys.modules[key] = object()
                    sentinels = {k: sys.modules[k] for k in Q.AUDITOR_MODULES}
                    pin = source_fixture(root, broken)
                    if broken:
                        with self.assertRaisesRegex(RuntimeError, 'broken import'):
                            Q.pinned_auditor(root, pin)
                    else:
                        self.assertEqual(Q.pinned_auditor(root, pin).value, 7)
                    self.assertTrue(all(sys.modules[k] is sentinels[k] for k in Q.AUDITOR_MODULES))
        finally:
            for key in Q.AUDITOR_MODULES:
                sys.modules.pop(key, None)
            sys.modules.update(saved)

    def test_independent_readonly_import_and_wrong_package_rejected_before_access(self):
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
        raise RuntimeError('main dependency: '+name)
'''.replace('SOURCE', repr(str(Path(Q.__file__).parent))).replace('PATH', repr(Q.__file__))
        result = subprocess.run([sys.executable, '-B', '-X', 'utf8', '-c', code], capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        with self.assertRaisesRegex(ValueError, 'Only the complete'):
            Q.analyze(Path('missing'), '0'*64, Path('missing'), '0'*64, '0'*40)


if __name__ == '__main__':
    unittest.main()
