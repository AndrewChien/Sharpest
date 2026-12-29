"""Section candidate checks use generated fixtures; no archived products required."""
import copy,importlib.util,struct,sys,tempfile,unittest
from pathlib import Path
sys.dont_write_bytecode=True
spec=importlib.util.spec_from_file_location('function_sections',Path(__file__).with_name('function-sections.py'));M=importlib.util.module_from_spec(spec);spec.loader.exec_module(M)


def fixture(target='callee',shift=False,relocation_at=1,relocation_kind=4,code=b'\xe8\0\0\0\0\xc3'):
    labels=['unused',target] if shift else [target];table=60+len(code)+10
    header=struct.pack('<HHIIIHH',0x8664,1,0,table,len(labels),0,0)
    section=struct.pack('<8sIIIIIIHHI',b'/4',0,0,len(code),60,60+len(code),0,1,0,0x60600020)
    relocation=struct.pack('<IIH',relocation_at,int(shift),relocation_kind)
    symbols=b''.join(struct.pack('<8sIhHBB',label.encode(),0,0,0,2,0) for label in labels)
    name=b'.text$sharpest.f\0';return header+section+code+relocation+symbols+struct.pack('<I',4+len(name))+name


class Models(unittest.TestCase):
    def test_patch_requires_all_sites_once_and_preserves_line_endings(self):
        for nl in [b'\n',b'\r\n']:
            original=nl.join([M.INIT,M.SNAPSHOT,M.DECLARATION+b'(out uint major);'])+nl
            actual=M.patch(original)
            self.assertIn(M.PREFIX,actual);self.assertIn(M.SECTIONS.replace(b'\n',nl),actual)
            self.assertIn(M.APIS.replace(b'\n',nl),actual)
            if nl==b'\r\n':self.assertNotIn(b'\n',actual.replace(nl,b''))
            with self.assertRaises(ValueError):M.patch(actual)
            with self.assertRaises(ValueError):M.patch(original+M.SNAPSHOT)

    def test_ir_contract_changes_only_defined_function_sections(self):
        original='declare i32 @external(i32)\ndefine internal i32 @s1(i32 %n) #1 {\n ret i32 %n\n}\ndefine void @run() {\n ret void\n}\n'
        expected=original.replace(' #1 {',' #1 section ".text$sharpest.s1" {').replace('@run() {','@run() section ".text$sharpest.run" {')
        self.assertEqual(M.sectioned_ir(original),expected)
        with self.assertRaises(ValueError):M.sectioned_ir(expected)

    def read_coff(self,data):
        with tempfile.TemporaryDirectory() as temp:
            path=Path(temp)/'generated.obj';path.write_bytes(data);return M.coff(path)

    def test_relocation_target_identity_survives_symbol_table_reordering(self):
        self.assertEqual(self.read_coff(fixture()),self.read_coff(fixture(shift=True)))
        row=self.read_coff(fixture())['code'][0]
        self.assertEqual((row['name'],row['alignment'],row['comdat']),('.text$sharpest.f',32,False))
        self.assertEqual(row['relocations'],[[1,'callee',4,'00000000']])
        self.assertEqual(row['normalized_code'],'e800000000c3')

    def test_relocation_addend_target_kind_and_code_changes_remain_visible(self):
        original=self.read_coff(fixture())
        for kwargs in [dict(target='other'),dict(relocation_kind=5),dict(code=b'\xe8\1\0\0\0\xc3'),dict(code=b'\xe8\0\0\0\0\xcc')]:
            self.assertNotEqual(self.read_coff(fixture(**kwargs)),original)

    def test_invalid_code_relocations_are_rejected(self):
        for kwargs in [dict(relocation_at=4),dict(relocation_kind=0),dict(relocation_kind=10)]:
            with self.assertRaises(ValueError):self.read_coff(fixture(**kwargs))

    def test_scalar_code_and_relocation_changes_block_acceptance(self):
        scalar='.text$sharpest.sharpest_export_forward'
        before={scalar:self.read_coff(fixture())['code'][0]}
        self.assertEqual(M.compare_sections(before,copy.deepcopy(before),0),[])
        for data in [fixture(target='other'),fixture(code=b'\xe8\0\0\0\0\xcc')]:
            with self.assertRaisesRegex(ValueError,'scalar/unrelated'):M.compare_sections(before,{scalar:self.read_coff(data)['code'][0]},0)
        with self.assertRaisesRegex(ValueError,'function set'):M.compare_sections(before,{},0)

    def test_all_six_batch_changes_required_and_o0_changes_rejected(self):
        before={'.text$sharpest.sharpest_export_'+name+'_batch':0 for name in M.S.NAMES};after={n:1 for n in before}
        self.assertEqual(set(M.compare_sections(before,after,2)),set(before))
        with self.assertRaises(ValueError):M.compare_sections(before,after,0)
        after[next(iter(after))]=0
        with self.assertRaises(ValueError):M.compare_sections(before,after,2)

    def test_no_performance_or_production_acceptance_and_dependencies_complete(self):
        policy=M.policy()
        for field in ['timed','production_change','performance_acceptance','adopted']:self.assertFalse(policy[field])
        self.assertIn('one existing/added prefix',policy['candidate']);self.assertIn('No pass',policy['scope'])
        self.assertTrue({'store-paths.py','NativeLlvm.StorePaths.cs','Utf8.sp','llvm-helper.py','function-sections.py','test_function_sections.py','pe-helper.py'}<=M.sources().keys())
        self.assertTrue(all(path.is_file() for path in M.sources().values()))


if __name__=='__main__':unittest.main()
