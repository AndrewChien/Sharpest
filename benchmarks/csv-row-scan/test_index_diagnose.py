import importlib.util,math,struct,tempfile,unittest
from pathlib import Path
from unittest import mock
spec=importlib.util.spec_from_file_location('index_diagnosed',Path(__file__).with_name('index-diagnose.py'))
M=importlib.util.module_from_spec(spec);spec.loader.exec_module(M)


def observation(ms,ordinal,start):return dict(wall_ms=ms,ordinal=ordinal,start=start)


class IndexDiagnoseTests(unittest.TestCase):
    def test_changed_frozen_dependency_refused_before_any_import(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder=Path(tmp);(folder/'manifest.json').write_text('{}',encoding='utf-8');pin=M.sha(folder/'manifest.json')
            (folder/'unexpected.py').write_text('raise RuntimeError("must not run")',encoding='utf-8')
            with mock.patch.object(M,'load',side_effect=AssertionError('Imported before checking evidence')):
                with self.assertRaisesRegex(ValueError,'before importing'):M.analyze(folder,folder,pin,pin)

    def test_mirrored_split_keeps_both_observations_and_actual_order(self):
        n=[observation(12,2,300),observation(8,7,500)]
        d=[observation(10,0,100),observation(10,9,700)]
        p=M.pair(n,d,1000)
        self.assertAlmostEqual(p['paired_log'],math.log(.96)/2)
        self.assertAlmostEqual(p['mirror_split_log'],math.log(1.5)/2)
        self.assertEqual(p['start_lag_ms'],[200,-200]);self.assertEqual(p['numerator_ordinals'],[2,7])
        self.assertEqual(p['denominator_ordinals'],[0,9])

    def test_pair_refuses_missing_mirror_and_invalid_frequency(self):
        row=observation(10,0,100)
        for n,d,f in [([row],[row,row],1000),([row,row],[row,row],0)]:
            with self.assertRaises(ValueError):M.pair(n,d,f)

    def test_spread_preserves_extremes_and_rejects_nonfinite(self):
        self.assertEqual(M.spread([100,1,-2,3]),dict(count=4,minimum=-2,median=2,maximum=100))
        for values in [[],[float('nan')],[float('inf')]]:
            with self.assertRaises(ValueError):M.spread(values)

    def test_disassembly_keeps_complete_multiline_instructions(self):
        source='  000000000000084C: 48 81 EC A8 00 00  sub         rsp,0A8h\n                    00\n  0000000000000853: C3                 ret\n'
        rows=M.disassembly(source);self.assertEqual(rows[0]['code'],bytes.fromhex('4881eca8000000'))
        self.assertEqual(rows[0]['asm'],'sub rsp,0A8h');self.assertEqual(rows[1]['address'],0x853)
        with self.assertRaises(ValueError):M.disassembly(source+'  0000000000000853: C3                 ret\n')

    def test_relocation_identity_and_addend_are_never_discarded(self):
        code=bytes.fromhex('e804000000c3');r=dict(offset=101,symbol='callee',kind=4,addend=4)
        normalized=M.normalize(code,[r],100);self.assertEqual(normalized,('e800000000c3',[[1,'callee',4,4]]))
        for key,value in [('symbol','other'),('addend',8)]:
            changed=dict(r);changed[key]=value;self.assertNotEqual(M.normalize(code,[changed],100),normalized)
        for key,value in [('offset',105),('kind',5)]:
            changed=dict(r);changed[key]=value
            with self.assertRaises(ValueError):M.normalize(code,[changed],100)

    def test_disabled_option_path_follows_branch_not_adjacent_body(self):
        source='''  0000000000000000: 56                 push        rsi
  0000000000000001: 48 83 EC 20        sub         rsp,20h
  0000000000000005: 80 79 28 01        cmp         byte ptr [rcx+28h],1
  0000000000000009: 75 05              jne         0000000000000010
  000000000000000B: E8 00 00 00 00     call        unrelated
  0000000000000010: 31 C0              xor         eax,eax
  0000000000000012: 48 83 C4 20        add         rsp,20h
  0000000000000016: 5E                 pop         rsi
  0000000000000017: C3                 ret
'''
        rows=M.disassembly(source);path=M.disabled_path(rows,0)
        self.assertEqual(path['records'],8);self.assertEqual(path['bytes'],19)
        self.assertNotIn('call unrelated',[r['instruction'] for r in path['path']])
        rows[3]['asm']='jmp 0000000000000010'
        with self.assertRaises(ValueError):M.disabled_path(rows,0)

    def test_coff_function_symbols_and_rel32_targets(self):
        code=bytes.fromhex('e800000000c3');header=struct.pack('<HHIIIHH',0x8664,1,0,20+40+6+10,2,0,0)
        section=struct.pack('<8sIIIIIIHHI',b'.text',0,0,len(code),60,66,0,1,0,0x60500020)
        reloc=struct.pack('<IIH',1,1,4)
        symbols=struct.pack('<8sIhHBB',b'caller',0,1,32,3,0)+struct.pack('<8sIhHBB',b'callee',0,0,0,2,0)
        with tempfile.TemporaryDirectory() as tmp:
            p=Path(tmp)/'fixture.obj';p.write_bytes(header+section+code+reloc+symbols+struct.pack('<I',4))
            result=M.coff(p);self.assertEqual(result['functions'],[(0,'caller')]);self.assertEqual(result['code'],code)
            self.assertEqual(result['relocations'],[dict(offset=1,symbol='callee',kind=4,addend=0)])
            b=bytearray(p.read_bytes());struct.pack_into('<H',b,74,1);p.write_bytes(b)
            with self.assertRaises(ValueError):M.coff(p)

    def test_all_cases_processes_and_secondary_roles_keep_original_decision_inputs(self):
        factors=[1,1,1.02,1.03,1.1,1.11];processes=[];cases=[dict(name=str(i)) for i in range(32)]
        for pi in range(7):
            rows=[]
            for ci in range(32):
                for sample in range(12):
                    for side,factor in enumerate(factors):
                        ms=(pi+1)*(ci+1)*(sample//2+1)*factor*math.exp((1 if sample%2 else -1)*side*.01)
                        thread=156250 if sample%2 else 0
                        rows.append(dict(case=ci,sample=sample,side=side,ordinal=len(rows),start=len(rows)*1000,
                            wall_ms=ms,observation_ms=ms+.01,thread_ticks=thread,process_ticks=thread,
                            signed_wall_minus_thread_ms=ms-thread/10000,raw_cycle_delta=100000))
            processes.append((dict(Frequency=1000,PID=pi+1,Creation=pi,HostBase=100,Modules=[dict(Base=i) for i in range(6)]),rows))
        frozen=dict(families={k:dict(cases=[dict(ratio=factors[n]/factors[d],process_logs=[math.log(factors[n]/factors[d])]*7) for _ in cases])
                             for k,(n,d) in M.COMPARISONS.items()})
        result=M.diagnose_times(processes,cases,frozen)
        self.assertEqual(len(result['original']),6);self.assertEqual(len(result['b_role_descriptive_only']),3)
        for name,(n,d) in M.COMPARISONS.items():
            self.assertEqual(len(result['original'][name]),32)
            for row in result['original'][name]:
                self.assertEqual(len(row['pairs']),42);self.assertEqual(len(row['process_ratios']),7)
                self.assertAlmostEqual(row['paired']['median'],factors[n]/factors[d])
        for name in result['b_role_descriptive_only']:
            n,d=M.COMPARISONS[name]
            self.assertTrue(all(abs(r['ratio']-factors[n+1]/factors[d+1])<1e-12 for r in result['b_role_descriptive_only'][name]))
        self.assertEqual(result['accounting']['thread_tick_gcd'],156250)
        self.assertEqual(result['accounting']['zero_thread_windows'],8064)
        frozen['families']['parent-aa']['cases'][31]['process_logs'][6]=1
        with self.assertRaises(ValueError):M.diagnose_times(processes,cases,frozen)


if __name__=='__main__':unittest.main()
