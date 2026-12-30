"""Diagnostic models run without any historical archive, compiler or native target."""
import copy
import importlib.util
import math
from pathlib import Path
import tempfile
import unittest

SPEC = importlib.util.spec_from_file_location("sequence_range_diagnostic", Path(__file__).with_name("sequence_length_range_diagnose.py"))
D = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(D)


def observations(paired=None, split=None):
    paired = paired or [0.01, -0.02, 0.03, -0.04, 0.05, -0.06]
    split = split or [0.10, -0.11, 0.12, -0.13, 0.14, -0.15]
    rows = []
    for j in range(6):
        for mirror in range(2):
            for side in [0, 1]:
                position = (1 if side else 4) if mirror == 0 else (4 if side else 1)
                log = paired[j] + (1 if mirror == 0 else -1)*split[j]
                rows.append(dict(case=0, sample=2*j+mirror, side=side, position=position,
                    ordinal=12*j+6*mirror+position, start=100*(12*j+6*mirror+position),
                    wall_ms=10*math.exp(log) if side else 10))
    return rows


class DiagnosticTests(unittest.TestCase):
    def test_central_pairs_are_third_and_fourth_of_six(self):
        result = D.cell(observations(), 1, 0, 1000)
        self.assertEqual(result["central_pairs"], [1, 0])
        self.assertAlmostEqual(result["log"], -.005)
        self.assertAlmostEqual(result["ratio"], math.exp(-.005))
        self.assertEqual(len(result["mirrors"]), 6)

    def test_each_mirror_keeps_signed_lags_split_and_all_references(self):
        rows = observations()
        result = D.cell(rows, 1, 0, 1000)
        self.assertAlmostEqual(result["mirrors"][0]["mirror_split_log"], .10)
        self.assertEqual(result["mirrors"][0]["numerator_ordinals"], [1, 10])
        self.assertEqual(result["mirrors"][0]["denominator_ordinals"], [4, 7])
        self.assertEqual(result["mirrors"][0]["start_lag_ms"], [-300, 300])
        self.assertEqual(len({v for m in result["mirrors"] for key in ["numerator_ordinals", "denominator_ordinals"] for v in m[key]}), 24)

    def test_opposite_splits_cancel_without_discarding_extreme_windows(self):
        result = D.cell(observations([.02]*6, [2]*6), 1, 0, 1000)
        self.assertAlmostEqual(result["ratio"], math.exp(.02))
        self.assertTrue(all(m["logs"][0] > 0 > m["logs"][1] for m in result["mirrors"]))
        self.assertEqual(len(result["mirrors"]), 6)

    def test_ties_keep_deterministic_central_references(self):
        result = D.cell(observations([0]*6, [0]*6), 1, 0, 1000)
        self.assertEqual(result["central_pairs"], [2, 3])
        self.assertEqual(result["ratio"], 1)

    def test_swapping_roles_inverts_the_original_median(self):
        rows = observations()
        first, second = D.cell(rows, 1, 0, 1000), D.cell(rows, 0, 1, 1000)
        self.assertAlmostEqual(first["log"], -second["log"])
        self.assertAlmostEqual(first["ratio"]*second["ratio"], 1)

    def test_missing_duplicate_and_nonmirrored_cells_refused(self):
        rows = observations()
        invalid = [rows[:-1], rows[:-1]+[rows[0]]]
        broken = copy.deepcopy(rows)
        broken[0]["position"] = 0
        invalid.append(broken)
        for selected in invalid:
            with self.subTest(selected=selected[-1]), self.assertRaises(ValueError):
                D.cell(selected, 1, 0, 1000)

    def test_spread_preserves_signed_values_and_rejects_nonfinite(self):
        self.assertEqual(D.spread([-3, 0, 2, 8]), dict(count=4, minimum=-3, median=1, maximum=8))
        for values in [[], [math.inf], [math.nan]]:
            with self.assertRaises(ValueError):
                D.spread(values)

    def test_every_family_case_and_process_retains_original_statistics(self):
        cases = [dict(name=f"case-{ci}") for ci in range(60)]
        processes = []
        for pi in range(7):
            rows = []
            for ci in range(60):
                for sample in range(12):
                    for side in range(6):
                        position = side if sample % 2 == 0 else 5-side
                        ordinal = 72*ci+6*sample+position
                        rows.append(dict(case=ci, sample=sample, side=side, position=position, ordinal=ordinal,
                            start=100*ordinal, wall_ms=10*math.exp(pi*.01+side*.03+sample*.001)))
            processes.append(dict(metadata=dict(Frequency=1000), rows=rows))
        original = dict(families={name: dict(all=dict(marker="retained"), cases=[dict(name=c["name"],
            ratio=math.exp((num-den)*.03), lower=.9, upper=1.2, process_logs=[(num-den)*.03]*7) for c in cases])
            for name, (num, den) in D.COMPARISONS.items()})
        report = D.families(processes, cases, original)
        self.assertEqual(set(report), set(D.COMPARISONS))
        self.assertEqual(sum(len(f["cases"]) for f in report.values()), 360)
        self.assertEqual(sum(len(c["cells"]) for f in report.values() for c in f["cases"]), 2520)
        for family in report.values():
            self.assertEqual(family["all"], dict(marker="retained"))
            for case in family["cases"]:
                self.assertEqual((case["original"]["lower"], case["original"]["upper"]), (.9, 1.2))
                self.assertEqual(len(case["process_ratios"]), 7)
        original["families"]["rust-aa"]["cases"][-1]["process_logs"][-1] += .1
        with self.assertRaisesRegex(ValueError, "Original process median"):
            D.families(processes, cases, original)

    def test_unpinned_auditor_is_rejected_before_import(self):
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder)/"must_not_import.py"
            source.write_text("raise RuntimeError('imported')", encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "before import"):
                D.analyze(Path(folder), "unused", source, "0"*64)

    def test_process_stages_keep_all_windows_and_pair_order(self):
        processes = []
        for pi in range(7):
            wall = 4 if pi == 0 else 2
            rows = [dict(case=ci, side=side, sample=sample, wall_ms=wall, observation_ms=wall+.01,
                thread_ticks=0, process_ticks=0, signed_wall_minus_thread_ms=wall, raw_cycle_delta=123)
                for ci in range(60) for side in range(6) for sample in range(12)]
            processes.append(dict(metadata=dict(Start=0, Frequency=1000), finish=4320*wall+1000,
                launch=dict(elapsed_seconds=4320*wall/1000+2), rows=rows))
        report = D.accounting(processes)
        self.assertEqual(report["all_windows"]["zero_thread_windows"], 30240)
        self.assertEqual(report["all_windows"]["negative_signed_gap_windows"], 0)
        for pi, row in enumerate(report["process_stages"]):
            factor = 2 if pi == 0 else 1
            self.assertAlmostEqual(row["windows_seconds"], 8.64*factor)
            self.assertAlmostEqual(row["outside_windows_seconds"], 1)
            self.assertEqual(row["normalized_case_role_medians"]["median"], factor)
            self.assertEqual(row["case_roles_above_1_03"], 360 if pi == 0 else 0)
            for seconds in row["pair_windows_seconds"]:
                self.assertAlmostEqual(seconds, 1.44*factor)


if __name__ == "__main__":
    unittest.main()
