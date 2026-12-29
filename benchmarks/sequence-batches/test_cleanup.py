"""Fresh LLVM fixtures check the experimental pipeline, including observable effects."""
import ctypes,os,subprocess,sys,tempfile,unittest
from pathlib import Path
sys.dont_write_bytecode=True
import cleanup as E


def fixture(kind):
    condition={'invariant':'%empty = icmp eq i32 %length, 0',
        'varying':'%bit = and i32 %i, 1\n  %empty = icmp eq i32 %bit, 0',
        'alias-load':'%mode = load volatile i32, ptr %output\n  %bit = and i32 %mode, 1\n  %empty = icmp eq i32 %bit, 0'}.get(kind,'%empty = icmp eq i32 %length, 0')
    return '''
@effects = internal global i32 0
@observations = internal global i32 0
declare void @ExitProcess(i32) noreturn
define internal void @sharpest_dealloc(ptr %p) noinline {
  %v = load volatile i32, ptr @effects
  %next = add i32 %v, 1
  store volatile i32 %next, ptr @effects
  ret void
}
define internal void @observe() noinline {
  %v = load volatile i32, ptr @observations
  %next = add i32 %v, 1
  store volatile i32 %next, ptr @observations
  ret void
}
define i32 @sharpest_export_run(i32 %length, i32 %seed, ptr %output, i32 %count) {
entry:
  store volatile i32 0, ptr @effects
  store volatile i32 0, ptr @observations
  %none = icmp eq i32 %count, 0
  br i1 %none, label %finish, label %check
check:
  %bad = icmp slt i32 %length, 0
  br i1 %bad, label %panic, label %loop
panic:
  call void @ExitProcess(i32 70)
  unreachable
loop:
  %i = phi i32 [0, %check], [%next, %done]
  OBSERVE
  CONDITION
  br i1 %empty, label %merge, label %work
work:
  %term = mul i32 %i, 17
  %sum = add i32 %term, %seed
  %value = xor i32 %sum, %length
  br label %merge
merge:
  %owner = phi ptr [null, %loop], [%output, %work]
  %result = phi i32 [0, %loop], [%value, %work]
  %null = icmp eq ptr %owner, null
  br i1 %null, label %done, label %release
release:
  call void @sharpest_dealloc(ptr %owner)
  br label %done
done:
  %at = getelementptr i32, ptr %output, i32 %i
  STORE
  %next = add i32 %i, 1
  %end = icmp eq i32 %next, %count
  br i1 %end, label %finish, label %loop
finish:
  %a = load volatile i32, ptr @effects
  %b = load volatile i32, ptr @observations
  %scaled = mul i32 %b, 65536
  %total = add i32 %a, %scaled
  ret i32 %total
}
define i32 @keep_always(i32 %x) alwaysinline { ret i32 %x }
define i32 @keep_noinline(i32 %x) noinline { ret i32 %x }
define i32 @keep_optnone(i32 %x) noinline optnone { ret i32 %x }
'''.replace('CONDITION',condition).replace('OBSERVE','call void @observe()' if kind=='call' else '').replace('STORE',
        'store atomic i32 %result, ptr %at monotonic, align 4' if kind=='atomic' else
        'store volatile i32 %result, ptr %at, align 4' if kind=='volatile' else 'store i32 %result, ptr %at, align 4')


class Models(unittest.TestCase):
    def test_policy_does_not_promote_an_untimed_experiment(self):
        p=E.policy();self.assertFalse(p['timed']);self.assertFalse(p['performance_acceptance']);self.assertFalse(p['production_change'])

    def test_function_comparison_includes_attributes(self):
        ir='define i32 @keep(i32 %x) #2 {\n  ret i32 %x\n}\nattributes #2 = { alwaysinline }\n'
        self.assertIn('alwaysinline',E.functions(ir)['keep']);self.assertNotEqual(E.functions(ir),E.functions(ir.replace('alwaysinline','noinline')))

    def test_no_function_has_an_empty_map(self):self.assertEqual(E.functions('declare void @release(ptr)\n'),{})

    def test_candidate_replaces_exactly_one_pipeline(self):
        original=b'prefix\r\n'+E.PATCH_FROM+b'\r\nsuffix'
        self.assertEqual(E.candidate_source(original),b'prefix\r\n'+E.PATCH_TO+b'\r\nsuffix')
        for invalid in [b'',original+E.PATCH_FROM]:
            with self.assertRaises(ValueError):E.candidate_source(invalid)

    def test_extra_or_changed_artifacts_are_rejected(self):
        with tempfile.TemporaryDirectory() as temporary:
            folder=Path(temporary);(folder/'one').write_bytes(b'original');E.S.save(folder/'manifest.json',E.S.inventory(folder));E.S.check_inventory(folder)
            (folder/'two').write_bytes(b'new')
            with self.assertRaises(ValueError):E.S.check_inventory(folder)
            (folder/'two').unlink();(folder/'one').write_bytes(b'changed')
            with self.assertRaises(ValueError):E.S.check_inventory(folder)


