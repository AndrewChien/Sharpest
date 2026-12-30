"""Portable descriptive control models; no historical archive or native execution."""
import copy
import json
import math
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

import late_read_cse_control_diagnose as C


def process(position_scale=False):
    rows = []
    for ci in range(60):
        for stage in range(6):
            for block in range(6):
                for mirror in range(2):
                    for position in range(6):
                        side = position if mirror == 0 else 5-position
                        ordinal = len(rows)
                        start = 100000*ordinal+100
                        ticks = (block+1)*(position+1 if position_scale else 1)*10
                        rows.append(dict(case=ci, sample=2*stage+mirror, block=block, side=side,
                            calls=block+1, ordinal=ordinal, position=position, start=start, finish=start+ticks,
                            before_qpc=[start-5, start-3], after_qpc=[start+ticks+4, start+ticks+9]))
    return dict(metadata=dict(Frequency=1000), rows=rows)


def launch(p):
    return dict(frequency=1000, qpc_before=p['rows'][0]['before_qpc'][0]-10,
        qpc_after=p['rows'][-1]['after_qpc'][1]+20)


class ControlDiagnosticTests(unittest.TestCase):
    def test_exact_integer_timeline_separates_observation_edges_and_inter_row_gaps(self):
        p = process()
        summary, metrics = C.raw_work(p, launch(p))
        self.assertEqual(summary['raw_rows'], 25920)
        self.assertEqual(summary['tiles'], 4320)
        self.assertEqual(summary['observer_ticks'], 25920*14)
        self.assertEqual(summary['before_snapshot_ticks'], 25920*2)
        self.assertEqual(summary['before_gap_ticks'], 25920*3)
        self.assertEqual(summary['after_gap_ticks'], 25920*4)
        self.assertEqual(summary['after_snapshot_ticks'], 25920*5)
        self.assertEqual(summary['outside_covered_ticks'], 30)
        self.assertEqual(sum(summary[k] for k in ['wall_ticks', 'observer_ticks', 'preceding_gap_ticks']), summary['covered_ticks'])
        self.assertEqual(metrics[0]['preceding_gap_ticks'], 0)
        self.assertEqual(summary['local_log_range']['maximum'], 0)
        self.assertTrue(all(r['local_log_residual']['median'] == 0 for group in summary['groups'].values() for r in group))

    def test_same_input_normalization_exposes_position_effect_and_keeps_role_mirroring(self):
        p = process(True)
        summary, _ = C.raw_work(p, launch(p))
        centre = (math.log(3)+math.log(4))/2
        for position, row in enumerate(summary['groups']['position']):
            self.assertAlmostEqual(row['local_log_residual']['median'], math.log(position+1)-centre)
        role_medians = [r['local_log_residual']['median'] for r in summary['groups']['side']]
        self.assertAlmostEqual(role_medians[0], role_medians[5])
        self.assertAlmostEqual(summary['local_log_range']['median'], math.log(6))

    def test_complete_coordinates_positive_ticks_equal_work_and_launch_brackets_required(self):
        p = process()
        for key, value in [('ordinal', 1), ('side', 1), ('position', 5), ('calls', 999), ('finish', p['rows'][0]['start'])]:
            changed = copy.deepcopy(p)
            changed['rows'][0][key] = value
            with self.subTest(key=key), self.assertRaises(ValueError):
                C.raw_work(changed, launch(changed))
        changed = copy.deepcopy(p)
        changed['rows'].pop()
        with self.assertRaises(ValueError):
            C.raw_work(changed, launch(changed))
        invalid = launch(p)
        invalid['qpc_after'] -= 21
        with self.assertRaises(ValueError):
            C.raw_work(p, invalid)
        invalid = launch(p)
        invalid['frequency'] = 2000
        with self.assertRaises(ValueError):
            C.raw_work(p, invalid)

    def test_descriptions_keep_tail_and_associations_are_descriptive_with_undefined_constants(self):
        self.assertEqual(C.describe(list(range(1, 11))), dict(count=10, minimum=1, median=5.5, p90=9, maximum=10))
        self.assertAlmostEqual(C.association([1, 2, 3], [6, 4, 2]), -1)
        self.assertIsNone(C.association([1, 1, 1], [1, 2, 3]))
        with self.assertRaises(ValueError):
            C.describe([math.nan])
        with self.assertRaises(ValueError):
            C.association([1, 2], [1])

    def test_all_original_task_and_aggregate_intervals_and_central_references_are_retained(self):
        p = process()
        _, metrics = C.raw_work(p, launch(p))
        definitions = [(f'role-{a}/role-{b}', a, b, list(range(6))) for a, b in [(1, 0), (3, 2), (5, 4), (2, 0), (2, 4), (0, 4)]]
        definitions += [(f'role-{a}/role-{b}:'+phase, a, b, stages) for a, b in [(1, 0), (3, 2), (5, 4)]
            for phase, stages in [('early', [0, 1, 2]), ('late', [3, 4, 5])]]
        original = dict(families={}, interval_failures=[])
        for name, _, _, _ in definitions:
            cases = [dict(name=f'case-{ci}', process_logs=[0.0]*7, ratio=1.0, lower=.99, upper=1.04) for ci in range(60)]
            original['families'][name] = dict(cases=cases, all=dict(process_logs=[0.0]*7, ratio=1.0, lower=.99, upper=1.01))
            original['interval_failures'] += [dict(comparison=name, name=c['name']) for c in cases]
        phase = dict(processes=[dict(stages=[dict(descriptive_residuals=[1.0]*6) for _ in range(6)]) for _ in range(7)])
        rows = C.endpoints([p]*7, original, [metrics]*7, definitions, phase)
        self.assertEqual(len(rows), 732)
        self.assertEqual(sum(r['failed'] for r in rows), 720)
        self.assertEqual(sum(r['features'] is None for r in rows), 12)
        full = rows[0]
        early = rows[6*61]
        self.assertEqual(full['original'], original['families'][definitions[0][0]]['cases'][0])
        self.assertEqual(full['cells'][0]['central_stages'], [2, 3])
        self.assertEqual(early['cells'][0]['central_stages'], [1])
        self.assertEqual(len(full['cells'][0]['ordinals']), 48)
        self.assertEqual(len(early['cells'][0]['ordinals']), 24)
        self.assertEqual(full['features']['central_role_phase_log_residual'], 0)
        summary = C.summarize(rows)
        self.assertEqual(summary[0]['groups']['failed']['count'], 720)
        self.assertEqual(summary[0]['groups']['passed']['count'], 0)
        self.assertIsNone(summary[0]['groups']['passed']['description'])
        original['families'][definitions[0][0]]['cases'][0]['process_logs'][0] = .1
        with self.assertRaisesRegex(ValueError, 'process log retained'):
            C.endpoints([p]*7, original, [metrics]*7, definitions, phase)

    def test_all_frozen_source_pins_checked_before_import(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            files = {}
            for name in ['late_read_cse_control_audit', 'sequence_length_range_blocks_audit', 'sequence_length_range_audit', 'test_late_read_cse_control_audit']:
                p = root/'eng/candidates'/(name+'.py')
                p.parent.mkdir(parents=True, exist_ok=True)
                p.write_text("raise RuntimeError('imported')", encoding='utf-8')
                files[p.relative_to(root).as_posix()] = C.digest(p)
            manifest = root/'manifest.json'
            manifest.write_text(json.dumps(files), encoding='utf-8')
            with self.assertRaisesRegex(ValueError, 'manifest before import'):
                C.pinned_auditor(root, '0'*64)
            (root/'eng/candidates/late_read_cse_control_audit.py').write_text('changed', encoding='utf-8')
            with self.assertRaisesRegex(ValueError, 'source before import'):
                C.pinned_auditor(root, C.digest(manifest))

    def test_pinned_import_restores_existing_module_state_on_success_and_error(self):
        keys = ['sequence_length_range_audit', 'sequence_length_range_blocks_audit', 'late_read_cse_control_audit']
        saved = {k: sys.modules[k] for k in keys if k in sys.modules}
        try:
            with tempfile.TemporaryDirectory() as folder:
                root = Path(folder)
                path = root/'eng/candidates'
                path.mkdir(parents=True)
                for broken in [False, True]:
                    for key in keys:
                        sys.modules[key] = object()
                    sentinels = {k: sys.modules[k] for k in keys}
                    (path/(keys[0]+'.py')).write_text("value = 'frozen'", encoding='utf-8')
                    (path/(keys[1]+'.py')).write_text('import sequence_length_range_audit as A\nvalue = A.value', encoding='utf-8')
                    (path/(keys[2]+'.py')).write_text("raise RuntimeError('broken')" if broken else 'import sequence_length_range_blocks_audit as B\nvalue = B.value', encoding='utf-8')
                    (path/'test_late_read_cse_control_audit.py').write_text('# no import', encoding='utf-8')
                    files = {p.relative_to(root).as_posix(): C.digest(p) for p in path.iterdir()}
                    manifest = root/'manifest.json'
                    manifest.write_text(json.dumps(files), encoding='utf-8')
                    if broken:
                        with self.assertRaisesRegex(RuntimeError, 'broken'):
                            C.pinned_auditor(root, C.digest(manifest))
                    else:
                        self.assertEqual(C.pinned_auditor(root, C.digest(manifest)).value, 'frozen')
                    self.assertTrue(all(sys.modules[k] is sentinels[k] for k in keys))
        finally:
            for key in keys:
                sys.modules.pop(key, None)
            sys.modules.update(saved)

    def test_import_does_not_load_libraries_execute_or_write(self):
        source = Path(C.__file__)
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
'''.replace('SOURCE', repr(str(source.parent))).replace('PATH', repr(str(source)))
        for optimized in [False, True]:
            p = subprocess.run([sys.executable, '-B', *(['-O'] if optimized else []), '-X', 'utf8', '-c', code], capture_output=True, text=True)
            self.assertEqual(p.returncode, 0, p.stderr)


if __name__ == '__main__':
    unittest.main()
