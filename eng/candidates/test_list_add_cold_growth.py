"""Focused patch and rejection checks; no old archive or native execution needed."""
import importlib.util
from pathlib import Path
import unittest

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
spec = importlib.util.spec_from_file_location("list_cold_patch_tests", HERE/"list-add-cold-growth.py")
C = importlib.util.module_from_spec(spec)
spec.loader.exec_module(C)


class PatchTests(unittest.TestCase):
    def test_only_add_helper_changes(self):
        source = (ROOT/"src/Sharpest.Compiler/LlvmEmitter.cs").read_bytes()
        result = C.patch(source)
        before = source.index(b'            Line($"define internal void @sharpest_list_add')
        after = source.index(b'    private void EmitIteratorDropHelpers', before)
        self.assertEqual(source[:before], result[:before])
        self.assertEqual(source[after:], result[result.index(b'    private void EmitIteratorDropHelpers'):])
        self.assertNotIn(b'range(i32', result)
        self.assertIn(b'noinline cold', result)

    def test_mixed_lf_and_crlf_are_supported(self):
        source = (ROOT/"src/Sharpest.Compiler/LlvmEmitter.cs").read_bytes().replace(b'\r\n', b'\n')
        for data in [source, source.replace(b'\n', b'\r\n')]:
            result = C.patch(data)
            self.assertEqual(result.count(b'define internal void @sharpest_list_grow'), 1)
            self.assertEqual(result.count(b'define internal void @sharpest_list_add'), 1)

    def test_patch_cannot_be_applied_twice(self):
        source = (ROOT/"src/Sharpest.Compiler/LlvmEmitter.cs").read_bytes()
        with self.assertRaises(ValueError):
            C.patch(C.patch(source))

    def test_ambiguous_or_changed_growth_is_rejected(self):
        source = (ROOT/"src/Sharpest.Compiler/LlvmEmitter.cs").read_bytes()
        with self.assertRaises(ValueError):
            C.patch(source+source)
        with self.assertRaises(ValueError):
            C.patch(source.replace(b'br label %append', b'br label %changed'))


if __name__ == "__main__":
    unittest.main()
