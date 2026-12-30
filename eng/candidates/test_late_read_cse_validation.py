"""Importing replay utilities must not initialize a native execution surface."""
from pathlib import Path
import subprocess
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]


class ReplayImportTests(unittest.TestCase):
    def check_import(self, relative):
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
runpy.run_path(PATH)
print('read-only import passed')
'''.replace('PATH', repr(str(ROOT/relative)))
        for optimized in [False, True]:
            with self.subTest(path=relative, optimized=optimized):
                result = subprocess.run([sys.executable, '-B', *(['-O'] if optimized else []), '-X', 'utf8', '-c', code],
                    capture_output=True, text=True, cwd=ROOT)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(result.stdout.strip(), 'read-only import passed')

    def test_csv_prepared_replay_import_is_read_only(self):
        self.check_import('benchmarks/csv-row-scan/recheck.py')

    def test_csv_analysis_import_is_read_only(self):
        self.check_import('eng/analyze-csv-scan.py')


if __name__ == '__main__':
    unittest.main()
