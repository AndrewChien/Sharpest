"""Generated COFF/link-layout checks; no archived products required."""
import copy,importlib.util,struct,sys,tempfile,types,unittest
from pathlib import Path
from unittest import mock
sys.dont_write_bytecode=True
spec=importlib.util.spec_from_file_location('paired_layout',Path(__file__).with_name('paired-layout.py'));M=importlib.util.module_from_spec(spec);spec.loader.exec_module(M)
Base=M.S.load('paired_coff_fixture',Path(__file__).with_name('test_function_sections.py'))
NAME=M.PREFIX+'f'


def fixture():
    original=bytearray(Base.fixture());strings=struct.unpack_from('<I',original,8)[0]+18
    # Section-symbol name and function name share the original string table.
    # Appending group names must leave the function's interior alias intact.
    extra=b''.join(struct.pack('<8sIhHBB',bytes(4)+struct.pack('<I',offset),0,1,kind,storage,0)
        for offset,kind,storage in [(4,0,3),(4+len(M.PREFIX),0x20,2)])
    original[strings:strings]=extra;struct.pack_into('<I',original,12,3);return bytes(original)


class Models(unittest.TestCase):
    def read(self,data):
        with tempfile.TemporaryDirectory() as temp:
            p=Path(temp)/'generated.obj';p.write_bytes(data);return M.F.coff(p)

    def test_append_names_keeps_shared_suffix_function_symbol_and_relocation(self):
        data=fixture();before=M.coff_names(data);after=M.rewrite(data,[]);strings,sections,symbols=M.coff_names(after)
        self.assertEqual([n for _,n in symbols],['callee',M.PREFIX+'0.f','f'])
        self.assertEqual([n for _,n,code in sections if code],[M.PREFIX+'0.f'])
        self.assertEqual(strings,before[0]);self.assertEqual(data[strings+4:],after[strings+4:len(data)])
        old=self.read(data)['code'][0];new=self.read(after)['code'][0];new['name']=old['name'];self.assertEqual(new,old)
        self.assertEqual(new['relocations'],[[1,'callee',4,'00000000']])

    def test_partition_is_from_full_records_and_has_no_benchmark_selection(self):
        a={'arbitrary':dict(bytes=6,alignment=32,comdat=False,code='same',relocations=[[1,'callee',4,'00000000']])}
        b=copy.deepcopy(a);self.assertEqual(M.partition(dict(parent=a,store=b)),dict(common=['arbitrary'],changed=[]))
        for field,value in [('bytes',7),('alignment',16),('comdat',True),('code','different'),('relocations',[[1,'other',4,'00000000']])]:
            b=copy.deepcopy(a);b['arbitrary'][field]=value
            self.assertEqual(M.partition(dict(parent=a,store=b)),dict(common=[],changed=['arbitrary']))
        with self.assertRaises(ValueError):M.partition(dict(parent=a,store={}))

    def test_changed_group_follows_common_group_and_rewrite_is_deterministic(self):
        self.assertEqual(M.grouped_name(NAME,[]),M.PREFIX+'0.f');self.assertEqual(M.grouped_name(NAME,[NAME]),M.PREFIX+'1.f')
        self.assertLess(M.grouped_name(M.PREFIX+'z',[]),M.grouped_name(M.PREFIX+'a',[M.PREFIX+'a']))
        self.assertEqual(M.rewrite(fixture(),[NAME]),M.rewrite(fixture(),[NAME]))
        self.assertNotEqual(M.rewrite(fixture(),[]),M.rewrite(fixture(),[NAME]))
        with self.assertRaises(ValueError):M.rewrite(fixture(),[M.PREFIX+'missing'])
        with self.assertRaises(ValueError):M.rewrite(M.rewrite(fixture(),[]),[])

    def test_section_flags_and_all_symbol_bytes_except_section_name_stay_exact(self):
        data=fixture();actual=M.rewrite(data,[NAME]);strings,sections,symbols=M.coff_names(data)
        self.assertEqual(data[:20],actual[:20])
        allowed=set(range(20,28))|set(range(symbols[1][0],symbols[1][0]+8))|set(range(strings,strings+4))
        self.assertTrue(all(a==b or i in allowed for i,(a,b) in enumerate(zip(data,actual))))
        self.assertEqual(data[56:60],actual[56:60])

    def test_incomplete_strings_unknown_machine_and_auxiliary_overrun_refused(self):
        for data in [b'',fixture()[:-1],fixture()+b'overlay']:
            with self.assertRaises(ValueError):M.rewrite(data,[])
        data=bytearray(fixture());struct.pack_into('<H',data,0,0x14c)
        with self.assertRaises(ValueError):M.rewrite(data,[])
        data=bytearray(fixture());data[struct.unpack_from('<I',data,8)[0]+17]=255
        with self.assertRaises(ValueError):M.rewrite(data,[])

    def test_invalid_string_references_and_already_grouped_names_refused(self):
        data=bytearray(fixture());data[20:28]=b'/999999\0'
        with self.assertRaises(ValueError):M.rewrite(data,[])
        for n in ['.data',M.PREFIX+'0.f',M.PREFIX+'1.f']:
            with self.assertRaises(ValueError):M.grouped_name(n,[])

    def test_pair_control_has_no_adoption_and_freezes_every_dependency(self):
        for field in ['timed','production_change','performance_acceptance','adopted']:self.assertFalse(M.policy()[field])
        self.assertIn('both actual objects',M.policy()['selection']);self.assertIn('not a production',M.policy()['scope'])
        self.assertTrue({'paired-layout.py','test_paired_layout.py','function-sections.py','pe-helper.py','store-paths.py','NativeLlvm.StorePaths.cs'}<=M.sources().keys())
        self.assertTrue(all(p.is_file() for p in M.sources().values()))

    def test_changed_host_missing_source_and_extra_inputs_are_refused(self):
        with tempfile.TemporaryDirectory() as temp:
            archive,folder=[Path(temp)/n for n in ['original','paired']]
            for root in [archive,folder]:
                for kind in ['parent','store']:
                    for name in ['host','source']:
                        directory=root/kind/name;directory.mkdir(parents=True);(directory/'input').write_bytes(b'original')
                    (root/kind/'inputs.bin').write_bytes(M.S.bundle())
            M.transferred(folder,archive)
            for target,changed in [(folder/'parent/host/input',b'changed'),(folder/'store/source/input',None),(folder/'parent/inputs.bin',M.S.bundle()+b'extra')]:
                original=target.read_bytes()
                if changed is None:target.unlink()
                else:target.write_bytes(changed)
                with self.assertRaises(ValueError):M.transferred(folder,archive)
                target.write_bytes(original)


