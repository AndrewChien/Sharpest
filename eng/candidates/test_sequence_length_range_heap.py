"""Resource boundaries and false-positive controls for complete sequence task replay."""
import copy
import unittest

import sequence_length_range_heap as H


class ResourceTests(unittest.TestCase):
    def test_task_domains_and_empty_results(self):
        self.assertEqual(len(set(H.matrix())), 240)
        self.assertEqual(len(set(H.matrix("into-array"))), 360)
        for name in ["prefix", "grow", "full", "spare", "entries"]:
            self.assertEqual(H.expected(name, -1, -2**31), 83)
        self.assertEqual(H.expected("full", 1, 7), 3668)
        self.assertEqual(H.expected("entries", 1, 7), 20564)

    def test_rust_and_sharpest_first_growth_have_distinct_capacities(self):
        sharp = H.resource_model("grow", 2, 7, False)
        rust = H.resource_model("grow", 2, 7, True)
        self.assertEqual((sharp["Allocations"], sharp["Frees"], sharp["TotalRequestedBytes"]), (5, 5, 40))
        self.assertEqual((sharp["TotalResizeRequestedBytes"], sharp["PeakLiveRequestedBytes"]), (48, 64))
        self.assertEqual((rust["TotalResizeRequestedBytes"], rust["PeakLiveRequestedBytes"]), (96, 112))
        self.assertEqual((sharp["Reallocations"], rust["Reallocations"]), (1, 1))

    def test_empty_growth_retains_and_releases_initial_storage(self):
        model = H.resource_model("grow", 0, 0, False)
        self.assertEqual((model["Allocations"], model["Frees"], model["PeakLiveRequestedBytes"]), (1, 1, 24))
        self.assertEqual(model["AllocationHistogram"], {"24/0": 1})

    def test_partial_owned_array_shrinks_only_initialized_prefix(self):
        model = H.resource_model("spare", 17, 7, False)
        self.assertEqual((model["Allocations"], model["PeakLiveBlocks"]), (8, 8))
        self.assertEqual((model["TotalRequestedBytes"], model["PeakLiveRequestedBytes"]), (164, 164))
        self.assertEqual((model["Reallocations"], model["TotalResizeRequestedBytes"]), (1, 56))
        self.assertEqual(model["AllocationHistogram"], {"136/0": 1, "4/8": 7})

    def test_empty_conversion_releases_capacity_without_resize_or_payload_drops(self):
        model = H.resource_model("entries", 17, 0, True)
        self.assertEqual((model["Allocations"], model["Frees"], model["TotalRequestedBytes"]), (1, 1, 408))
        self.assertEqual((model["Reallocations"], model["TotalResizeRequestedBytes"]), (0, 0))
        self.assertEqual(model["AllocationHistogram"], {"408/0": 1})

    def test_unbalanced_wrong_value_or_impossible_extent_is_rejected(self):
        model = H.resource_model("spare", 17, 7, False)
        actual = dict(PrimaryBaseline="Rust", Output=123, PeakLiveHeapBytes=176, **model)
        H.check_heap(actual, model, 123)
        for field, value in [("Frees", 7), ("RemainingBlocks", 1), ("Output", 0),
                             ("PeakLiveHeapBytes", 163), ("Reallocations", True)]:
            changed = copy.deepcopy(actual)
            changed[field] = value
            with self.assertRaises(ValueError, msg=field):
                H.check_heap(changed, model, 123)


if __name__ == "__main__":
    unittest.main()
