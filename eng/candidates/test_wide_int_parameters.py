"""Patch controls use checked-in compiler input; no historical artifacts required."""
import importlib.util
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

HERE=Path(__file__).resolve().parent
spec=importlib.util.spec_from_file_location('wide_int',HERE/'wide-int-parameters.py')
M=importlib.util.module_from_spec(spec)
spec.loader.exec_module(M)
SOURCE=HERE.parents[1]/'src/Sharpest.Compiler/LlvmEmitter.cs'


class PatchTests(unittest.TestCase):
    def test_current_mixed_newlines_and_uniform_forms(self):
        original=SOURCE.read_bytes()
        expected=M.patch(original).replace(b'\r\n',b'\n')
        for data in [original,original.replace(b'\r\n',b'\n'),original.replace(b'\r\n',b'\n').replace(b'\n',b'\r\n')]:
            with self.subTest(crlf=data.count(b'\r\n')):
                result=M.patch(data)
                self.assertEqual(expected,result.replace(b'\r\n',b'\n'))
                if b'\r\n' not in data:self.assertNotIn(b'\r\n',result)
                if data.count(b'\r\n')==data.count(b'\n'):
                    self.assertEqual(result.count(b'\r\n'),result.count(b'\n'))
        self.assertEqual(original,SOURCE.read_bytes())

    def test_reapplying_or_missing_or_duplicate_insertion_fails(self):
        original=SOURCE.read_bytes()
        for data in [M.patch(original),original.replace(b'private readonly StringBuilder text',b'private readonly StringBuilder changed'),original+original]:
            with self.assertRaisesRegex(ValueError,'Expected one emitter insertion'):
                M.patch(data)

    def test_cli_never_overwrites_or_leaves_output_on_invalid_input(self):
        with tempfile.TemporaryDirectory() as temporary:
            folder=Path(temporary);source=folder/'source.cs';dest=folder/'result.cs'
            source.write_bytes(SOURCE.read_bytes());dest.write_bytes(b'keep')
            result=subprocess.run([sys.executable,'-B','-X','utf8',str(HERE/'wide-int-parameters.py'),str(source),str(dest)],capture_output=True)
            self.assertNotEqual(0,result.returncode)
            self.assertIn(b'FileExistsError',result.stderr)
            self.assertEqual(b'keep',dest.read_bytes())
            invalid=folder/'invalid.cs';invalid.write_bytes(b'not the emitter')
            absent=folder/'absent.cs'
            result=subprocess.run([sys.executable,'-B','-X','utf8',str(HERE/'wide-int-parameters.py'),str(invalid),str(absent)],capture_output=True)
            self.assertNotEqual(0,result.returncode)
            self.assertIn(b'Expected one emitter insertion',result.stderr)
            self.assertFalse(absent.exists())

    def test_metadata_adaptation_changes_one_assertion_and_refuses_reapplication(self):
        original=(HERE.parents[1]/'tests/Sharpest.Compiler.Tests/MethodImplTests.cs').read_bytes()
        result=M.metadata_test(original)
        before,after=original.splitlines(),result.splitlines()
        self.assertEqual(len(before),len(after))
        changed=[(a,b) for a,b in zip(before,after) if a!=b]
        self.assertEqual(1,len(changed))
        self.assertIn(b'i64 range(i64 0, 4294967296) %a0) noinline',changed[0][1])
        with self.assertRaisesRegex(ValueError,'Expected one MethodImpl signature assertion'):
            M.metadata_test(result)


if __name__=='__main__':unittest.main()
