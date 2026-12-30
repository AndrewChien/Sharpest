"""Check the split growth patch against the unmodified production emitter."""
import importlib.util
from pathlib import Path
import unittest

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
spec = importlib.util.spec_from_file_location("list_split_patch_tests", HERE/"list-add-split-growth.py")
C = importlib.util.module_from_spec(spec)
spec.loader.exec_module(C)


class SplitPatchTests(unittest.TestCase):
    def source(self):
        return (ROOT/"src/Sharpest.Compiler/LlvmEmitter.cs").read_bytes()

    def test_the_list_location_does_not_escape_into_growth(self):
        result = C.patch(self.source()).decode().replace('\r\n', '\n')
        start = result.index('            // Only Add\'s full branch')
        end = result.index('            Line($"define internal void @sharpest_list_add', start)
        helper = result[start:end]
        self.assertIn('ptr %data, i32 %capacity', helper)
        self.assertIn('ret { ptr, i32 } %pair', helper)
        self.assertNotIn('%count', helper)
        self.assertNotIn('%list', helper)

    def test_all_other_source_bytes_are_preserved(self):
        source = self.source()
        result = C.patch(source)
        before = source.index(b'            Line($"define internal void @sharpest_list_add')
        after = source.index(b'    private void EmitIteratorDropHelpers', before)
        self.assertEqual(source[:before], result[:before])
        self.assertEqual(source[after:], result[result.index(b'    private void EmitIteratorDropHelpers'):])

    def test_lf_crlf_and_mixed_newlines(self):
        source = self.source()
        for data in [source, source.replace(b'\r\n', b'\n'), source.replace(b'\r\n', b'\n').replace(b'\n', b'\r\n')]:
            result = C.patch(data)
            self.assertEqual(result.count(b'@sharpest_list_grow{id}'), 2)
            self.assertNotIn(b'load %sharpest.list, ptr %list) noinline cold', result)

    def test_repeated_and_ambiguous_patches_fail(self):
        source = self.source()
        for data in [C.patch(source), source+source]:
            with self.assertRaises(ValueError):
                C.patch(data)


if __name__ == "__main__":
    unittest.main()
