"""Synthetic offline models; no target module is loaded or measured."""
import copy,ctypes,math,struct,subprocess,sys,unittest
from pathlib import Path
from unittest import mock
sys.dont_write_bytecode=True
import study as S
E=S.load('guarded_diagnostic_tests',Path(__file__).with_name('guarded-diagnose.py'))
F=S.load('guarded_diagnostic_fixtures',Path(__file__).with_name('test_guarded_timing.py'))


def model_processes():
    processes=F.processes()
    for index,p in enumerate(processes):
        p.update(index=index,meta=dict(PID=100+index,Creation=200+index,Frequency=10000000))
        for ordinal,r in enumerate(p['rows']):
            begin=(ordinal+1)*1000000;end=begin+round(r['seconds']*10000000)
            r.update(process=index,ordinal=ordinal,name=S.cases()[r['case']]['name'],role=r['side'],position=ordinal%8,
                begin_qpc=begin,end_qpc=end,thread_ms=r['thread_ticks']/10000,process_ms=r['process_ticks']/10000,
                before_qpc=[begin-2,begin-1],after_qpc=[end+1,end+2])
    return processes


class Models(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.processes=model_processes();cls.original=E.M.summarize(cls.processes,[])
        # A retained failed canonical decision must never become a new decision.
        cls.original['qualification']['qualified']=False
        cls.original['qualification']['aa_failed']=[dict(comparison='batch-parent-aa',name='forward-0')]
        cls.report=E.summarize(cls.processes,cls.original)

    def test_complete_population_and_original_failures_preserved(self):
        r=self.report
        self.assertEqual(r['all_accounting']['windows'],64512)
        self.assertEqual((r['exact_original_endpoints'],r['exact_original_process_aa_statistics'],len(r['cross_comparison_cells'])),(888,2016,504))
        self.assertEqual(r['original_qualification'],self.original['qualification'])
        self.assertEqual(r['original_parent_case_regressions'],self.original['parent_case_regressions'])
        self.assertEqual(r['original_rust_outliers'],self.original['rust_over_1_25'])
        for k in ['eligible','adopted','new_sampling','performance_acceptance','original_candidate_runtime_gate']:self.assertFalse(r[k])

    def test_exact_ratio_directions_and_all_cross_references(self):
        for cell in self.report['cross_comparison_cells'].values():
            self.assertAlmostEqual(cell['ratio'],.75 if cell['comparison'].endswith('/parent') else 1.875)
            self.assertEqual(cell['central_mirror_pairs'],[3,4]);self.assertEqual(len(cell['mirrors']),8)
            refs=[part[role] for m in cell['mirrors'] for part in [m['first'],m['second']] for role in ['numerator','denominator']]
            self.assertEqual(len({r['ordinal'] for r in refs}),32)
            self.assertTrue(all(r['before_qpc'][1]<r['begin_qpc']<r['end_qpc']<r['after_qpc'][0] for r in refs))

    def test_guarded_observations_keep_raw_cycles_and_cpu(self):
        r=self.report;self.assertEqual(r['guarded_observations']['snapshots'],129045)
        self.assertTrue(r['guarded_observations']['all_settings_restored'])
        self.assertEqual(r['guarded_observations']['raw_cycles']['count'],64512)
        self.assertGreater(r['all_accounting']['negative_wall_minus_thread'],0)
        self.assertEqual(r['all_accounting']['thread_filetime_gcd'],156250)

    def test_cross_missing_duplicate_mixed_and_wrong_mirror_rejected(self):
        comparison=E.CROSS[0];rows=[r for r in self.processes[0]['rows'] if r['case']==0 and r['mode']==0 and r['role'] in [0,2]]
        for damaged in [rows[:-1],rows[:-1]+[rows[0]],[dict(r,case=1) if i==0 else r for i,r in enumerate(rows)]]:
            with self.assertRaises(ValueError):E.comparison_cell(damaged,comparison)
        damaged=copy.deepcopy(rows);damaged[0]['position']=8
        with self.assertRaisesRegex(ValueError,'mirror'):E.comparison_cell(damaged,comparison)
        with self.assertRaises(ValueError):E.comparison_cell(rows,'batch-candidate/parent')

    def test_long_window_stays_in_original_mirrors(self):
        comparison=E.CROSS[0];rows=copy.deepcopy([r for r in self.processes[0]['rows'] if r['case']==0 and r['mode']==0 and r['role'] in [0,2]])
        rows[0]['seconds']*=100;r=E.comparison_cell(rows,comparison)
        self.assertEqual(len(r['mirrors']),8);self.assertAlmostEqual(r['ratio'],.75)
        self.assertTrue(any(abs(m['log_ratio']-math.log(.75))>1 for m in r['mirrors']))

    def test_changed_original_process_statistic_rejected(self):
        original=copy.deepcopy(self.original);original['families'][E.CROSS[0]]['cases'][0]['process_logs'][0]+=1
        with self.assertRaisesRegex(ValueError,'original cross-implementation'):E.summarize(self.processes,original)


    def test_composed_kind_keeps_all_three_families_and_original_failures(self):
        original=copy.deepcopy(self.original);original['policy']=E.M.policy('guard-store')
        report=E.summarize(self.processes,original)
        self.assertEqual(report['candidate_kind'],'guard-store')
        self.assertEqual(len(report['cross_comparison_cells']),756)
        self.assertEqual(report['original_qualification'],original['qualification'])
        self.assertEqual(report['original_parent_case_regressions'],original['parent_case_regressions'])
        self.assertEqual({v['comparison'] for v in report['cross_comparison_cells'].values()},set(E.CROSS+['batch-candidate/parent']))
        cells=[v for v in report['cross_comparison_cells'].values() if v['comparison']=='batch-candidate/parent']
        self.assertEqual(len(cells),252)
        for cell in cells:
            self.assertAlmostEqual(cell['ratio'],.75)
            self.assertEqual(len({part[role]['ordinal'] for pair in cell['mirrors'] for part in [pair['first'],pair['second']] for role in ['numerator','denominator']}),32)
        for key in ['eligible','adopted','new_sampling','performance_acceptance']:self.assertFalse(report[key])
        original['families']['batch-candidate/parent']['cases'][0]['process_logs'][0]+=1
        with self.assertRaisesRegex(ValueError,'original cross-implementation'):E.summarize(self.processes,original)

    def test_each_kind_freezes_complete_original_dependencies(self):
        self.assertEqual(E.comparisons(),E.CROSS)
        self.assertEqual(E.comparisons('store'),E.CROSS)
        self.assertEqual(E.sources(),sorted(set(E.G.SOURCES+[E.G.HELPER]+E.M.EXTRA+E.EXTRA)))
        for kind in ['thread','store','guard-store']:
            self.assertEqual(set(E.sources(kind)),set(E.G.source_names(kind)+E.M.EXTRA+E.EXTRA))
        for bad in ['guard_store','unknown','../guard-store']:
            with self.assertRaises(ValueError):E.sources(bad)
            with self.assertRaises(ValueError):E.comparisons(bad)


class Streams(unittest.TestCase):
    def setUp(self):
        self.fixture=F.Streams(methodName='test_full_formal_stream_and_original_seconds');self.fixture.setUp();self.addCleanup(self.fixture.doCleanups)
        self.fixture.write();self.parsed=self.fixture.parse()

    def read(self):return E.raw_rows(self.fixture.path,0,self.parsed)

    def test_all_original_positions_accounting_and_snapshot_brackets(self):
        p=self.read();self.assertEqual(len(p['rows']),9216);self.assertEqual(p['meta']['PID'],123)
        self.assertEqual({r['position'] for r in p['rows']},set(range(8)))
        self.assertTrue(all(r['seconds']==.002 and r['signed_wall_minus_thread_ms']<0 for r in p['rows']))
        self.assertTrue(all(r['raw_cycle_delta']>0 and r['before_qpc'][1]<=r['begin_qpc']<r['end_qpc']<=r['after_qpc'][0] for r in p['rows']))
        self.assertEqual(E.D.accounting(p['rows'])['thread_filetime_gcd'],156250)

    def test_validation_identity_population_and_accounting_required(self):
        for edit in [lambda p:p['identity'].__setitem__(0,999),lambda p:p['rows'].pop(),lambda p:p.update(settings_restored=False),
                     lambda p:p['rows'][0].update(seconds=1),lambda p:p['rows'][0].update(raw_cycle_delta=0)]:
            saved=copy.deepcopy(self.parsed);edit(self.parsed)
            with self.assertRaises(ValueError):self.read()
            self.parsed=saved

    def test_changed_raw_results_guards_footer_and_truncation_refused(self):
        f=self.fixture;original=f.path.read_bytes();first=12+struct.unpack_from('<I',original,8)[0]
        for offset,fmt,value in [(0,'i',999),(16,'i',1),(E.T.ROW.size+4,'i',123),(E.T.ROW.size+8,'I',1)]+[(E.T.ROW.size+12+i*4,'i',0) for i in range(8)]:
            data=bytearray(original);struct.pack_into('<'+fmt,data,first+offset,value);f.path.write_bytes(data)
            with self.assertRaises(ValueError):self.read()
        for damaged in [original[:-1],original+b'x',original.replace(b'ENDSB273',b'ENDSB271')]:
            f.path.write_bytes(damaged)
            with self.assertRaises(ValueError):self.read()

    def test_canonical_parser_rejects_damaged_settings_before_diagnostics(self):
        f=self.fixture;f.edit_after=lambda s:s['settings'].update(boost_disabled=0);f.write()
        with self.assertRaisesRegex(ValueError,'requested settings'):f.parse()

    def test_no_subprocess_or_native_loading_for_diagnostics(self):
        with mock.patch.object(subprocess,'Popen',side_effect=AssertionError('No native execution')),mock.patch.object(ctypes,'CDLL',side_effect=AssertionError('No target loading')):
            p=self.read();E.D.accounting(p['rows'])


if __name__=='__main__':unittest.main()
