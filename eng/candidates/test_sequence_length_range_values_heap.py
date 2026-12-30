"""Joint value/heap acceptance models without native tools or historical archives."""
import copy
import unittest

import sequence_length_range_values_heap as M


def frame(model, output=7):
    before = {name: [0x1000+8*i, 0x10000+8*i] for i, name in enumerate(sorted(M.IMPORTS))}
    active = {name: [v[0], v[1]+0x10000] for name, v in before.items()}
    counters = dict(PrimaryBaseline="Rust", Export="full", Count=1, Seed=7, Output=output, PeakLiveHeapBytes=32, **model)
    return dict(Before=before, Active=active, After=copy.deepcopy(before), Counters=counters)


class JointValueHeapTests(unittest.TestCase):
    def test_normal_and_short_returns_use_same_complete_allocation_model(self):
        model = M.H.resource_model("full", 1, 7, False)
        for output in [7, -1]:
            row = frame(model, output)
            slots = {name: value[0] for name, value in row["Before"].items()}
            self.assertEqual(M.check(row, model, "full", 1, 7, output, slots), row["Counters"])

    def test_inactive_wrong_slot_missing_and_unrestored_hooks_refused(self):
        row = frame(M.H.resource_model("full", 1, 7, False))
        slots = {name: value[0] for name, value in row["Before"].items()}
        invalid = []
        for area, key, value in [("Active", "HeapAlloc", row["Before"]["HeapAlloc"]),
                ("After", "HeapFree", row["Active"]["HeapFree"]), ("Before", "HeapReAlloc", [999, 0x10000])]:
            changed = copy.deepcopy(row)
            changed[area][key] = value
            invalid.append(changed)
        changed = copy.deepcopy(row)
        del changed["Active"]["HeapFree"]
        invalid.append(changed)
        for changed in invalid:
            with self.assertRaises(ValueError):
                M.frame(changed, slots)
        with self.assertRaises(ValueError):
            M.frame(row, slots, {name: [v[0], v[1]+8] for name,v in row["Before"].items()})

    def test_balanced_but_wrong_counts_flags_peaks_and_identity_refused(self):
        model = M.H.resource_model("full", 1, 7, False)
        row = frame(model)
        slots = {name: value[0] for name, value in row["Before"].items()}
        for key, value in [("RemainingBlocks", 1), ("RemainingRequestedBytes", 4), ("Allocations", 1), ("Frees", 1),
                ("Reallocations", True), ("PeakLiveRequestedBytes", 8), ("PeakLiveHeapBytes", 11),
                ("Export", "spare"), ("Seed", 8), ("Output", -1), ("AllocationHistogram", {"8/0": 1, "4/0": 1})]:
            changed = copy.deepcopy(row)
            changed["Counters"][key] = value
            with self.subTest(key=key), self.assertRaises(ValueError):
                M.check(changed, model, "full", 1, 7, 7, slots)

    def test_model_retains_rust_first_growth_difference_and_empty_storage(self):
        a, b = [M.H.resource_model("grow", 2, 7, rust) for rust in [False, True]]
        self.assertEqual((a["PeakLiveRequestedBytes"], b["PeakLiveRequestedBytes"]), (64, 112))
        self.assertEqual(M.H.resource_model("grow", 0, 7, False)["TotalRequestedBytes"], 24)
        for rust in [False, True]:
            self.assertEqual(M.H.resource_model("entries", 17, 0, rust)["RemainingBlocks"], 0)

    def test_summaries_sum_requests_and_keep_maximum_peak(self):
        rows = [M.H.resource_model("grow", n, 7, False) for n in [0, 1, 2]]
        actual = M.summarize(rows)
        self.assertEqual(actual["rows"], 3)
        self.assertEqual(actual["TotalRequestedBytes"], 96)
        self.assertEqual(actual["PeakLiveRequestedBytes"], 64)
        self.assertEqual(M.summarize([])["PeakLiveRequestedBytes"], 0)


if __name__ == "__main__":
    unittest.main()
