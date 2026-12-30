"""Synthetic ten-role diagnostic/refusal tests; no historical archive or measurement."""
import copy,ctypes,math,struct,subprocess,sys,unittest
from pathlib import Path
from unittest import mock
sys.dont_write_bytecode=True
import study as S
E=S.load('section_diagnostic_tests',Path(__file__).with_name('section-diagnose.py'))
F=S.load('section_diagnostic_fixtures',Path(__file__).with_name('test_section_timing.py'))


def processes():
    out=F.population()
    for index,p in enumerate(out):
        p.update(index=index,meta=dict(PID=index+100,Creation=index+200,Frequency=10000000))
        for ordinal,r in enumerate(p['rows']):
            begin=(ordinal+1)*1000000;end=begin+round(r['seconds']*10000000)
            r.update(process=index,ordinal=ordinal,name=S.cases()[r['case']]['name'],role=r['side'],position=ordinal%10,
                begin_qpc=begin,end_qpc=end,thread_ms=r['thread_ticks']/10000,process_ms=r['process_ticks']/10000,
                before_qpc=[begin-2,begin-1],after_qpc=[end+1,end+2])
    return out


class Models(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.processes=processes();cls.original=E.M.summarize(cls.processes,[],'prefix')
        cls.original['qualification']['qualified']=False
        cls.original['qualification']['aa_failed']=[dict(comparison='batch-layout-aa',name='forward-0')]
        cls.report=E.summarize(cls.processes,cls.original)

    def own(self,comparison):
        nm,ns,dm,ds=E.M.COMPARISONS[comparison]
        return [r for r in self.processes[0]['rows'] if r['case']==0 and (r['mode'],r['role']) in [(nm,ns),(dm,ds)]]

    def test_full_population_both_parent_failures_and_original_decision_preserved(self):
        r=self.report;self.assertEqual(r['all_accounting']['windows'],100800)
        self.assertEqual((r['exact_original_endpoints'],len(r['aa_cells']),len(r['cross_comparison_cells'])),(1295,2520,1512))
        self.assertEqual(sum(v['absolute_log_difference']['count'] for v in r['aa_slot_gaps']),50400)
        self.assertEqual(r['original_qualification'],self.original['qualification'])
        for key in ['parent_case_regressions','layout_case_regressions']:
            self.assertEqual(r['original_'+key],self.original[key])
        self.assertEqual(r['original_rust_outliers'],self.original['rust_over_1_25'])
        for key in ['eligible','adopted','new_sampling','performance_acceptance','original_candidate_runtime_gate']:self.assertFalse(r[key])
        self.assertEqual(r['candidate_kind'],'prefix');self.assertEqual(r['failure_counts_by_length'],{'0':1})
        self.assertEqual(sum(r['formal_windows_by_length'].values()),100800)

    def test_all_six_cross_families_and_forty_original_references_per_cell(self):
        self.assertEqual({c['comparison'] for c in self.report['cross_comparison_cells'].values()},set(E.CROSS))
        for cell in self.report['cross_comparison_cells'].values():
            expected=.75 if cell['comparison'].endswith('/parent') else 1.5/1.8 if cell['comparison'].endswith('/layout') else 1.5/.8
            self.assertAlmostEqual(cell['ratio'],expected);self.assertEqual(len(cell['mirrors']),10)
            refs=[part[role] for m in cell['mirrors'] for part in [m['first'],m['second']] for role in ['numerator','denominator']]
            self.assertEqual(len(refs),40);self.assertEqual(len({r['ordinal'] for r in refs}),40)
            self.assertTrue(all(r['before_qpc'][1]<r['begin_qpc']<r['end_qpc']<r['after_qpc'][0] for r in refs))
        self.assertTrue(all(c['central_mirror_pairs']==[4,5] and c['ratio']==1 for c in self.report['aa_cells'].values()))

    def test_missing_duplicate_mixed_and_wrong_mirror_windows_refused(self):
        comparison=E.CROSS[0];rows=self.own(comparison)
        for damaged in [rows[:-1],rows[:-1]+[rows[0]],[dict(r,case=1) if i==0 else r for i,r in enumerate(rows)]]:
            with self.assertRaises(ValueError):E.cell(damaged,comparison)
        damaged=copy.deepcopy(rows);damaged[0]['position']=10
        with self.assertRaisesRegex(ValueError,'mirror'):E.cell(damaged,comparison)
        with self.assertRaises(ValueError):E.cell(rows,'candidate-batch/scalar')
        with self.assertRaises(ValueError):E.cell(rows,'unknown')

    def test_long_window_kept_but_does_not_replace_original_central_statistic(self):
        comparison=E.CROSS[0];rows=copy.deepcopy(self.own(comparison));rows[0]['seconds']*=100
        cell=E.cell(rows,comparison);self.assertEqual(len(cell['mirrors']),10);self.assertAlmostEqual(cell['ratio'],.75)
        self.assertTrue(any(abs(m['log_ratio']-math.log(.75))>1 for m in cell['mirrors']))

    def test_changed_original_aa_or_either_parent_statistic_refused(self):
        for comparison in ['batch-layout-aa','scalar-candidate/parent','batch-candidate/layout','batch-candidate/internal']:
            original=copy.deepcopy(self.original);original['families'][comparison]['cases'][0]['process_logs'][0]+=1
            with self.assertRaisesRegex(ValueError,'original process statistic'):E.summarize(self.processes,original)
        with self.assertRaisesRegex(ValueError,'seven formal'):E.summarize(self.processes[:-1],self.original)

    def test_all_original_candidate_kinds_freeze_complete_sources(self):
        for kind in ['section','paired','prefix']:
            self.assertEqual(set(E.sources(kind)),set(E.M.source_names(kind)+E.EXTRA))
            self.assertEqual(len(E.sources(kind)),len(set(E.sources(kind))))
        for bad in ['guard-store','../prefix','unknown']:
            with self.assertRaises(ValueError):E.sources(bad)

    def test_failed_case_and_aggregate_reference_all_original_cells(self):
        self.assertEqual(len(E.endpoint_cells('batch-internal-aa','all')),252)
        self.assertEqual(E.endpoint_cells('scalar-layout-aa','forward-0'),[f'{i}/0/0/1' for i in range(7)])
        self.assertEqual(self.report['failed_endpoint_cells'][0]['cells'],[f'{i}/0/1/1' for i in range(7)])


class Streams(unittest.TestCase):
    def setUp(self):
        self.fixture=F.Formal(methodName='test_full_formal_original_seconds_budgets_and_all_results')
        self.fixture.setUp();self.addCleanup(self.fixture.doCleanups);self.fixture.write();self.parsed=self.fixture.parse()

    def read(self):return E.raw_rows(self.fixture.path,0,self.parsed)

    def test_complete_positions_and_validated_snapshot_brackets(self):
        p=self.read();self.assertEqual(len(p['rows']),14400);self.assertEqual({r['position'] for r in p['rows']},set(range(10)))
        self.assertTrue(all(r['seconds']==.002 and r['signed_wall_minus_thread_ms']<0 for r in p['rows']))
        self.assertTrue(all(r['raw_cycle_delta']>0 and r['before_qpc'][1]<=r['begin_qpc']<r['end_qpc']<=r['after_qpc'][0] for r in p['rows']))
        self.assertEqual(E.D.accounting(p['rows'])['thread_filetime_gcd'],156250)

    def test_canonical_identity_population_restoration_and_clock_match_required(self):
        for edit in [lambda p:p['identity'].__setitem__(0,999),lambda p:p['rows'].pop(),lambda p:p.update(settings_restored=False),
                     lambda p:p['rows'][0].update(seconds=1),lambda p:p['rows'][0].update(raw_cycle_delta=0)]:
            saved=copy.deepcopy(self.parsed);edit(self.parsed)
            with self.assertRaises(ValueError):self.read()
            self.parsed=saved

    def test_changed_results_guards_footer_and_truncation_refused(self):
        f=self.fixture;original=f.path.read_bytes();first=12+struct.unpack_from('<I',original,8)[0]
        for offset,fmt,value in [(0,'i',999),(16,'i',1),(E.M.ROW.size+4,'i',123),(E.M.ROW.size+8,'I',1)]+[(E.M.ROW.size+12+i*4,'i',0) for i in range(8)]:
            data=bytearray(original);struct.pack_into('<'+fmt,data,first+offset,value);f.path.write_bytes(data)
            with self.assertRaises(ValueError):self.read()
        for damaged in [original[:-1],original+b'x',original.replace(b'ENDSB279',b'ENDSB273')]:
            f.path.write_bytes(damaged)
            with self.assertRaises(ValueError):self.read()

    def test_live_settings_still_required_by_canonical_parser(self):
        f=self.fixture;f.edit_after=lambda s:s['settings'].update(boost_disabled=0);f.write()
        with self.assertRaisesRegex(ValueError,'requested settings'):f.parse()

    def test_diagnostic_reader_does_not_execute_or_load_targets(self):
        with mock.patch.object(subprocess,'Popen',side_effect=AssertionError('No target execution')),mock.patch.object(ctypes,'CDLL',side_effect=AssertionError('No target loading')):
            p=self.read();E.D.accounting(p['rows'])


if __name__=='__main__':unittest.main()
