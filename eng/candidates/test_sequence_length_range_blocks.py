"""Portable blocked-protocol models; no historical archive or native execution required."""
from collections import defaultdict
import copy
import importlib.util
import itertools
import math
from pathlib import Path
import statistics
import struct
import unittest

SPEC = importlib.util.spec_from_file_location("sequence_blocks_tested", Path(__file__).with_name("sequence_length_range_blocks.py"))
B = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(B)


def families():
    data = {name: dict(cases=[dict(name=str(ci), ratio=1, lower=.999, upper=1.001) for ci in range(60)],
        all=dict(ratio=1, lower=.999, upper=1.001)) for name in B.COMPARISONS}
    data["candidate/parent"]["all"]["upper"] = .999
    return data


def records(checking=False):
    rows = B.M.cases()
    return [dict(case=ci, sample=s, block=b, side=k, calls=B.portion(128 if checking else c["calls"], b),
        start=10**9, finish=10**9+B.portion(128 if checking else c["calls"], b)*(100+k))
        for ci, c in enumerate(rows) for s in range(2 if checking else 12) for b in range(6) for k in range(6)]


class BlockProtocolTests(unittest.TestCase):
    def test_every_stage_balances_positions_and_directed_adjacency(self):
        for i in range(7):
            self.assertEqual(B.schedule_check(i), dict(slices=25920, logical_windows=4320,
                per_stage_role_position_count=2, per_stage_directed_adjacency_count=2))
            self.assertEqual(len(list(B.sequence(i, True))), 4320)

    def test_new_sequence_matches_independent_reassembly_of_old_orders(self):
        for i in range(7):
            old = list(B.M.sequence(i))
            groups = defaultdict(list)
            for ci, s, k in old:
                groups[ci, s].append(k)
            ordered = list(dict.fromkeys((ci, s//2) for ci, s, _ in old))
            expected = []
            for ci, stage in ordered:
                for block in range(6):
                    forward = groups[ci, 2*((stage+block) % 6)]
                    for mirror, order in enumerate([forward, forward[::-1]]):
                        expected.extend((ci, 2*stage+mirror, block, side) for side in order)
            self.assertEqual(list(B.sequence(i)), expected)

    def test_invalid_indices_and_budgets_refused(self):
        for i in [-1, 7]:
            with self.assertRaises(ValueError):
                list(B.sequence(i))
        for total, block in [(5, 0), (64, -1), (64, 6), (64.5, 0)]:
            with self.assertRaises(ValueError):
                B.portion(total, block)

    def test_every_original_budget_is_split_without_added_calls(self):
        for total in [128]+[r["calls"] for r in B.M.cases()]:
            actual = [B.portion(total, b) for b in range(6)]
            self.assertEqual(sum(actual), total)
            self.assertLessEqual(max(actual)-min(actual), 1)
            self.assertGreater(min(actual), 0)
        self.assertEqual([B.portion(64, b) for b in range(6)], [10, 11, 11, 10, 11, 11])
        self.assertEqual(B.M.bundle(), struct.pack("<i", 60)+b"".join(struct.pack("<5i", *[c[k] for k in
            ["export", "count", "seed", "calls", "expected"]]) for c in B.M.cases()))

    def test_aggregation_uses_all_raw_ticks_and_preserves_original_budgets(self):
        cases = B.M.cases()
        for checking in [False, True]:
            raw = records(checking)
            times = B.aggregate(raw, cases, checking, 10**7)
            self.assertEqual(len(times), 720 if checking else 4320)
            for (ci, _, k), value in times.items():
                total = 128 if checking else cases[ci]["calls"]
                self.assertAlmostEqual(value, total*(100+k)/10**7)
            self.assertEqual(times, B.aggregate(list(reversed(raw)), cases, checking, 10**7))

    def test_missing_duplicate_changed_budget_and_bad_clock_refused(self):
        raw = records(True)
        invalid = [raw[:-1], raw[:-1]+[raw[0]]]
        changed = copy.deepcopy(raw)
        changed[-1]["calls"] += 1
        invalid.append(changed)
        changed = copy.deepcopy(raw)
        changed[-1]["finish"] = changed[-1]["start"]-1
        invalid.append(changed)
        for bad in invalid:
            with self.assertRaises(ValueError):
                B.aggregate(bad, B.M.cases(), True, 10**7)

    def test_phase_families_expose_opposing_drift_hidden_by_full_median(self):
        processes = []
        for pi in range(7):
            values = {}
            for ci in range(60):
                for sample in range(12):
                    for side, factor in enumerate([1, 1, .98, .98, .9, .9]):
                        phase = 1.07**(1 if sample < 6 else -1) if side == 1 else 1
                        split = math.exp((1 if sample % 2 else -1)*(side+1)*.01)
                        values[ci, sample, side] = (pi+1)*(ci+1)*(sample//2+1)*factor*phase*split
            processes.append(values)
        data = B.summarize(processes, B.M.cases())
        expected = {name: 1 for name in B.COMPARISONS}
        expected.update({"parent-aa:early": 1.07, "parent-aa:late": 1/1.07,
            "candidate/parent": .98, "candidate/rust": .98/.9, "parent/rust": 1/.9})
        self.assertEqual(set(data), set(expected))
        for name, ratio in expected.items():
            self.assertAlmostEqual(data[name]["all"]["ratio"], ratio)
            self.assertEqual(len(data[name]["all"]["process_logs"]), 7)
            self.assertTrue(all(abs(c["ratio"]-ratio) < 1e-12 for c in data[name]["cases"]))
        decision = B.verdict(data, [], [])
        self.assertFalse(decision["qualified"])
        self.assertTrue(any(r["comparison"] == "parent-aa:early" for r in decision["aa_failed"]))
        self.assertFalse(any(r["comparison"] == "parent-aa" for r in decision["aa_failed"]))

    def test_732_endpoint_bounds_match_all_ordered_resamples(self):
        logs = [math.log(v) for v in [.94, .97, .99, 1, 1.02, 1.06, 1.11]]
        values = sorted(math.exp(sum(sample)/7) for sample in itertools.product(logs, repeat=7))
        tail = .05/1464
        expected = [math.exp(statistics.mean(logs)), values[math.floor(tail*7**7)], values[math.ceil((1-tail)*7**7)-1]]
        actual = B.bounds(logs)
        for key, value in zip(["ratio", "lower", "upper"], expected):
            self.assertAlmostEqual(actual[key], value, places=13)
        self.assertEqual(actual["process_logs"], logs)
        for invalid in [[0]*6, [0]*6+[math.nan]]:
            with self.assertRaises(ValueError):
                B.bounds(invalid)

    def test_each_full_or_phase_aa_endpoint_blocks_qualification(self):
        for name in [n for n in B.COMPARISONS if "-aa" in n]:
            for aggregate in [False, True]:
                data = families()
                (data[name]["all"] if aggregate else data[name]["cases"][-1])["upper"] = 1.031
                result = B.verdict(data, [], [])
                self.assertFalse(result["qualified"])
                self.assertFalse(result["candidate_gate"])

    def test_slice_or_logical_shortness_blocks_qualification(self):
        for slices, windows in [([dict(ms=.049)], []), ([], [dict(ms=.99)])]:
            result = B.verdict(families(), slices, windows)
            self.assertFalse(result["qualified"])
            self.assertEqual(result["short_slices"], slices)
            self.assertEqual(result["short_windows"], windows)

    def test_parent_and_rust_protection_and_no_automatic_adoption(self):
        good = B.verdict(families(), [], [])
        self.assertTrue(good["candidate_gate"])
        self.assertFalse(good["adopted"])
        self.assertFalse(good["whole_language_acceptance"])
        for name, aggregate, upper in [("candidate/parent", False, 1.051), ("candidate/parent", True, 1.001), ("candidate/rust", True, 1.101)]:
            data = families()
            (data[name]["all"] if aggregate else data[name]["cases"][-1])["upper"] = upper
            self.assertFalse(B.verdict(data, [], [])["candidate_gate"])
        data = families()
        for name in ["candidate/rust", "parent/rust"]:
            data[name]["cases"][-1]["upper"] = 1.251
        self.assertTrue(all(len(v) == 1 for v in B.verdict(data, [], [])["rust_case_exceedances"].values()))

    def test_wire_layout_scope_and_qualification_are_explicit(self):
        self.assertEqual(B.ROW.size, 60)
        self.assertEqual(len(B.COMPARISONS), 12)
        self.assertEqual(sum("-aa" in n for n in B.COMPARISONS), 9)
        self.assertEqual(B.policy()["comparison_families"]*B.policy()["endpoints_per_family"], 732)
        self.assertEqual((B.policy()["minimum_slice_ms"], B.policy()["minimum_window_ms"]), (.05, 1))
        self.assertEqual(set(B.SOURCES)-set(B.M.SOURCES), {"eng/candidates/"+n for n in
            ["sequence_length_range_blocks.py", "SequenceLengthRangeBlockHost.rs", "test_sequence_length_range_blocks.py"]})


if __name__ == "__main__":
    unittest.main()
