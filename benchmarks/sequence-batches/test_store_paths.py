"""Candidate packaging contracts; native legality/effects use the isolated C# tests."""
import importlib.util,sys,tempfile,unittest
from pathlib import Path
from unittest import mock
sys.dont_write_bytecode=True
spec=importlib.util.spec_from_file_location('short_store_candidate',Path(__file__).with_name('store-paths.py'));M=importlib.util.module_from_spec(spec);spec.loader.exec_module(M)


class Models(unittest.TestCase):
    def test_patch_preserves_both_line_endings_and_requires_exactly_one_site(self):
        for nl in [b'\n',b'\r\n']:
            original=b'prefix'+nl+M.MARKER+nl+b'suffix'
            self.assertEqual(M.patch(original),b'prefix'+nl+M.REPLACEMENT.replace(b'\n',nl)+nl+b'suffix')
        for original in [b'',M.MARKER+M.MARKER]:
            with self.assertRaises(ValueError):M.patch(original)

    def test_untimed_policy_and_complete_replay_sources(self):
        policy=M.policy()
        for key in ['timed','performance_acceptance','production_change']:self.assertFalse(policy[key])
        self.assertIn('No work-arm cloning',policy['legality']);self.assertIn('No loop-idiom pass',policy['candidate'])
        self.assertEqual(set(M.sources()),{'store-paths.py','test_store_paths.py','cleanup.py','study.py','llvm-helper.py','NativeLlvm.StorePaths.cs','StorePathCandidateTests.cs','Utf8.sp'})
        self.assertTrue(all(path.is_file() for path in M.sources().values()))

    def test_frozen_embedded_library_is_independent_of_inferred_repository_root(self):
        with tempfile.TemporaryDirectory() as temp:
            folder=Path(temp);(folder/'Utf8.sp').write_bytes(b'frozen input')
            with mock.patch.object(M,'HERE',folder),mock.patch.object(M.S,'ROOT',folder/'missing-root'):
                self.assertEqual(M.sources()['Utf8.sp'].read_bytes(),b'frozen input')

    def test_scalar_and_unrelated_definition_changes_rejected(self):
        with tempfile.TemporaryDirectory() as temp:
            folder=Path(temp);original='define i32 @scalar() {\n ret i32 0\n}\n'
            (folder/'sharpest-parent-o2.codegen.ll').write_text(original)
            (folder/'sharpest-store-o2.codegen.ll').write_text(original.replace('i32 0','i32 1'))
            with self.assertRaisesRegex(ValueError,'scalar and unrelated'):M.changes(folder,2)

    def test_o0_requires_exact_actual_parent_object(self):
        with tempfile.TemporaryDirectory() as temp:
            folder=Path(temp)
            for kind in ['parent','store']:
                (folder/f'sharpest-{kind}-o0.codegen.ll').write_text('define void @f() {\n ret void\n}\n')
                (folder/f'sharpest-{kind}-o0.obj').write_bytes(kind.encode())
            with self.assertRaisesRegex(ValueError,'O0 exact'):M.changes(folder,0)

    def test_missing_and_duplicate_nonempty_work_arms_rejected(self):
        with tempfile.TemporaryDirectory() as temp:
            folder=Path(temp)
            before=''.join('define void @sharpest_export_'+name+'_batch() {\n call fastcc ptr @sharpest_alloc_uninit(i64 2)\n call fastcc void @sharpest_dealloc(ptr null)\n'+
                (' call fastcc i16 @s6()\n' if name=='control' else '')+' ret void\n}\n' for name in M.S.NAMES)
            (folder/'sharpest-parent-o2.codegen.ll').write_text(before)
            for replacement in ['', ' call fastcc ptr @sharpest_alloc_uninit(i64 2)\n call fastcc ptr @sharpest_alloc_uninit(i64 2)\n']:
                after=before.replace(' call fastcc ptr @sharpest_alloc_uninit(i64 2)\n',replacement,1)
                (folder/'sharpest-store-o2.codegen.ll').write_text(after)
                with self.assertRaisesRegex(ValueError,'One unchanged allocation'):M.changes(folder,2)


if __name__=='__main__':unittest.main()
