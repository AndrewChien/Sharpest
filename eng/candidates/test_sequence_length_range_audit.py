"""Independent audit models; native streams are checked separately after the fixed batch."""
import importlib.util
import io
import itertools
import math
from pathlib import Path
import struct
import unittest


def load(name, filename):
    spec = importlib.util.spec_from_file_location(name, Path(__file__).with_name(filename))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


A = load("range_independent_audit", "sequence_length_range_audit.py")
M = load("range_protocol_reference", "sequence_length_range_timing.py")


class IndependentAuditTests(unittest.TestCase):
    def test_separate_oracle_and_fixed_budget(self):
        self.assertEqual(A.cases(), M.cases())
        values = {c["name"]: c for c in A.cases()}
        self.assertEqual(values["full-1-15"]["expected"], 7764)
        self.assertEqual(values["grow-1-0"]["expected"], 2644)
        self.assertEqual(values["entries-1-15"]["expected"], 41044)
        self.assertEqual(values["prefix-4096-0"]["calls"], 262144)

    def test_separate_schedule_matches_every_native_window(self):
        for index in range(7):
            for checking in [False, True]:
                actual = list(A.schedule(index, checking))
                self.assertEqual(actual, list(M.sequence(index, checking)))
                self.assertEqual(len(actual), 720 if checking else 4320)

    def test_weighted_intervals_match_all_ordered_resamples(self):
        logs = [math.log(x) for x in [.94, .97, .99, 1, 1.02, 1.06, 1.11]]
        values = sorted(math.exp(sum(sample)/7) for sample in itertools.product(logs, repeat=7))
        self.assertEqual(len(values), 823543)
        tail = .05/732
        expected = [math.exp(sum(logs)/7), values[math.floor(tail*823543)], values[math.ceil((1-tail)*823543)-1]]
        for actual, target in zip(A.interval(logs), expected):
            self.assertTrue(math.isclose(actual, target, rel_tol=1e-13, abs_tol=1e-15))

    def test_constant_interval_preserves_ratio(self):
        for value in A.interval([math.log(.98)]*7):
            self.assertAlmostEqual(value, .98)

    def test_truncated_and_unbounded_records_refused(self):
        self.assertEqual(A.exact(io.BytesIO(b"1234"), 4), b"1234")
        for stream in [io.BytesIO(), io.BytesIO(b"123")]:
            with self.assertRaises(ValueError):
                A.exact(stream, 4)
        for size in [0, 100000]:
            with self.assertRaises(ValueError):
                A.obj(io.BytesIO(struct.pack("<I", size)))


if __name__ == "__main__":
    unittest.main()
