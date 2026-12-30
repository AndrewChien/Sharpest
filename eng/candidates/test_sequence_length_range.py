"""Reproducibility checks for the isolated internal sequence-length candidate."""
import importlib.util
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
SPEC = importlib.util.spec_from_file_location("sequence_length_range", HERE / "sequence-length-range.py")
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)
SOURCE = HERE.parents[1] / "src/Sharpest.Compiler/LlvmEmitter.cs"


class PatchTests(unittest.TestCase):
    def test_current_and_crlf_sources(self):
        original = SOURCE.read_bytes()
        candidate = MODULE.patch(original)
        self.assertEqual(candidate.count(b"i32 range(i32 0, -2147483648)"), 3)
        self.assertEqual(candidate.count(b"i32 %a{i}_length"), 1)
        unix = MODULE.patch(original.replace(b"\r\n", b"\n").replace(b"\r", b"\n"))
        self.assertEqual(unix.count(b"i32 range(i32 0, -2147483648)"), 3)
        self.assertNotIn(b"\r", unix)
        crlf = original.replace(b"\r\n", b"\n").replace(b"\n", b"\r\n")
        self.assertEqual(MODULE.patch(crlf), unix.replace(b"\n", b"\r\n"))

    def test_rejects_drift_without_mutating_input(self):
        original = SOURCE.read_bytes()
        with self.assertRaises(ValueError):
            MODULE.patch(original.replace(b"%a{i}_capacity", b"%a{i}_capacity_changed", 1))
        self.assertEqual(SOURCE.read_bytes(), original)

    def test_isolated_signature_expectations_and_rejects_second_application(self):
        source = SOURCE.parents[2] / "tests/Sharpest.Compiler.Tests/MultiInputBorrowTests.cs"
        original = source.read_bytes()
        changed = MODULE.signature_tests(original)
        self.assertEqual(changed.count(b"range(i32 0, -2147483648)"), 3)
        with self.assertRaises(ValueError):
            MODULE.signature_tests(changed)
        self.assertEqual(source.read_bytes(), original)
