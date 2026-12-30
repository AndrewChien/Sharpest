"""Portable identity and measurement-boundary tests; no historical inputs."""
import unittest

import list_add_growth_timing as L


def identities():
    early = dict(growth_variant="split", complete_gate=False, production={"src/emitter": "source"},
        candidate_emitter_sha256="patched", compilers={"parent": "p1", "candidate": "c1"})
    gate = dict(early, complete_gate=True, compilers={"parent": "p2", "candidate": "c2"})
    normal = dict(growth_variant="split", complete_gate=False, primary="Rust", origin_identity_sha256="identity",
        origin_manifest_sha256="manifest", compilers=early["compilers"].copy())
    return normal, early, gate


class GrowthTimingTests(unittest.TestCase):
    def test_separate_gate_build_is_allowed_only_with_same_sources(self):
        L.link_identities(*identities(), "identity", "manifest")

    def test_old_missing_gate_field_means_no_full_gate(self):
        data = identities()
        del data[1]["complete_gate"]
        L.link_identities(*data, "identity", "manifest")

    def test_wrong_origin_compiler_or_manifest_is_rejected(self):
        for field in ["origin_identity_sha256", "origin_manifest_sha256", "compilers"]:
            data = identities()
            data[0][field] = {"parent": "p1", "candidate": "other"} if field == "compilers" else "other"
            with self.assertRaises(ValueError):
                L.link_identities(*data, "identity", "manifest")

    def test_location_range_and_invented_gate_claims_are_rejected(self):
        for index in range(3):
            for value in ["location", "sequence-length-range"]:
                data = identities()
                data[index]["growth_variant"] = value
                with self.assertRaises(ValueError):
                    L.link_identities(*data, "identity", "manifest")
            data = identities()
            data[index]["complete_gate"] = not data[index]["complete_gate"]
            with self.assertRaises(ValueError):
                L.link_identities(*data, "identity", "manifest")

    def test_different_production_or_patched_emitter_is_rejected(self):
        for field in ["production", "candidate_emitter_sha256"]:
            data = identities()
            data[2][field] = {"src/emitter": "other"} if field == "production" else "other"
            with self.assertRaises(ValueError):
                L.link_identities(*data, "identity", "manifest")

    def test_statistics_budgets_and_every_qualification_family_stay_fixed(self):
        old, new = L.B.policy(), L.policy()
        self.assertEqual(set(new)-set(old), {"candidate_kind", "evidence"})
        self.assertEqual({k: v for k, v in old.items() if k not in ["checks", "scope"]},
            {k: v for k, v in new.items() if k in old and k not in ["checks", "scope"]})
        self.assertEqual((new["cases"], new["comparison_families"], new["endpoints_per_family"]), (60, 12, 61))
        self.assertEqual(len(L.SOURCES), len(set(L.SOURCES)))
        self.assertEqual(sum("-aa" in n for n in L.B.COMPARISONS), 9)
        self.assertIn("sequence_length_range_blocks_audit.py", " ".join(L.SOURCES))


if __name__ == "__main__":
    unittest.main()
