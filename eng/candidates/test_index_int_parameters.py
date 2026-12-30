"""Reproducible patch controls; historical evidence is not required."""
import importlib.util
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('index_int_parameters', HERE / 'index-int-parameters.py')
M = importlib.util.module_from_spec(spec)
spec.loader.exec_module(M)
SOURCE = HERE.parents[1] / 'src/Sharpest.Compiler/LlvmEmitter.cs'


class PatchTests(unittest.TestCase):
    def test_current_and_uniform_newlines(self):
        original = SOURCE.read_bytes()
        expected = M.patch(original).replace(b'\r\n', b'\n')
        for data in [original, original.replace(b'\r\n', b'\n'), original.replace(b'\r\n', b'\n').replace(b'\n', b'\r\n')]:
            result = M.patch(data)
            self.assertEqual(expected, result.replace(b'\r\n', b'\n'))
            if b'\r\n' not in data:
                self.assertNotIn(b'\r\n', result)
            if data.count(b'\r\n') == data.count(b'\n'):
                self.assertEqual(result.count(b'\r\n'), result.count(b'\n'))
        self.assertEqual(original, SOURCE.read_bytes())

    def test_reapplication_and_missing_or_duplicate_markers_fail(self):
        original = SOURCE.read_bytes()
        for data in [M.patch(original), original + original,
                     original.replace(b'var emitter = new LlvmEmitter();', b'var changed = new LlvmEmitter();')]:
            with self.assertRaises(ValueError):
                M.patch(data)

    def test_cli_refuses_overwrite_and_invalid_input(self):
        with tempfile.TemporaryDirectory() as temporary:
            folder = Path(temporary)
            source, dest = folder / 'source.cs', folder / 'result.cs'
            source.write_bytes(SOURCE.read_bytes())
            dest.write_bytes(b'keep')
            command = [sys.executable, '-B', '-X', 'utf8', str(HERE / 'index-int-parameters.py')]
            result = subprocess.run(command + [str(source), str(dest)], capture_output=True)
            self.assertNotEqual(0, result.returncode)
            self.assertIn(b'FileExistsError', result.stderr)
            self.assertEqual(b'keep', dest.read_bytes())
            source.write_bytes(b'invalid')
            absent = folder / 'absent.cs'
            result = subprocess.run(command + [str(source), str(absent)], capture_output=True)
            self.assertNotEqual(0, result.returncode)
            self.assertIn(b'Expected one emitter insertion', result.stderr)
            self.assertFalse(absent.exists())


if __name__ == '__main__':
    unittest.main()
