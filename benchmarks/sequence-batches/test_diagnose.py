"""Offline diagnostic tests; synthetic windows never qualify performance."""
import copy,importlib.util,json,math,struct,sys,tempfile,unittest
from pathlib import Path
from unittest import mock
sys.dont_write_bytecode=True
import diagnose as D
T=D.T
spec=importlib.util.spec_from_file_location('candidate_stream_fixtures',Path(__file__).with_name('test_candidate_timing.py'));F=importlib.util.module_from_spec(spec);spec.loader.exec_module(F)


def rows():
    result=[]
    for ordinal,(case,sample,mode,role) in enumerate(T.sequence(0)):
        if (case,mode,role//2)!=(0,0,0):continue
        duration=10 if role%2==sample%2 else 20
        result.append(dict(process=0,ordinal=ordinal,case=case,name='forward-0',sample=sample,mode=mode,role=role,position=ordinal%8,
            begin_qpc=ordinal*1000,end_qpc=ordinal*1000+duration,seconds=duration/1000,wall_ms=duration,
            thread_ticks=156250,process_ticks=156250,thread_ms=15.625,process_ms=15.625,signed_wall_minus_thread_ms=duration-15.625))
    return result


class Models(unittest.TestCase):
    def test_quantiles_and_negative_values(self):
        d=D.distribution(list(range(-10,10)));self.assertEqual(d,dict(count=20,minimum=-10,median=-.5,p95=8,p99=9,maximum=9))
        self.assertEqual(D.distribution([7])['median'],7)
        for values in [[],[float('nan')],[float('inf')]]:
            with self.assertRaises(ValueError):D.distribution(values)

    def test_accounting_retains_signed_differences_and_gcd(self):
        data=rows();a=D.accounting(data)
        self.assertEqual(a['windows'],32);self.assertEqual(a['negative_wall_minus_thread'],16)
        self.assertEqual(a['thread_filetime_gcd'],156250);self.assertEqual(a['process_filetime_gcd'],156250)
        self.assertEqual(a['signed_wall_minus_thread_ms'],-20.)
        self.assertEqual(a['wall_ms'],480);self.assertEqual(a['thread_ms'],500)
        with self.assertRaises(ValueError):D.accounting([])

    def test_zero_cpu_ticks_are_observations(self):
        data=rows()
        for r in data:r.update(thread_ticks=0,thread_ms=0,process_ticks=0,process_ms=0,signed_wall_minus_thread_ms=r['wall_ms'])
        a=D.accounting(data);self.assertEqual(a['thread_filetime_gcd'],0);self.assertEqual(a['negative_wall_minus_thread'],0)

    def test_mirrors_cancel_and_median_central_pair_references(self):
        c,pairs=D.cell(rows(),1000)
        self.assertAlmostEqual(c['ratio_b_over_a'],1.);self.assertEqual(len(pairs),16)
        self.assertEqual(c['central_mirror_pairs'],[3,4])
        self.assertTrue(all(abs(v)<1e-14 for v in c['mirror_logs']))
        self.assertTrue(all(p['start_gap_ms']>0 and p['between_pair_windows_ms']>=0 for p in pairs))

    def test_ratio_direction_and_late_early_orientation(self):
        data=rows()
        for r in data:
            duration=10 if r['role']==0 else 20;r.update(seconds=duration/1000,wall_ms=duration,end_qpc=r['begin_qpc']+duration)
        c,pairs=D.cell(data,1000);self.assertAlmostEqual(c['ratio_b_over_a'],2.)
        for p in pairs:self.assertAlmostEqual(p['log_late_over_early'],math.log(2)*(1 if p['b_after_a'] else -1))

    def test_long_window_is_retained_and_does_not_redefine_statistic(self):
        data=rows();r=data[0];r.update(seconds=.5,wall_ms=500,end_qpc=r['begin_qpc']+500,signed_wall_minus_thread_ms=484.375)
        c,pairs=D.cell(data,1000)
        self.assertEqual(D.accounting(data)['wall_distribution_ms']['maximum'],500)
        self.assertTrue(any(max(p['a_wall_ms'],p['b_wall_ms'])==500 for p in pairs))
        self.assertEqual(len(c['mirror_logs']),8);self.assertAlmostEqual(c['ratio_b_over_a'],1.)

    def test_missing_duplicate_and_mixed_cells_rejected(self):
        original=rows()
        for data in [original[:-1],original[:-1]+[original[0]]]:
            with self.assertRaises(ValueError):D.cell(data,1000)
        data=copy.deepcopy(original);data[0]['case']=1
        with self.assertRaises(ValueError):D.cell(data,1000)

    def test_wrong_mirror_positions_rejected(self):
        data=rows();r=next(r for r in data if r['sample']==1 and r['role']==0);r['position']=(r['position']+1)%8
        with self.assertRaises(ValueError):D.cell(data,1000)

    def test_pair_rejects_wrong_stratum_clock_and_overlap(self):
        a,b=sorted([r for r in rows() if r['sample']==0],key=lambda r:r['role'])
        for key,value in [('sample',1),('role',3),('ordinal',a['ordinal']),('position',a['position'])]:
            damaged=dict(b,**{key:value})
            with self.assertRaises(ValueError):D.pair(a,damaged,1000)
        with self.assertRaises(ValueError):D.pair(a,b,0)
        early,late=sorted([a,b],key=lambda r:r['ordinal']);damaged=dict(early,end_qpc=late['begin_qpc']+1)
        with self.assertRaises(ValueError):D.pair(damaged,late,1000) if early is a else D.pair(late,damaged,1000)

    def test_failed_endpoint_keys_include_all_processes(self):
        self.assertEqual(D.endpoint_cells('batch-internal-aa','control-4096'),[f'{i}/35/1/3' for i in range(7)])
        self.assertEqual(set(D.endpoint_cells('scalar-parent-aa','all')),{f'{i}/{c}/0/0' for i in range(7) for c in range(36)})

    def test_aggregate_failures_are_not_misclassified_as_lengths(self):
        failures=[dict(name='forward-0'),dict(name='control-7'),dict(name='all')]
        self.assertEqual(D.failure_lengths(failures),{0:1,7:1})
        self.assertEqual(D.failure_lengths([dict(name='all')]),{})
        with self.assertRaises(ValueError):D.failure_lengths([dict(name='unknown-0')])

    def test_pin_rejects_changes_members_and_wrong_digest(self):
        with tempfile.TemporaryDirectory() as temp:
            p=Path(temp);(p/'one').write_bytes(b'original');D.save(p/'manifest.json',D.S.inventory(p));digest=D.sha(p/'manifest.json');D.pin(p,digest)
            for bad in ['x'*64,digest.upper(),digest[:-1]]:
                with self.assertRaises(ValueError):D.pin(p,bad)
            (p/'one').write_bytes(b'changed')
            with self.assertRaises(ValueError):D.pin(p,digest)
            (p/'one').write_bytes(b'original');(p/'extra').write_bytes(b'x')
            with self.assertRaises(ValueError):D.pin(p,digest)


class RawStreams(unittest.TestCase):
    def setUp(self):
        self.fixture=F.Streams(methodName='test_full_stream');self.fixture.setUp();self.addCleanup(self.fixture.doCleanups)
        self.fixture.write();self.parsed=self.fixture.parse()

    def read(self):return D.raw_rows(self.fixture.path,0,self.parsed)

    def test_complete_accounting_and_positions(self):
        data=self.read();self.assertEqual(len(data),9216);self.assertEqual({r['position'] for r in data},set(range(8)))
        self.assertTrue(all(r['wall_ms']==r['thread_ms']==2. for r in data))
        self.assertTrue(all(r['signed_wall_minus_thread_ms']==0 for r in data))

    def test_changed_header_and_validated_time_rejected(self):
        self.parsed['meta']['PID']+=1
        with self.assertRaisesRegex(ValueError,'metadata'):self.read()
        self.parsed=self.fixture.parse();key=next(iter(self.parsed['times']));self.parsed['times'][key]+=1
        with self.assertRaisesRegex(ValueError,'clocks'):self.read()

    def test_raw_damage_rejected_even_after_validation(self):
        f=self.fixture
        for offset,fmt,value in [(0,'i',999),(16,'i',1),(36,'q',-1),(D.T.ROW.size+4,'i',123),(D.T.ROW.size+8,'I',1),(D.T.ROW.size+12,'i',0)]:
            f.write();f.mutate(f.first+offset,fmt,value)
            with self.assertRaises(ValueError):self.read()

    def test_all_eight_guards_and_stream_end(self):
        f=self.fixture
        for index in range(8):
            f.write();f.mutate(f.first+D.T.ROW.size+12+index*4,'i',0)
            with self.assertRaisesRegex(ValueError,'guard'):self.read()
        f.write();original=f.path.read_bytes()
        for data in [original[:-1],original+b'x']:
            f.path.write_bytes(data)
            with self.assertRaises(ValueError):self.read()

    def test_no_child_processes_during_raw_diagnostics(self):
        import subprocess
        with mock.patch.object(subprocess,'Popen',side_effect=AssertionError('Native execution forbidden')):
            data=self.read();D.accounting(data)


if __name__=='__main__':unittest.main()
