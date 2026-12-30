"""Composition, preservation and frozen-source contracts; native tests run in the candidate gate."""
import sys,tempfile,unittest
from pathlib import Path
from unittest import mock
sys.dont_write_bytecode=True
import study as S
M=S.load('guard_store_tests',Path(__file__).with_name('guard-store.py'))


class Models(unittest.TestCase):
    def test_composition_is_exact_and_preserves_line_endings(self):
        for nl in [b'\n',b'\r\n']:
            original=b'prefix'+nl+M.E.PATCH_FROM+nl+M.P.MARKER+nl+b'suffix'
            expected=b'prefix'+nl+M.E.PATCH_TO+nl+M.P.REPLACEMENT.replace(b'\n',nl)+nl+b'suffix'
            self.assertEqual(M.patch(original),expected)
            for invalid in [original+M.E.PATCH_FROM,original+M.P.MARKER,original.replace(M.P.MARKER,b'')]:
                with self.assertRaises(ValueError):M.patch(invalid)

    def test_historic_candidates_keep_their_own_policies_and_patches(self):
        store=S.load('independent_store',Path(__file__).with_name('store-paths.py'))
        self.assertNotEqual(store.policy(),M.policy());self.assertNotEqual(M.E.policy(),M.policy())
        original=M.E.PATCH_FROM+b'\n'+M.P.MARKER
        self.assertIn(M.E.PATCH_FROM,store.patch(original));self.assertNotIn(M.E.PATCH_TO,store.patch(original))
        self.assertIn(M.P.MARKER,M.E.candidate_source(original))

    def test_frozen_sources_include_both_native_suites_and_no_performance_adoption(self):
        self.assertTrue(all(path.is_file() for path in M.sources().values()))
        self.assertTrue({'StorePathCandidateTests.cs','GuardStoreCandidateTests.cs','cleanup.py','store-paths.py','guard-store.py','Utf8.sp'}<=M.sources().keys())
        for key in ['timed','performance_acceptance','production_change','adopted']:self.assertFalse(M.policy()[key])
        with tempfile.TemporaryDirectory() as temp:
            folder=Path(temp);(folder/'GuardStoreCandidateTests.cs').write_bytes(b'frozen')
            with mock.patch.object(M,'HERE',folder),mock.patch.object(M.S,'ROOT',folder/'missing'):
                self.assertEqual(M.sources()['GuardStoreCandidateTests.cs'].read_bytes(),b'frozen')

    def test_unrelated_functions_and_attribute_changes_are_rejected(self):
        with tempfile.TemporaryDirectory() as temp:
            folder=Path(temp)
            (folder/'sharpest-parent-o2.codegen.ll').write_text('define i32 @keep() {\n ret i32 1\n}\n')
            for altered in ['define i32 @keep() {\n ret i32 2\n}\n','define i32 @keep() noinline {\n ret i32 1\n}\n']:
                (folder/'sharpest-store-o2.codegen.ll').write_text(altered)
                with self.assertRaisesRegex(ValueError,'Unrelated'):M.changes(folder,2)

    def test_o0_requires_identical_input_ir_and_object(self):
        with tempfile.TemporaryDirectory() as temp:
            folder=Path(temp)
            for kind in ['parent','store']:
                for suffix in ['.ll','.codegen.ll']:(folder/f'sharpest-{kind}-o0{suffix}').write_text('define void @f() {\n ret void\n}\n')
                (folder/f'sharpest-{kind}-o0.obj').write_bytes(kind.encode())
            with self.assertRaisesRegex(ValueError,'O0 exact'):M.changes(folder,0)
            (folder/'sharpest-store-o0.ll').write_text('changed')
            with self.assertRaisesRegex(ValueError,'input IR'):M.changes(folder,0)


if __name__=='__main__':unittest.main()
