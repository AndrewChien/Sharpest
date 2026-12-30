"""Portable independent-control models; no historical archive or target runs."""
import math
from pathlib import Path
import subprocess
import sys
import unittest

import late_read_cse_control_audit as C


def times():
    return [{(ci, sample, role): (pi+1)*(ci+1)*(sample//2+1)*factor*
        (1.07**(1 if sample < 6 else -1) if role == 1 else 1)*
        (1.5 if role == 2 and sample//2 == 0 else 1)*
        math.exp((1 if sample % 2 else -1)*(role+1)*.01)
        for ci in range(60) for sample in range(12) for role, factor in enumerate([1, 1, 1.04, 1.04, .98, .98])}
        for pi in range(7)]


def work():
    cases = C.A.cases()
    rows = [dict(sample=s, side=k, start=100, finish=110,
        calls=c['calls']*(b+1)//6-c['calls']*b//6)
        for c in cases for s in range(12) for b in range(6) for k in range(6)]
    return [dict(metadata=dict(Frequency=1000), rows=[dict(r) for r in rows]) for _ in range(7)]


class IndependentControlAuditTests(unittest.TestCase):
    def test_explicit_control_arguments_select_one_implementation_for_all_roles(self):
        for impl in C.IMPLEMENTATIONS:
            args = C.arguments(Path('recorded'), 'time-6.bin', impl, 6, 'guarded', False)
            pair = [str(Path('recorded/prepared/inputs')/(impl+'-'+f+'.dll')) for f in ['lists', 'arrays']]
            self.assertEqual(args[1:13], pair*6)
            self.assertEqual(args[-4:], ['6', 'time', str(Path('recorded/time-6.bin')), 'guarded'])
        for impl, index in [('other', 0), ('rust', -1), ('parent', 7)]:
            with self.assertRaises(ValueError):
                C.arguments(Path('recorded'), 'x.bin', impl, index, 'guarded', True)

    def test_exact_discrete_values_and_numeric_comparison_do_not_accept_changed_types(self):
        C.same({'ticks': [10, 20], 'value': 1.01}, {'ticks': [10, 20], 'value': 1.01+1e-15})
        for actual, expected in [(10.0, 10), (True, 1.0), ([1], [1, 2]), ({'x': 1}, {'y': 1}), (math.nan, 1.0)]:
            with self.subTest(actual=actual), self.assertRaises(ValueError):
                C.same(actual, expected)

    def test_all_twelve_families_use_process_medians_and_keep_phase_reversal(self):
        families, failed = C.families(times(), C.A.cases())
        self.assertEqual(len(families), 12)
        self.assertEqual(sum(len(f['cases'])+1 for f in families.values()), 732)
        expected = {'role-1/role-0': 1, 'role-3/role-2': 1, 'role-5/role-4': 1,
            'role-2/role-0': 1.04, 'role-2/role-4': 1.04/.98, 'role-0/role-4': 1/.98,
            'role-1/role-0:early': 1.07, 'role-1/role-0:late': 1/1.07,
            'role-3/role-2:early': 1, 'role-3/role-2:late': 1, 'role-5/role-4:early': 1, 'role-5/role-4:late': 1}
        self.assertEqual(set(families), set(expected))
        for name, value in expected.items():
            for row in families[name]['cases']+[families[name]['all']]:
                for field in ['ratio', 'lower', 'upper']:
                    self.assertAlmostEqual(row[field], value, places=12)
                self.assertEqual(len(row['process_logs']), 7)
        self.assertEqual(len(failed), 4*61)
        self.assertEqual({r['comparison'] for r in failed}, {'role-2/role-0', 'role-2/role-4', 'role-1/role-0:early', 'role-1/role-0:late'})
        with self.assertRaises(ValueError):
            C.families(times()[:-1], C.A.cases())

    def test_independent_phase_totals_preserve_integer_ticks_and_equal_call_budgets(self):
        p = work()
        for row in p[5]['rows']:
            if row['sample']//2 == 1:
                row['finish'] = 120
        result = C.phase_work(p)
        stage = result['processes'][5]['stages'][1]
        self.assertEqual(stage['per_role_ticks'], [14400]*6)
        self.assertEqual(stage['per_role_calls'], [16585598]*6)
        self.assertEqual(stage['descriptive_role_ratios'], [2]*6)
        self.assertEqual(stage['descriptive_common_scale'], 2)
        self.assertEqual(stage['descriptive_residuals'], [1]*6)
        self.assertEqual(result['reference_role_seconds'], [7.2]*6)

    def test_independent_phase_work_uses_the_actual_frequency_of_each_process(self):
        p = work()
        p[5]['metadata']['Frequency'] = 2000
        for row in p[5]['rows']:
            row['finish'] = 120
        result = C.phase_work(p)['processes'][5]
        self.assertEqual(result['frequency'], 2000)
        self.assertTrue(all(s['descriptive_role_ratios'] == [1]*6 for s in result['stages']))

    def test_role_specific_changes_remain_in_independent_residuals(self):
        p = work()
        for row in p[5]['rows']:
            if row['sample']//2 == 1 and row['side'] == 0:
                row['finish'] = 120
        stage = C.phase_work(p)['processes'][5]['stages'][1]
        self.assertEqual(stage['descriptive_role_ratios'], [2, 1, 1, 1, 1, 1])
        self.assertAlmostEqual(stage['descriptive_common_scale'], 2**(1/6))
        self.assertAlmostEqual(stage['descriptive_residuals'][0], 2**(5/6))
        for value in stage['descriptive_residuals'][1:]:
            self.assertAlmostEqual(value, 2**(-1/6))

    def test_missing_unequal_or_nonpositive_original_work_is_refused(self):
        for field, value in [('calls', 1), ('finish', 100), ('sample', 12), ('side', 6)]:
            p = work()
            p[5]['rows'][0][field] = value
            with self.subTest(field=field), self.assertRaises(ValueError):
                C.phase_work(p)
        p = work()
        p[5]['rows'].pop()
        with self.assertRaises(ValueError):
            C.phase_work(p)
        p = work()
        p[5]['metadata']['Frequency'] = 0
        with self.assertRaises(ValueError):
            C.phase_work(p)

    def test_standard_library_import_never_executes_loads_or_writes(self):
        code = '''
import os, runpy, sys
sys.dont_write_bytecode = True
def audit(event, args):
    if event in {'ctypes.dlopen', 'subprocess.Popen', 'os.system'}:
        raise RuntimeError('Unexpected execution surface: '+event)
    if event == 'open':
        mode, flags = args[1:3]
        if (isinstance(mode, str) and any(c in mode for c in 'wax+')) or flags & (os.O_WRONLY|os.O_RDWR|os.O_CREAT|os.O_TRUNC|os.O_APPEND):
            raise RuntimeError('Unexpected import write')
sys.addaudithook(audit)
sys.path.insert(0, SOURCE)
runpy.run_path(PATH)
print('read-only import passed')
'''.replace('SOURCE', repr(str(Path(C.__file__).parent))).replace('PATH', repr(C.__file__))
        for optimized in [False, True]:
            with self.subTest(optimized=optimized):
                p = subprocess.run([sys.executable, '-B', *(['-O'] if optimized else []), '-X', 'utf8', '-c', code], capture_output=True, text=True)
                self.assertEqual(p.returncode, 0, p.stderr)
                self.assertEqual(p.stdout.strip(), 'read-only import passed')


if __name__ == '__main__':
    unittest.main()
