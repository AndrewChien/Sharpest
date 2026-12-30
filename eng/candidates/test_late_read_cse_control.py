"""Portable control-protocol checks; no historical archive or native execution."""
import copy
from pathlib import Path
import subprocess
import sys
import unittest
from unittest.mock import patch

import late_read_cse_control as C


def modules(shared):
    return [[dict(Base=1000+100*family+(0 if shared else 1000*(side//2)), Path=str(family), Exports=[100+family])
        for family in range(2)] for side in range(6)]


class SameImplementationControlTests(unittest.TestCase):
    def test_default_arguments_retain_original_six_library_protocol(self):
        for wrong in [False, True]:
            self.assertEqual(C.B.arguments(Path('inputs'), 2, 'check', Path('out.bin'), 'guarded', wrong),
                C.M.arguments(Path('inputs'), 2, 'check', Path('out.bin'), 'guarded', wrong))
        self.assertEqual(C.B.role_files(), C.M.ROLE_FILES)
        C.B.module_layout(modules(False), 4000)

    def test_each_control_uses_only_selected_actual_library_paths_for_all_six_roles(self):
        for impl in C.M.MODULES:
            args = C.B.arguments(Path('inputs'), 6, 'time', Path('out.bin'), 'guarded', implementation=impl)
            expected = [str(Path('inputs')/(impl+'-'+family+'.dll')) for family in ['lists', 'arrays']]
            self.assertEqual(args[1:13], expected*6)
            self.assertEqual(args[13:], [str(Path('inputs/inputs.bin')), '6', 'time', 'out.bin', 'guarded'])
        with self.assertRaises(ValueError):
            C.B.role_files('another')

    def test_single_and_original_module_layouts_cannot_substitute_for_each_other(self):
        C.B.module_layout(modules(True), 4000, 'rust')
        for actual, impl in [(modules(True), None), (modules(False), 'rust')]:
            with self.subTest(implementation=impl), self.assertRaises(ValueError):
                C.B.module_layout(actual, 4000, impl)
        altered = modules(True)
        altered[2][0]['Exports'][0] += 1
        altered[3] = copy.deepcopy(altered[2])
        with self.assertRaises(ValueError):
            C.B.module_layout(altered, 4000, 'candidate')
        for output in [0, 4001]:
            with self.subTest(output=output), self.assertRaises(ValueError):
                C.B.module_layout(modules(True), output, 'parent')

    def test_derived_host_keeps_batch_and_observation_chain_with_explicit_new_format(self):
        original = (C.ROOT/C.HOST).read_bytes()
        derived = C.host_source(original)
        for begin, end in [(b'#[inline(never)]', b'fn main()'), (b'let mut output=', b'let entries='),
                           (b'let mut state=SEED+index;let mut rows=', b'let restored=guard.finish()')]:
            self.assertEqual(original[original.index(begin):original.index(end)], derived[derived.index(begin):derived.index(end)])
        self.assertIn(b'assert_eq!(unique.len(),2)', derived)
        self.assertIn(b'All control roles must use the same paths', derived)
        self.assertNotIn(b'SEQR0297', derived)
        self.assertNotIn(b'ENDR0297', derived)
        self.assertEqual(derived.count(b'SEQC0311'), 1)
        self.assertEqual(derived.count(b'ENDC0311'), 1)
        for bad in [derived, original.replace(b'SEQR0297', b'changed!'), original+b'SEQR0297']:
            with self.assertRaises(ValueError):
                C.host_source(bad)

    def test_all_indices_profiles_and_implementations_are_scheduled_before_measurement(self):
        checks, timed = C.schedule(), C.schedule(True)
        self.assertEqual(len(checks), len(set(checks)))
        self.assertEqual(set(checks), {(i, p, impl) for i in range(7) for p in C.O.PROFILES for impl in C.M.MODULES})
        self.assertEqual(len(timed), 21)
        self.assertEqual(set(timed), {(i, 'guarded', impl) for i in range(7) for impl in C.M.MODULES})
        self.assertEqual(C.implementation_order(6), ['rust', 'candidate', 'parent'])
        for bad in [-1, 7]:
            with self.assertRaises(ValueError):
                C.implementation_order(bad)

    def test_all_block_orders_match_independent_schedule_and_keep_original_call_budgets(self):
        for i in range(7):
            for checking in [False, True]:
                self.assertEqual(list(C.B.sequence(i, checking)), list(C.A.schedule(i, checking)))
        for case in C.M.cases():
            self.assertEqual(sum(C.B.portion(case['calls'], b) for b in range(6)), case['calls'])

    def test_cross_role_differences_are_self_comparisons_and_cannot_grant_adoption(self):
        processes = [dict(times={(ci, sample, role): (pi+1)*(ci+1)*(sample//2+1)*factor
            for ci in range(60) for sample in range(12) for role, factor in enumerate([1, 1, 1.04, 1.04, 1, 1])},
            short_slices=[], short_windows=[]) for pi in range(7)]
        with patch.object(C.D, 'phase_work', return_value={'separately_tested': True}):
            result = C.diagnostic(processes)
        self.assertEqual(len(result['families']), 12)
        self.assertEqual(sum(len(f['cases'])+1 for f in result['families'].values()), 732)
        self.assertEqual({r['comparison'] for r in result['interval_failures']}, {'role-2/role-0', 'role-2/role-4'})
        self.assertTrue(all(len(f['all']['process_logs']) == 7 for f in result['families'].values()))
        for flag in ['candidate_gate', 'adopted', 'production_change', 'whole_language_acceptance']:
            self.assertFalse(result[flag])

    def test_policy_preserves_original_benchmark_and_states_diagnostic_scope(self):
        self.assertEqual(C.policy()['baseline'], C.C.policy())
        self.assertEqual((C.policy()['format'], C.policy()['footer']), ('SEQC0311', 'ENDC0311'))
        self.assertEqual(len(C.SOURCES), len(set(C.SOURCES)))
        self.assertIn('732 descriptive endpoints each, 2196 total', C.policy()['statistic'])
        self.assertIn('No cross-implementation speed', C.policy()['scope'])

    def test_import_never_launches_loads_or_writes(self):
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
