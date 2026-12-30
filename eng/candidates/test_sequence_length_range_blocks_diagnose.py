"""Blocked diagnosis models; no historical archive, compiler or native target."""
import copy
import importlib.util
import math
from pathlib import Path
import sys
import tempfile
import unittest

SPEC = importlib.util.spec_from_file_location("blocked_diagnostic_models", Path(__file__).with_name("sequence_length_range_blocks_diagnose.py"))
D = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(D)


def records(ci=0, scales=None):
    scales = scales or [1]*6
    rows = []
    for stage in range(6):
        for block in range(6):
            for mirror in range(2):
                for side in range(6):
                    position = side if mirror == 0 else 5-side
                    ordinal = 432*ci+72*stage+12*block+6*mirror+position
                    start = 100000*ordinal
                    rows.append(dict(case=ci, sample=2*stage+mirror, block=block, side=side,
                        position=position, ordinal=ordinal, start=start,
                        finish=start+(block+1)*scales[side], calls=10+block % 2))
    return rows


def selected(rows, num=1, den=0):
    return [r for r in rows if r["side"] in [num, den]]


def work_processes(scale=1, frequency=1000):
    rows = [r for ci in range(60) for r in records(ci)]
    processes = [dict(metadata=dict(Frequency=1000), rows=rows) for _ in range(7)]
    changed = [dict(r, finish=r["start"]+(r["finish"]-r["start"])*(scale if r["sample"]//2 == 1 else 1)) for r in rows]
    processes[5] = dict(metadata=dict(Frequency=frequency), rows=changed)
    return processes


class BlockedDiagnosticTests(unittest.TestCase):
    def test_equal_work_keeps_raw_ticks_and_exposes_a_shared_phase_change(self):
        p = work_processes(scale=2)
        result = D.phase_work(p)
        stage = result["processes"][5]["stages"][1]
        self.assertEqual(stage["per_role_ticks"], [5040]*6)
        self.assertEqual(stage["per_role_calls"], [7560]*6)
        self.assertEqual(stage["descriptive_role_ratios"], [2]*6)
        self.assertEqual(stage["descriptive_common_scale"], 2)
        self.assertEqual(stage["descriptive_residuals"], [1]*6)
        self.assertEqual(p[5]["rows"][0]["finish"]-p[5]["rows"][0]["start"], 1)

    def test_equal_work_uses_each_process_frequency_before_reference_scaling(self):
        p = work_processes()
        p[5] = dict(metadata=dict(Frequency=2000), rows=[dict(r, finish=r["start"]+2*(r["finish"]-r["start"])) for r in p[5]["rows"]])
        result = D.phase_work(p)
        self.assertEqual(result["processes"][5]["stages"][1]["descriptive_role_ratios"], [1]*6)
        self.assertEqual(result["processes"][5]["stages"][1]["per_role_ticks"], [5040]*6)

    def test_equal_work_refuses_missing_blocks_unequal_budgets_and_bad_clocks(self):
        for key, value in [("calls", 999), ("sample", 12), ("side", 6), ("finish", 0)]:
            p = work_processes()
            p[5]["rows"][0][key] = value
            with self.subTest(key=key), self.assertRaises(ValueError):
                D.phase_work(p)
        p = work_processes()
        p[5]["rows"].pop()
        with self.assertRaises(ValueError):
            D.phase_work(p)
        p = work_processes(frequency=0)
        with self.assertRaises(ValueError):
            D.phase_work(p)
        with self.assertRaises(ValueError):
            D.phase_work(work_processes()[:-1])

    def test_role_specific_change_is_preserved_in_residuals(self):
        p = work_processes()
        for r in p[5]["rows"]:
            if r["sample"]//2 == 1 and r["side"] == 0:
                r["finish"] = r["start"]+2*(r["finish"]-r["start"])
        result = D.phase_work(p)["processes"][5]["stages"][1]
        self.assertEqual(result["descriptive_role_ratios"], [2, 1, 1, 1, 1, 1])
        self.assertAlmostEqual(result["descriptive_common_scale"], 2**(1/6))
        self.assertAlmostEqual(result["descriptive_residuals"][0], 2**(5/6))

    def test_six_integer_sums_precede_log_ratios(self):
        rows = selected(records())
        for r in rows:
            r["finish"] = r["start"]+([100, 1, 1, 1, 1, 1][r["block"]] if r["side"] else 10)
        result = D.cell(rows, 1, 0, 1000)
        self.assertAlmostEqual(result["ratio"], 105/60)
        pair = result["pairs"][0]
        self.assertEqual(pair["numerator_ticks"], [105, 105])
        self.assertEqual(pair["denominator_ticks"], [60, 60])
        self.assertNotAlmostEqual(result["ratio"], math.exp(sum(math.log(b["descriptive_paired_ratio"]) for b in pair["blocks"])/6))
        # The arithmetic mean happens to agree for equal denominator blocks;
        # unequal denominators demonstrate why neither block mean is the statistic.
        rows[0]["finish"] += 500
        result = D.cell(rows, 1, 0, 1000)
        descriptive_mean = sum(b["descriptive_paired_ratio"] for b in result["pairs"][0]["blocks"])/6
        self.assertNotAlmostEqual(result["pairs"][0]["ratio"], descriptive_mean)

    def test_all_slice_references_signed_lags_and_shares_retained(self):
        rows = selected(records(scales=[2, 3, 1, 1, 1, 1]))
        result = D.cell(rows, 1, 0, 1000)
        block = result["pairs"][0]["blocks"][0]
        self.assertEqual(block["numerator_ordinals"], [1, 10])
        self.assertEqual(block["denominator_ordinals"], [0, 11])
        self.assertEqual(block["start_lag_ms"], [100000, -100000])
        self.assertEqual(block["delta_ticks"], [1, 1])
        refs = [v for p in result["pairs"] for b in p["blocks"] for k in ["numerator_ordinals", "denominator_ordinals"] for v in b[k]]
        self.assertEqual(set(refs), {r["ordinal"] for r in rows})
        self.assertEqual(len(refs), 144)
        for pair in result["pairs"]:
            for key in ["numerator_shares", "denominator_shares"]:
                for mirror in range(2):
                    self.assertAlmostEqual(sum(b[key][mirror] for b in pair["blocks"]), 1)

    def test_full_phase_central_references_and_ties_are_deterministic(self):
        pairs = [dict(stage=i, paired_log=v) for i, v in enumerate([.3, -.2, .1, -.4, .5, -.6])]
        self.assertEqual(D.central(pairs, list(range(6)))["central_stages"], [1, 2])
        self.assertEqual(D.central(pairs, [0, 1, 2])["central_stages"], [2])
        self.assertEqual(D.central(pairs, [3, 4, 5])["central_stages"], [3])
        tied = [dict(stage=i, paired_log=0) for i in reversed(range(6))]
        self.assertEqual(D.central(tied, list(range(6)))["central_stages"], [2, 3])
        self.assertEqual(D.central(tied, [3, 4, 5])["central_stages"], [4])
        for stages in [[0, 0, 1], [0, 1], [0, 1, 6]]:
            with self.assertRaises(ValueError):
                D.central(pairs, stages)

    def test_swapped_roles_invert_paired_and_median_logs(self):
        rows = selected(records(scales=[2, 3, 1, 1, 1, 1]))
        forward, reverse = D.cell(rows, 1, 0, 1000), D.cell(rows, 0, 1, 1000)
        self.assertAlmostEqual(forward["log"], -reverse["log"])
        for a, b in zip(forward["pairs"], reverse["pairs"]):
            self.assertAlmostEqual(a["paired_log"], -b["paired_log"])

    def test_missing_duplicate_nonmirror_budget_and_clock_refused(self):
        rows = selected(records())
        invalid = [rows[:-1], rows[:-1]+[rows[0]]]
        for key, value in [("position", 4), ("calls", 99), ("finish", rows[0]["start"]), ("case", 1)]:
            changed = copy.deepcopy(rows)
            changed[0][key] = value
            invalid.append(changed)
        for changed in invalid:
            with self.subTest(last=changed[-1]), self.assertRaises(ValueError):
                D.cell(changed, 1, 0, 1000)
        with self.assertRaises(ValueError):
            D.cell(rows, 1, 0, 0)

    def test_phase_point_signs_are_separate_from_interval_failures(self):
        def row(ci, lower, upper, log):
            return dict(original=dict(name=f"case-{ci}", lower=lower, upper=upper),
                cells=[dict(ratio=math.exp(log), log=log) for _ in range(7)])
        output = {}
        for name in ["parent-aa", "candidate-aa", "rust-aa"]:
            output[name] = dict(cases=[row(0, .99, 1.01, 0), row(1, .95, 1.01, 0)])
            output[name+":early"] = dict(cases=[row(0, .99, 1.01, .001), row(1, .95, 1.01, .001)])
            output[name+":late"] = dict(cases=[row(0, .99, 1.01, -.001), row(1, .99, 1.05, .002)])
        result = D.relationships(output)
        self.assertEqual(sum(r["count"] for r in result["counts"]), 6)
        for r in result["cases"]:
            self.assertEqual(r["opposite_phase_points"], list(range(7)) if r["case"] == 0 else [])
            self.assertEqual(r["phase_pattern"], "neither" if r["case"] == 0 else "both")
            self.assertEqual(r["full_failed"], r["case"] == 1)
        self.assertFalse(D.failed(dict(lower=1/1.03, upper=1.03)))

    def test_all_families_cases_processes_and_original_intervals_retained(self):
        cases = [dict(name=f"case-{ci}") for ci in range(60)]
        rows = [r for ci in range(60) for r in records(ci, [1, 2, 3, 4, 5, 6])]
        processes = [dict(metadata=dict(Frequency=1000), rows=rows) for _ in range(7)]
        original = dict(families={})
        for name, (num, den) in D.COMPARISONS.items():
            log = math.log(num+1)-math.log(den+1)
            family = dict(all=dict(marker="kept"), cases=[dict(name=c["name"], ratio=math.exp(log),
                process_logs=[log]*7, lower=.8, upper=1.3) for c in cases])
            original["families"][name] = family
            if name.endswith("-aa"):
                for phase in ["early", "late"]:
                    original["families"][name+":"+phase] = copy.deepcopy(family)
        result = D.families(processes, cases, original)
        self.assertEqual(set(result), set(original["families"]))
        self.assertEqual(sum(len(f["cases"]) for f in result.values()), 720)
        self.assertEqual(sum(len(r["cells"]) for f in result.values() for r in f["cases"]), 5040)
        for name, family in result.items():
            self.assertEqual(family["all"], original["families"][name]["all"])
            for r in family["cases"]:
                self.assertEqual((r["original"]["lower"], r["original"]["upper"]), (.8, 1.3))
                self.assertEqual(len(r["cells"]), 7)
                if ":" in name:
                    self.assertTrue(all("pairs" not in p for p in r["cells"]))
        original["families"]["rust-aa:late"]["cases"][-1]["process_logs"][-1] += .1
        with self.assertRaisesRegex(ValueError, "Every original full and phase process median"):
            D.families(processes, cases, original)

    def test_both_audit_source_pins_checked_before_either_import(self):
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder)/"audit.py"
            helper = source.with_name("sequence_length_range_audit.py")
            source.write_text("raise RuntimeError('auditor imported')", encoding="utf-8")
            helper.write_text("raise RuntimeError('helper imported')", encoding="utf-8")
            for a, h in [("0"*64, D.digest(helper)), (D.digest(source), "0"*64)]:
                with self.assertRaisesRegex(ValueError, "before import"):
                    D.pinned_auditor(source, a, h)

    def test_frozen_helper_used_and_previous_import_restored_on_success_or_error(self):
        key = "sequence_length_range_audit"
        present, previous = key in sys.modules, sys.modules.get(key)
        try:
            with tempfile.TemporaryDirectory() as folder:
                source = Path(folder)/"audit.py"
                helper = source.with_name(key+".py")
                helper.write_text("marker = 'frozen helper'", encoding="utf-8")
                for preexisting in [False, True]:
                    sentinel = object()
                    if preexisting:
                        sys.modules[key] = sentinel
                    else:
                        sys.modules.pop(key, None)
                    for broken in [False, True]:
                        source.write_text("import sequence_length_range_audit as A\n"+
                            ("raise RuntimeError('failed import')\n" if broken else "marker = A.marker\n"), encoding="utf-8")
                        if broken:
                            with self.assertRaisesRegex(RuntimeError, "failed import"):
                                D.pinned_auditor(source, D.digest(source), D.digest(helper))
                        else:
                            module = D.pinned_auditor(source, D.digest(source), D.digest(helper))
                            self.assertEqual(module.marker, "frozen helper")
                        self.assertEqual(key in sys.modules, preexisting)
                        if preexisting:
                            self.assertIs(sys.modules[key], sentinel)
        finally:
            if present:
                sys.modules[key] = previous
            else:
                sys.modules.pop(key, None)


if __name__ == "__main__":
    unittest.main()
