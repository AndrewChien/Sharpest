"""Portable precision planning models; no pilot archive, compiler or native target."""
import itertools
import json
import math
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

import late_read_cse_precision_plan as C


def cases(calls=7):
    return [dict(name=f'case-{i}', export=i % 5, count=i, seed=i % 2, calls=calls, expected=83+i) for i in range(60)]


class PrecisionPlanTests(unittest.TestCase):
    def test_exact_bootstrap_boundaries_match_all_ordered_resamples(self):
        logs = [-.041, -.023, -.011, 0, .007, .019, .037]
        weights = C.compositions()
        result = C.boundary(logs, weights)
        self.assertEqual(len(weights), 1716)
        self.assertEqual(sum(w for _, w in weights), 823543)
        values = sorted(math.exp(sum(logs[i] for i in indices)/7) for indices in itertools.product(range(7), repeat=7))
        self.assertAlmostEqual(result['lower']['ratio'], values[28], places=14)
        self.assertAlmostEqual(result['upper']['ratio'], values[823514], places=14)
        for side, rank in [('lower', 28), ('upper', 823514)]:
            row = result[side]
            self.assertEqual(row['zero_based_rank'], rank)
            self.assertEqual(sum(row['representative_counts']), 7)
            self.assertLessEqual(row['mass_before_representative'], rank)
            self.assertGreater(row['mass_through_representative'], rank)
        tied = C.boundary([0.0]*7, weights)
        self.assertEqual(tied['lower']['ratio'], tied['upper']['ratio'])
        self.assertEqual(tied['process_log_range'], 0)
        for invalid in [[0.0]*6, [0.0]*6+[math.nan], [False]*7]:
            with self.assertRaises(ValueError):
                C.boundary(invalid, weights)

    def test_single_power_of_two_selection_uses_exact_integer_thresholds(self):
        self.assertEqual(C.choose_multiplier(2675, 10000000), 8)
        self.assertEqual(C.choose_multiplier(2, 1000), 1)
        self.assertEqual(C.choose_multiplier(1, 1000), 2)
        self.assertEqual(C.choose_multiplier(1999, 1000000), 2)
        for ticks, frequency in [(0, 1000), (-1, 1000), (1, 0), (True, 1000), (1.0, 1000)]:
            with self.assertRaises(ValueError):
                C.choose_multiplier(ticks, frequency)

    def test_scale_logical_integer_budget_before_splitting_and_preserve_semantic_fields(self):
        original = cases()
        scaled = C.scaled_cases(original, 8)
        for old, new in zip(original, scaled):
            self.assertEqual({k: new[k] for k in old if k != 'calls'}, {k: old[k] for k in old if k != 'calls'})
            self.assertEqual(new['calls'], 56)
            self.assertEqual(new['original_calls'], 7)
            self.assertEqual(new['block_calls'], [9, 9, 10, 9, 9, 10])
            self.assertEqual(sum(new['block_calls']), 56)
            self.assertNotEqual(new['block_calls'], [8, 8, 8, 8, 8, 16])
        self.assertEqual(original, cases())
        for factor in [False, 0, 3, -1]:
            with self.assertRaises(ValueError):
                C.scaled_cases(original, factor)
        with self.assertRaises(ValueError):
            C.scaled_cases(cases(262144), 64)
        with self.assertRaises(ValueError):
            C.scaled_cases(original[:-1], 8)

    def test_bundle_encodes_all_scaled_calls_and_wrong_expectation_only(self):
        scaled = C.scaled_cases(cases(262144), 8)
        correct, wrong = C.bundle(scaled), C.bundle(scaled, True)
        self.assertEqual(len(correct), 1204)
        self.assertEqual(struct.unpack_from('<i', correct)[0], 60)
        for i, case in enumerate(scaled):
            self.assertEqual(struct.unpack_from('<5i', correct, 4+20*i),
                tuple(case[k] for k in ['export', 'count', 'seed', 'calls', 'expected']))
        self.assertEqual([i for i, (a, b) in enumerate(zip(correct, wrong)) if a != b], [20])
        self.assertEqual((max(c['calls'] for c in scaled)+8)*4, 8388640)
        self.assertEqual((max(c['original_calls'] for c in scaled)+8)*4, 1048608)

    def test_policy_keeps_all_original_tasks_and_gates_and_stops_after_one_batch(self):
        p = C.policy()
        self.assertEqual([p[k] for k in ['processes_per_implementation', 'stages', 'samples', 'blocks', 'cases', 'warmups']], [7, 6, 12, 6, 60, 2])
        self.assertEqual(p['implementations'], ['parent', 'candidate', 'rust'])
        self.assertIn('732 endpoints', p['statistic'])
        self.assertIn('[1/1.03,1.03]', p['criterion'])
        self.assertIn('Exactly one formal', p['stopping'])
        self.assertIn('fresh complete checks', p['candidate_separation'])
        p['cases'] = 1
        self.assertEqual(C.policy()['cases'], 60)

    def test_wrong_pilot_pin_is_refused_before_auditor_import(self):
        with mock.patch.object(C.D, 'pinned_auditor', side_effect=AssertionError('must not import')):
            with self.assertRaisesRegex(ValueError, 'committed pilot'):
                C.analyze(Path('absent'), '0'*64, Path('absent-auditor'))

    def test_exact_plan_replay_refuses_resealed_report_or_bundle_without_native_work(self):
        scaled = C.scaled_cases(cases(), 8)
        report = dict(cases=scaled, call_multiplier=8, candidate_gate=False, native_runs=0)
        with tempfile.TemporaryDirectory() as directory, mock.patch.object(C, 'analyze', return_value=report):
            folder = Path(directory)/'plan'
            C.prepare(Path('pilot'), C.PILOT_PIN, Path('auditor'), folder)
            self.assertEqual(C.verify(folder, C.digest(folder/'manifest.json')), report)
            with self.assertRaisesRegex(ValueError, 'New prospective plan'):
                C.prepare(Path('pilot'), C.PILOT_PIN, Path('auditor'), folder)
            for changed in ['report', 'numeric-type', 'inputs']:
                if changed == 'report':
                    replacement = dict(report, candidate_gate=True)
                elif changed == 'numeric-type':
                    replacement = dict(report, native_runs=0.0)
                else:
                    replacement = report
                    payload = bytearray(C.bundle(scaled))
                    payload[-1] ^= 1
                    (folder/'inputs.bin').write_bytes(payload)
                (folder/'report.json').write_bytes(C.serialized(replacement).encode('utf-8'))
                (folder/'manifest.json').write_text(json.dumps(C.inventory(folder)), encoding='utf-8')
                with self.assertRaisesRegex(ValueError, 'independently replayed'):
                    C.verify(folder, C.digest(folder/'manifest.json'))

    def test_readonly_import_never_executes_loads_or_writes(self):
        path = Path(C.__file__)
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
'''.replace('SOURCE', repr(str(path.parent))).replace('PATH', repr(str(path)))
        for optimized in [False, True]:
            p = subprocess.run([sys.executable, '-B', *(['-O'] if optimized else []), '-X', 'utf8', '-c', code], capture_output=True, text=True)
            self.assertEqual(p.returncode, 0, p.stderr)


if __name__ == '__main__':
    unittest.main()
