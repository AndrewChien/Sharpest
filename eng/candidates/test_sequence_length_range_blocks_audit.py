"""Independent blocked audit models; no historical inputs or native targets."""
import copy
import importlib.util
import itertools
import math
from pathlib import Path
import statistics
import sys
import unittest

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import sequence_length_range_blocks_audit as A

SPEC = importlib.util.spec_from_file_location("blocked_reference_models", HERE/"sequence_length_range_blocks.py")
B = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(B)


def records():
    return [dict(case=ci, sample=s, block=b, side=k, calls=21+int(b in [2, 5]),
        start=1000*(b+1), finish=1000*(b+1)+10+b) for ci in range(60) for s in range(2) for b in range(6) for k in range(6)]


class IndependentBlockedAuditTests(unittest.TestCase):
    def test_all_independent_orders_match_frozen_protocol(self):
        for index in range(7):
            for checking in [False, True]:
                actual = list(A.schedule(index, checking))
                self.assertEqual(actual, list(B.sequence(index, checking)))
                self.assertEqual(len(actual), 4320 if checking else 25920)
        for index in [-1, 7]:
            with self.assertRaises(ValueError):
                list(A.schedule(index, False))

    def test_independent_oracle_keeps_all_original_tasks(self):
        self.assertEqual(A.A.cases(), B.M.cases())
        self.assertEqual(len(A.A.cases()), 60)

    def test_logical_time_sums_blocks_and_excludes_intervening_gaps(self):
        raw = records()
        result = A.logical(raw, A.A.cases(), True, 1000)
        self.assertEqual(len(result), 720)
        self.assertEqual(set(result.values()), {.075})
        self.assertEqual(result, B.aggregate(raw, A.A.cases(), True, 1000))
        self.assertEqual(result, A.logical(list(reversed(raw)), A.A.cases(), True, 1000))

    def test_actual_budget_quotients_cover_full_fixed_corpus(self):
        cases = A.A.cases()
        raw = [dict(case=ci, sample=s, block=b, side=k, calls=B.portion(c["calls"], b), start=1000, finish=2000+b)
            for ci, c in enumerate(cases) for s in range(12) for b in range(6) for k in range(6)]
        result = A.logical(raw, cases, False, 10**7)
        self.assertEqual(result, B.aggregate(raw, cases, False, 10**7))
        self.assertEqual(len(result), 4320)

    def test_missing_duplicate_bad_budget_and_bad_clock_refused(self):
        raw = records()
        invalid = [raw[:-1], raw[:-1]+[raw[0]]]
        for key, value in [("calls", 999), ("sample", 2), ("finish", 0), ("case", 60)]:
            changed = copy.deepcopy(raw)
            changed[0][key] = value
            invalid.append(changed)
        for changed in invalid:
            with self.assertRaises(ValueError):
                A.logical(changed, A.A.cases(), True, 1000)

    def test_phase_medians_keep_opposing_change_visible(self):
        times = {(ci, sample, side): math.exp((.1 if sample < 6 else -.1) if side == 1 else 0)
            for ci in range(60) for sample in range(12) for side in range(6)}
        for stages, expected in [(list(range(6)), 0), ([0, 1, 2], .1), ([3, 4, 5], -.1)]:
            for log in A.process_logs(times, 1, 0, stages):
                self.assertAlmostEqual(log, expected)

    def test_intervals_match_all_ordered_resamples_for_732_endpoints(self):
        logs = [math.log(x) for x in [.93, .97, .98, 1, 1.04, 1.07, 1.12]]
        values = sorted(math.exp(sum(sample)/7) for sample in itertools.product(logs, repeat=7))
        tail = .05/1464
        expected = [math.exp(statistics.mean(logs)), values[math.floor(tail*823543)], values[math.ceil((1-tail)*823543)-1]]
        for value, target in zip(A.interval(logs), expected):
            self.assertAlmostEqual(value, target, places=13)
        for actual, target in zip(A.interval(logs), [B.bounds(logs)[k] for k in ["ratio", "lower", "upper"]]):
            self.assertAlmostEqual(actual, target, places=13)
        for invalid in [[0]*6, [0]*6+[math.inf]]:
            with self.assertRaises(ValueError):
                A.interval(invalid)


if __name__ == "__main__":
    unittest.main()
