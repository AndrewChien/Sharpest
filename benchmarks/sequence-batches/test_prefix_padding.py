"""Generated COFF/IR models; no archived inputs or target execution required."""
import sys,tempfile,unittest
from pathlib import Path
from unittest import mock
sys.dont_write_bytecode=True
import study as S
HERE=Path(__file__).resolve().parent
M=S.load('prefix_padding_models',HERE/'prefix-padding.py')
T=S.load('prefix_padding_coff_fixture',HERE/'test_function_sections.py')


class Models(unittest.TestCase):
    def test_patch_only_adds_the_one_option_and_preserves_every_other_byte(self):
        for newline in [b'\n',b'\r\n']:
            original=b'unchanged'+newline+M.F.INIT+newline+b'unchanged passes and snapshots'+newline
            actual=M.patch(original)
            self.assertEqual(actual.replace(M.F.PREFIX,M.F.INIT),original)
            self.assertNotIn(M.F.SECTIONS,actual)
            with self.assertRaises(ValueError):M.patch(actual)
            with self.assertRaises(ValueError):M.patch(original+M.F.INIT)

    def test_private_reuse_does_not_change_existing_candidates(self):
        old=S.load('unmodified_section_candidate',HERE/'function-sections.py')
        self.assertIn('One named .text',old.policy()['candidate'])
        self.assertIn('Generic invariant store-cycle',old.P.policy()['candidate'])
        self.assertEqual(M.F.P.policy(),M.G.policy())
        self.assertIs(M.F.patch,M.patch);self.assertIsNot(old.patch,M.patch)

    def test_complete_composed_dependencies_and_no_adoption(self):
        for key in ['timed','production_change','performance_acceptance','adopted']:self.assertFalse(M.policy()[key])
        self.assertIn('No function sections',M.policy()['scope'])
        self.assertTrue({'prefix-padding.py','test_prefix_padding.py','guard-store.py','GuardStoreCandidateTests.cs',
            'store-paths.py','function-sections.py','NativeLlvm.StorePaths.cs','Utf8.sp','pe-helper.py'}<=M.sources().keys())
        self.assertTrue(all(path.is_file() for path in M.sources().values()))

    def setUp(self):
        self.temp=tempfile.TemporaryDirectory();self.addCleanup(self.temp.cleanup);self.root=Path(self.temp.name)
        self.output,self.parent,self.composed=[self.root/name for name in ['new','parent','composed']]
        self.old=T.fixture();self.new=T.fixture(code=b'\x2e\xe8\0\0\0\0\xc3',relocation_at=2)
        for level in [0,2]:
            for kind,archive in [('parent',self.parent),('store',self.composed)]:
                name=M.F.stem(kind,level);folder=self.output/kind;folder.mkdir(parents=True,exist_ok=True);archive.mkdir(exist_ok=True)
                for suffix in ['.ll','.codegen.ll']:
                    for directory in [archive,folder]:(directory/(name+suffix)).write_bytes(b'declare void @external()\n')
                (archive/(name+'.obj')).write_bytes(self.old);(folder/(name+'.obj')).write_bytes(self.new)

    def report(self):
        with mock.patch.object(M.F,'image_report',return_value=dict(bytes=512)):
            return M.changes(self.output,self.parent,self.composed)

    def test_actual_coff_sections_and_o0_pair_remain_identical(self):
        report=self.report();self.assertEqual(len(report),4)
        self.assertTrue(all(v['object_changed'] and v['code_sections']==1 for v in report))
        self.assertEqual(M.section_identity(M.F.coff(self.parent/'sharpest-o2.obj')),M.section_identity(M.F.coff(self.output/'parent/sharpest-o2.obj')))

    def test_any_raw_or_codegen_ir_change_is_rejected(self):
        for kind in ['parent','store']:
            for level in [0,2]:
                for suffix in ['.ll','.codegen.ll']:
                    path=self.output/kind/(M.F.stem(kind,level)+suffix);original=path.read_bytes();path.write_bytes(original+b'changed\n')
                    with self.assertRaisesRegex(ValueError,'IR byte unchanged'):self.report()
                    path.write_bytes(original)

    def test_code_section_identity_changes_are_rejected(self):
        coff=M.F.coff
        for key,value in [('name','.different'),('alignment',64),('comdat',True)]:
            def changed(path):
                result=coff(path)
                if path.is_relative_to(self.output):result['code'][0][key]=value
                return result
            with mock.patch.object(M.F,'coff',side_effect=changed):
                with self.assertRaisesRegex(ValueError,'Original code sections'):self.report()

    def test_o0_pair_difference_and_unexercised_o2_are_rejected(self):
        path=self.output/'store/sharpest-store-o0.obj';path.write_bytes(self.old)
        with self.assertRaisesRegex(ValueError,'Exact new O0'):self.report()
        path.write_bytes(self.new);(self.output/'store/sharpest-store-o2.obj').write_bytes(self.old)
        with self.assertRaisesRegex(ValueError,'Exercise actual composed'):self.report()


if __name__=='__main__':unittest.main()
