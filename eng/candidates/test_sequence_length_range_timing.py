"""Portable models for the prospective native sequence protocol; no historical inputs needed."""
import copy
import importlib.util
import io
import math
from pathlib import Path
import struct
import unittest

SPEC = importlib.util.spec_from_file_location("range_timing_tested", Path(__file__).with_name("sequence_length_range_timing.py"))
M = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(M)


def families():
    value = {name: dict(cases=[dict(name=str(i), lower=.999, upper=1.001, ratio=1)
        for i in range(60)], all=dict(lower=.999, upper=1.001, ratio=1)) for name in M.COMPARISONS}
    value["candidate/parent"]["all"]["upper"] = .999
    return value


class SequenceTimingTests(unittest.TestCase):
    def test_all_seven_complete_balanced_schedules(self):
        for index in range(7):
            self.assertEqual(M.schedule_check(index), dict(windows=4320, role_position_count=2, directed_adjacency_count=2))
            self.assertEqual(len(list(M.sequence(index, True))), 720)
        self.assertNotEqual(list(M.sequence(0)), list(M.sequence(1)))

    def test_invalid_process_index_refused(self):
        for index in [-1, 7]:
            with self.assertRaises(ValueError):
                list(M.sequence(index))

    def test_fixed_complete_cases_and_known_results(self):
        rows = M.cases()
        self.assertEqual(len({r["name"] for r in rows}), 60)
        self.assertEqual({r["count"] for r in rows}, {0, 1, 2, 17, 257, 4096})
        self.assertEqual({r["seed"] for r in rows}, {0, 15})
        self.assertEqual([sum(r["export"] == n for r in rows) for n in range(5)], [12]*5)
        values = {r["name"]: r["expected"] for r in rows}
        self.assertTrue(all(r["expected"] == 83 for r in rows if r["count"] == 0))
        self.assertEqual([values[n] for n in ["full-1-15", "prefix-1-15", "grow-1-0", "entries-1-15"]], [7764, 7764, 2644, 41044])

    def test_budget_accounts_for_early_return_and_keeps_large_tasks(self):
        rows = {r["name"]: r for r in M.cases()}
        self.assertEqual([rows[n]["calls"] for n in ["prefix-4096-0", "prefix-4096-15", "full-4096-15", "grow-4096-0"]],
            [262144, 16384, 64, 64])
        self.assertTrue(all(0 < r["calls"] and (r["calls"]+8)*4 <= 64*1024*1024 for r in rows.values()))

    def test_exact_binary_layout_and_negative_changes_only_expected(self):
        good, wrong = M.bundle(), M.bundle(True)
        self.assertEqual(len(good), 4+60*20)
        self.assertEqual(struct.unpack_from("<i", good)[0], 60)
        self.assertEqual(struct.unpack_from("<5i", good, 4), (0, 0, 0, 262144, 83))
        self.assertEqual(good[:20], wrong[:20])
        self.assertEqual(good[24:], wrong[24:])
        self.assertEqual(struct.unpack_from("<i", wrong, 20)[0], 82)

    def test_full_actual_rle_and_all_guards(self):
        data = struct.pack("<IiI8i", 1, 83, 262144, *([0x5A5A5A5A]*8))
        stream = io.BytesIO(data)
        M.results(stream, dict(expected=83), 262144)
        self.assertEqual(stream.read(), b"")
        for offset in [0, 4, 8, *range(12, 44, 4)]:
            wrong = bytearray(data)
            wrong[offset] ^= 1
            with self.assertRaises(ValueError):
                M.results(io.BytesIO(wrong), dict(expected=83), 262144)
        with self.assertRaises(ValueError):
            M.results(io.BytesIO(data[:-1]), dict(expected=83), 262144)

    def test_each_aa_role_shares_both_paths(self):
        args = M.arguments(Path("inputs"), 0, "check", Path("output"), "guarded")
        self.assertEqual(len(args), 18)
        for start in [1, 5, 9]:
            self.assertEqual(args[start:start+2], args[start+2:start+4])
        self.assertEqual(len(set(args[1:13])), 6)
        self.assertEqual(M.policy()["endpoints_per_family"]*M.policy()["comparison_families"], 366)

    def test_exact_multinomial_weights_and_constant_bounds(self):
        self.assertEqual(len(M.T.weights()), 1716)
        self.assertEqual(sum(w for _, w in M.T.weights()), 7**7)
        result = M.bounds([math.log(1.02)]*7)
        for key in ["lower", "upper", "ratio"]:
            self.assertAlmostEqual(result[key], 1.02)
        for logs in [[0]*6, [0]*6+[float("nan")]]:
            with self.assertRaises(ValueError):
                M.bounds(logs)

    def test_mirrored_statistics_keep_process_as_unit(self):
        processes = []
        for index in range(7):
            rows = {}
            for case in range(60):
                for sample in range(12):
                    for side, factor in enumerate([1, 1, .98, .98, .9, .9]):
                        mirror = math.exp((1 if sample % 2 else -1)*(side+1)*.01)
                        rows[case, sample, side] = (index+1)*(case+1)*(sample//2+1)*factor*mirror
            processes.append(rows)
        result = M.summarize(processes, M.cases())
        for name, ratio in [("parent-aa", 1), ("candidate-aa", 1), ("rust-aa", 1),
            ("candidate/parent", .98), ("candidate/rust", .98/.9), ("parent/rust", 1/.9)]:
            self.assertAlmostEqual(result[name]["all"]["ratio"], ratio)
            self.assertEqual(len(result[name]["all"]["process_logs"]), 7)
            self.assertTrue(all(abs(row["ratio"]-ratio) < 1e-12 for row in result[name]["cases"]))

    def test_any_aa_endpoint_blocks_entire_gate(self):
        for name in ["parent-aa", "candidate-aa", "rust-aa"]:
            for endpoint in ["cases", "all"]:
                data = families()
                (data[name]["cases"][-1] if endpoint == "cases" else data[name]["all"])["lower"] = .96
                result = M.verdict(data, [])
                self.assertFalse(result["qualified"])
                self.assertFalse(result["candidate_gate"])

    def test_short_or_parent_regression_blocks_gate(self):
        self.assertFalse(M.verdict(families(), [dict(ms=.9)])["candidate_gate"])
        for aggregate in [False, True]:
            data = families()
            if aggregate:
                data["candidate/parent"]["all"]["upper"] = 1.001
            else:
                data["candidate/parent"]["cases"][-1]["upper"] = 1.051
            result = M.verdict(data, [])
            self.assertTrue(result["qualified"])
            self.assertFalse(result["candidate_gate"])

    def test_rust_failures_disclosed_and_never_automatically_adopted(self):
        data = families()
        self.assertTrue(M.verdict(data, [])["candidate_gate"])
        data["candidate/rust"]["all"]["upper"] = 1.101
        for name in ["candidate/rust", "parent/rust"]:
            data[name]["cases"][-1]["upper"] = 1.251
        result = M.verdict(data, [])
        self.assertFalse(result["candidate_gate"])
        self.assertEqual([len(v) for v in result["rust_case_exceedances"].values()], [1, 1])
        self.assertFalse(result["adopted"])
        self.assertFalse(result["whole_language_acceptance"])


if __name__ == "__main__":
    unittest.main()