class Linked(unittest.TestCase):
    def setUp(self):
        self.code=bytearray(b'\xe8\x7b\0\0\0\xc3');self.rows={NAME:dict(alignment=32,bytes=6,normalized_code='e800000000c3',relocations=[[1,'callee',4,'00000000']])}
        self.size=6;self.export=4096

    def parse(self):
        pe=types.SimpleNamespace(data=bytes(self.code),sections=[('.text',self.size,4096,len(self.code),0)],offset=lambda rva:rva-4096,export=lambda name:self.export)
        with mock.patch.object(M.F,'PE',return_value=pe):return M.linked(Path('generated.dll'),self.rows)

    def test_relative_target_and_complete_linked_bytes_are_observed(self):
        r=self.parse()[NAME];self.assertEqual(r,dict(rva=4096,bytes=self.code.hex(),targets=[[1,'callee',4224]],alignment=32))
        self.rows[NAME]['relocations'][0][3]='04000000';self.assertEqual(self.parse()[NAME]['targets'][0][2],4220)

    def test_changed_instruction_missing_bytes_and_unaccounted_code_refused(self):
        self.code[5]=0xcc
        with self.assertRaisesRegex(ValueError,'instruction'):self.parse()
        self.code=bytearray(b'\xe8\x7b\0\0\0\xc3');self.size=7
        with self.assertRaisesRegex(ValueError,'complete actual linked code'):self.parse()
        self.rows[NAME]['bytes']=8
        with self.assertRaisesRegex(ValueError,'Complete linked function'):self.parse()

    def test_export_must_identify_actual_section_entry(self):
        row=self.rows.pop(NAME);self.rows[M.PREFIX+'0.sharpest_export_custom']=row;self.export=4097
        with self.assertRaisesRegex(ValueError,'exported function RVA'):self.parse()

    def test_unsupported_relocation_is_refused(self):
        self.rows[NAME]['relocations'][0][2]=1
        with self.assertRaisesRegex(ValueError,'REL32-only'):self.parse()

    def test_identical_relative_code_cannot_hide_address_target_or_alignment_drift(self):
        original=self.parse();M.common_layout(original,copy.deepcopy(original),[NAME])
        for field,value in [('rva',4128),('bytes','c3'),('targets',[[1,'other',4224]]),('alignment',16)]:
            changed=copy.deepcopy(original);changed[NAME][field]=value
            with self.assertRaisesRegex(ValueError,'RVA, linked bytes'):M.common_layout(original,changed,[NAME])
        with self.assertRaisesRegex(ValueError,'Every common'):M.common_layout(original,{},[NAME])


if __name__=='__main__':unittest.main()
