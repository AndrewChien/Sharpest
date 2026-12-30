"""Lossless probe models; no native tools or historical artifacts required."""
import importlib.util
from pathlib import Path
import unittest

HERE = Path(__file__).resolve().parent
SPEC = importlib.util.spec_from_file_location("sequence_value_models", HERE/"sequence_length_range_values.py")
V = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(V)


class SequenceValueTests(unittest.TestCase):
    def test_full_matrix_covers_all_tasks_growth_edges_and_signed_seeds(self):
        cases = V.matrix("lists")+V.matrix("into-array")
        self.assertEqual(len(cases), 1265)
        self.assertEqual(len({tuple(c.values()) for c in cases}), 1265)
        self.assertEqual({c["Name"] for c in cases}, {"prefix", "grow", "full", "spare", "entries"})
        self.assertTrue({-2**31, 2**31-1, -1, 0, 65535}.issubset({c["Seed"] for c in cases}))
        self.assertTrue({-2**31, -1, 0, 1, 2, 3, 4, 7, 8, 9, 127, 128, 129, 255, 256, 257, 4095, 4096, 4097}.issubset(V.COUNTS))

    def test_payload_records_length_and_every_owned_field_in_order(self):
        self.assertEqual(V.payload("full", 3, 65535), [3, 65535, 16, 33])
        self.assertEqual(V.payload("grow", 2, 65535), [2, 65535, 0, 1, 16, 17, 18])
        self.assertEqual(V.payload("entries", 17, -1), [15]+[v for i in range(15) for v in [(65535+17*i)&65535, (65536+17*i)&65535, (65537+17*i)&65535]])
        for name in ["prefix", "spare", "entries"]:
            self.assertEqual(V.payload(name, 17, 16), [0])
        for name in ["prefix", "grow", "full", "spare", "entries"]:
            self.assertEqual(V.payload(name, -2**31, 15), [0])

    def test_capacities_include_short_exact_slack_and_empty_without_duplicates(self):
        self.assertEqual(V.capacities(1), [0, 1, 6])
        self.assertEqual(V.capacities(4), [0, 3, 4, 9])

    def test_changed_field_can_collide_with_original_sixteen_bit_fold(self):
        for name in ["prefix", "grow", "full", "spare", "entries"]:
            original = V.payload(name, 2, 7)
            corrupt = original.copy()
            corrupt[1] ^= 128
            self.assertNotEqual(original, corrupt)
            self.assertEqual(V.checksum(name, original), V.checksum(name, corrupt))

    def test_probe_generation_keeps_construction_conversion_and_recursive_reads(self):
        for kind in V.NAMES:
            original = (V.ROOT/f"benchmarks/{kind}/Kernels.sp").read_text(encoding="utf-8-sig")
            actual = V.sharpest_source(original, kind)
            for name in V.NAMES[kind]:
                self.assertIn(f"{name.title()}(int count,int seed,Span<int> output)", actual)
            for text in ["Read(in", "ReadEntries(in", "depth-1", "values.Add("]:
                self.assertEqual(actual.count(text), original.count(text))
            self.assertEqual(actual.count("values.IntoArray()"), original.count("values.IntoArray()"))
            self.assertIn("output[3*i+3]=values[i].Tag", actual)
            self.assertIn("output.Length==0", actual)
            with self.assertRaises(ValueError):
                V.sharpest_source(original.replace("int count,int seed", "int count, int seed", 1), kind)

    def test_rust_probes_keep_original_reads_and_make_collision_control_explicit(self):
        for kind in V.NAMES:
            original = (V.ROOT/f"benchmarks/{kind}/main.rs").read_text(encoding="utf-8-sig")
            actual = V.rust_source(original, kind)
            for text in ["read(&", "read_entries(&", "depth-1", "values.push(", "values.into_boxed_slice()"]:
                self.assertEqual(actual.count(text), original.count(text))
            self.assertNotIn("output[1] ^= 128", actual)
            self.assertIn("output[1] ^= 128", V.rust_source(original, kind, True))
            self.assertIn("output.len()-1", actual)
            with self.assertRaises(ValueError):
                V.rust_source(original.replace('pub extern "C" fn', 'pub unsafe extern "C" fn', 1), kind)


if __name__ == "__main__":
    unittest.main()
