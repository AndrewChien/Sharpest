"""Portable same-compiler and fixed-protocol checks; no historical inputs."""
from pathlib import Path
import subprocess
import sys
import unittest

import late_read_cse_timing as C


class LateReadCseTimingTests(unittest.TestCase):
    def test_exact_complete_gate_compiler_is_accepted(self):
        C.link_compilers(dict(parent="p", candidate="c"), dict(compiler_assemblies={"Sharpest.Compiler.dll": "c"}))

    def test_same_sources_do_not_substitute_for_the_actual_gate_compiler(self):
        with self.assertRaises(ValueError):
            C.link_compilers(dict(parent="p", candidate="other-build"), dict(compiler_assemblies={"Sharpest.Compiler.dll": "c"}))

    def test_all_and_only_two_sharpest_compiler_identities_are_required(self):
        for compilers in [{"parent": "p"}, {"candidate": "c"}, {"parent": "p", "candidate": "c", "rust": "r"}]:
            with self.subTest(compilers=compilers), self.assertRaises(ValueError):
                C.link_compilers(compilers, dict(compiler_assemblies={"Sharpest.Compiler.dll": "c"}))

    def test_all_statistics_budgets_and_qualification_families_stay_fixed(self):
        old, new = C.B.policy(), C.policy()
        self.assertEqual(set(new)-set(old), {"candidate_kind", "evidence"})
        self.assertEqual(new["candidate_kind"], "late-read-cse")
        self.assertEqual({k: v for k, v in old.items() if k not in ["checks", "scope"]},
            {k: v for k, v in new.items() if k in old and k not in ["checks", "scope"]})
        self.assertEqual((new["cases"], new["comparison_families"], new["endpoints_per_family"]), (60, 12, 61))
        self.assertEqual(sum("-aa" in n for n in C.B.COMPARISONS), 9)
        self.assertEqual(len(C.SOURCES), len(set(C.SOURCES)))
        self.assertIn("eng/candidates/late_read_cse_validation.py", C.SOURCES)
        self.assertIn("eng/candidates/sequence_length_range_blocks_audit.py", C.SOURCES)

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
                result = subprocess.run([sys.executable, '-B', *(['-O'] if optimized else []), '-X', 'utf8', '-c', code], capture_output=True, text=True)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(result.stdout.strip(), 'read-only import passed')


if __name__ == "__main__":
    unittest.main()