@unittest.skipUnless(os.name=='nt','Windows native LLVM/linker')
class Native(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.temporary=tempfile.TemporaryDirectory();cls.folder=Path(cls.temporary.name).resolve();cls.tools=E.toolchain()
        origin=E.HERE.parent/'origin.json'
        llvm=Path(E.S.read(origin)['tools']['llvm']['path']) if origin.exists() else E.S.ROOT/'src/Sharpest.Cli/bin/Release/net10.0/runtimes/win-x64/native/libLLVM.dll'
        cls.llvm=E.Llvm(llvm)

    @classmethod
    def tearDownClass(cls):cls.temporary.cleanup()

    def build(self,kind,level,thread):
        source=self.folder/(kind+'.ll')
        if not source.exists():source.write_text(fixture(kind),encoding='utf-8')
        stem=self.folder/f'{kind}-{level}-{int(thread)}'
        selected=self.llvm.emit(source,stem,level,thread,'')
        E.S.command(self.folder,E.link_args(self.tools,stem,['run']),stem.name+'.log')
        return stem,selected

    def check_kind(self,kind):
        for level in [0,2]:
            parent,_=self.build(kind,level,False);candidate,selected=self.build(kind,level,True)
            before=E.functions(parent.with_suffix('.codegen.ll').read_text(encoding='utf-8'))
            after=E.functions(candidate.with_suffix('.codegen.ll').read_text(encoding='utf-8'))
            self.assertEqual(selected,['sharpest_export_run'] if level else [])
            self.assertEqual(before.keys(),after.keys())
            for name in before:
                if name!='sharpest_export_run' or not level:self.assertEqual(before[name],after[name])
            for stem in [parent,candidate]:
                module=ctypes.CDLL(str(stem.with_suffix('.dll')));run=module.run
                run.argtypes=[ctypes.c_int,ctypes.c_int,ctypes.c_void_p,ctypes.c_int];run.restype=ctypes.c_int
                try:
                    for length in [0,1,7]:
                        for seed in [-2**31,-17,0,1,2**31-1]:
                            for count in [0,1,7,17,257]:
                                values=[0x5A5A5A5A]*(count+8)
                                if kind=='alias-load' and count:values[4]=1
                                buffer=(ctypes.c_int*len(values))(*values);drops=0
                                for i in range(count):
                                    empty=(length==0) if kind not in ['varying','alias-load'] else ((i if kind=='varying' else values[4])&1)==0
                                    if not empty:drops+=1
                                    values[i+4]=0 if empty else E.S.i32(seed+i*17)^length
                                self.assertEqual(run(length,seed,ctypes.byref(buffer,16),count),drops+(count*65536 if kind=='call' else 0))
                                self.assertEqual(list(buffer),values)
                    self.assertEqual(run(-1,0,None,0),0)
                finally:
                    k=ctypes.WinDLL('kernel32');k.FreeLibrary.argtypes=[ctypes.c_void_p];k.FreeLibrary.restype=ctypes.c_int
                    self.assertNotEqual(k.FreeLibrary(module._handle),0)

    def test_invariant_null_path_and_zero_iterations(self):self.check_kind('invariant')
    def test_induction_condition_remains_varying(self):self.check_kind('varying')
    def test_condition_load_aliases_written_output(self):self.check_kind('alias-load')
    def test_noinline_effect_runs_on_both_branches(self):self.check_kind('call')
    def test_volatile_stores_remain_observable(self):self.check_kind('volatile')
    def test_atomic_stores_remain_observable(self):self.check_kind('atomic')

    def test_negative_length_panic_is_not_speculated_into_zero_iterations(self):
        stem,_=self.build('panic',2,True)
        for count,expected in [(0,0),(1,70)]:
            code='import ctypes,sys; d=ctypes.CDLL(sys.argv[1]); d.run(-1,0,None,int(sys.argv[2]))'
            result=subprocess.run([sys.executable,'-c',code,str(stem.with_suffix('.dll')),str(count)],capture_output=True,encoding='utf-8',errors='replace')
            self.assertEqual(result.returncode,expected,result.stdout+result.stderr)


if __name__=='__main__':unittest.main()
