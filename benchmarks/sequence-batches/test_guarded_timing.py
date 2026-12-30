"""Formal stream and unchanged statistical gate models, never measurement evidence."""
import importlib.util,io,json,math,struct,sys,unittest
from pathlib import Path
sys.dont_write_bytecode=True
spec=importlib.util.spec_from_file_location('guarded_timing',Path(__file__).with_name('guarded-timing.py'));M=importlib.util.module_from_spec(spec);spec.loader.exec_module(M)
G,T,S=M.G,M.T,M.S
Base=S.load('guarded_test_fixture',Path(__file__).with_name('test_guarded.py'))


def processes():
    out=[]
    for index in range(7):
        rows=[]
        for case,sample,mode,side in T.sequence(index):
            seconds=.01*[2.,2.,1.5,1.5,1.,1.,.8,.8][side]*(.5 if mode else 1.)
            rows.append(dict(case=case,sample=sample,mode=mode,side=side,calls=S.cases()[case]['calls'],seconds=seconds,wall_ms=seconds*1000,
                observation_ms=seconds*1000+.01,thread_ticks=156250,process_ticks=156250,signed_wall_minus_thread_ms=-.1,raw_cycle_delta=123))
        out.append(dict(rows=rows,windows=len(rows),results=sum(r['calls'] for r in rows),snapshots=len(rows)*2+3,settings_restored=True))
    return out


class Models(unittest.TestCase):
    def test_store_policy_preserves_original_formal_gates(self):
        original=M.policy();store=M.policy('store');self.assertNotIn('candidate_kind',original)
        self.assertEqual(store.pop('candidate_kind'),'store');self.assertEqual(store,original)
        with self.assertRaises(ValueError):M.policy('unknown')

    def test_store_full_population_keeps_failures_and_never_adopts_automatically(self):
        report=M.summarize(processes(),[],'store')
        self.assertEqual(report['policy'],M.policy('store'))
        self.assertEqual((report['timed_windows'],report['logical_results'],report['timed_snapshots']),(64512,189217222656,129045))
        self.assertTrue(report['qualification']['qualified']);self.assertFalse(report['candidate_runtime_gate'])
        self.assertAlmostEqual(report['families']['batch-candidate/internal']['all']['ratio'],1.875)
        self.assertEqual(sum(len(f['cases'])+1 for f in report['families'].values()),888)
        for key in ['adopted','production_change','performance_acceptance']:self.assertFalse(report[key])

    def test_policy_preserves_all_old_gates_and_profile(self):
        p=M.policy();self.assertEqual(p['base'],T.policy());self.assertEqual(p['processes'],7);self.assertEqual(p['profile'],'guarded')
        self.assertEqual(len(T.COMPARISONS),24);self.assertEqual(sum(n.endswith('-aa') for n in T.COMPARISONS),8)

    def test_full_population_directions_and_negative_observations(self):
        p=processes();r=M.summarize(p,[])
        self.assertEqual((r['timed_windows'],r['logical_results'],r['timed_snapshots']),(64512,189217222656,129045))
        self.assertEqual(r['observed']['negative_wall_minus_thread'],64512);self.assertEqual(r['observed']['thread_ticks_gcd'],156250)
        self.assertTrue(r['qualification']['qualified']);self.assertFalse(r['candidate_runtime_gate'])
        self.assertAlmostEqual(r['families']['scalar-candidate/parent']['all']['ratio'],.75)
        self.assertAlmostEqual(r['families']['batch-candidate/internal']['all']['ratio'],1.875)
        self.assertEqual(sum(len(v['cases'])+1 for v in r['families'].values()),888)
        self.assertFalse(r['performance_acceptance']);self.assertFalse(r['adopted']);self.assertFalse(r['production_change'])

    def test_no_omitted_or_duplicate_windows(self):
        p=processes();p[0]['rows'].pop()
        with self.assertRaisesRegex(ValueError,'complete formal'):M.summarize(p,[])
        p=processes();p[0]['rows'][-1]=p[0]['rows'][0]
        with self.assertRaisesRegex(ValueError,'complete formal'):M.summarize(p,[])

    def test_distribution_keeps_negative_values(self):
        self.assertEqual(M.distribution([-2,-1,0,10]),dict(minimum=-2,median=-.5,p95=10,maximum=10))
        for values in [[],[float('nan')],[float('inf')]]:
            with self.assertRaises(ValueError):M.distribution(values)

    def test_parser_contract_refuses_missing_or_unrelated_edits(self):
        with self.assertRaises(ValueError):M.parser_contract('','unexpected edit')
        text=Path(G.__file__).read_text(encoding='utf-8')
        with self.assertRaises(ValueError):M.parser_contract(text,text+'\n')

    def test_current_preflight_parser_is_compatible_with_itself(self):
        text=Path(G.__file__).read_text(encoding='utf-8');M.parser_contract(text,text)

    def test_guard_store_population_retains_rust_failures_original_gates_and_explicit_kind(self):
        report=M.summarize(processes(),[],'guard-store')
        policy=report['policy'].copy();self.assertEqual(policy.pop('candidate_kind'),'guard-store')
        self.assertEqual(policy,M.policy());self.assertEqual(report['policy'],M.policy('guard-store'))
        self.assertEqual((report['timed_windows'],report['logical_results'],report['timed_snapshots']),(64512,189217222656,129045))
        self.assertEqual(sum(len(f['cases'])+1 for f in report['families'].values()),888)
        self.assertTrue(report['qualification']['qualified']);self.assertFalse(report['candidate_runtime_gate'])
        self.assertFalse(report['rust_aggregate_gate']['scalar']);self.assertFalse(report['rust_aggregate_gate']['batch'])
        self.assertAlmostEqual(report['families']['batch-candidate/internal']['all']['ratio'],1.875)
        for key in ['adopted','production_change','performance_acceptance']:self.assertFalse(report[key])


class Streams(unittest.TestCase):
    setUp=Base.Streams.setUp
    snap=Base.Streams.snap

    def write(self):
        self.path=self.folder/'0.bin';self.launch['command']=G.arguments(self.folder/'prepared/inputs',0,'time',self.path,'guarded')
        self.meta.update(Testing=False,Warmups=2,Samples=16)
        stream=io.BytesIO()
        def obj(v):
            data=json.dumps(v).encode();stream.write(struct.pack('<I',len(data))+data)
        stream.write(b'SCANB273');obj(self.meta);last=30
        for ordinal,(ci,si,mi,ki) in enumerate(T.sequence(0)):
            c=S.cases()[ci];before=self.snap(last+10,ticks=ordinal*312500);after=self.snap(last+20014,ticks=ordinal*312500+156250)
            row=[ci,si,mi,ki,c['calls'],last+12,last+20012,156250,156250,2,2]
            if ordinal==0:self.edit_row(row);self.edit_before(before);self.edit_after(after)
            stream.write(T.ROW.pack(*row));stream.write(struct.pack('<IiI8i',1,c['expected'],c['calls'],*([0x5a5a5a5a]*8)));obj(before);obj(after);last+=30000
        stream.write(b'ENDSB273');stream.write(struct.pack('<IqQ',9216,last+22,15));obj(self.snap(last+20,False,ticks=9216*312500));self.path.write_bytes(stream.getvalue())

    def parse(self):return G.parse(self.path,self.launch,self.folder,0,'guarded',False,self.pe,output_name='0.bin')

    def test_full_formal_stream_and_original_seconds(self):
        self.write();r=self.parse();self.assertEqual((r['windows'],r['results'],r['snapshots']),(9216,27031031808,18435))
        self.assertTrue(all(v['seconds']==20000/10000000 for v in r['rows']));self.assertEqual({r['calls'] for r in r['rows']},{c['calls'] for c in S.cases()})

    def test_explicit_output_name_is_verified(self):
        self.write()
        with self.assertRaisesRegex(ValueError,'invocation'):G.parse(self.path,self.launch,self.folder,0,'guarded',False,self.pe)
        self.assertEqual(self.parse()['windows'],9216)

    def test_formal_zero_clock_refused(self):
        self.edit_row=lambda r:r.__setitem__(6,r[5]);self.write()
        with self.assertRaisesRegex(ValueError,'clocks'):self.parse()

    def test_formal_budget_cannot_be_check_budget(self):
        self.edit_row=lambda r:r.__setitem__(4,128);self.write()
        with self.assertRaisesRegex(ValueError,'budget'):self.parse()

    def test_formal_settings_still_required(self):
        self.edit_after=lambda s:s['settings'].update(boost_disabled=0);self.write()
        with self.assertRaisesRegex(ValueError,'requested settings'):self.parse()

    def test_guarded_mode_and_metadata_cannot_be_check(self):
        self.write();self.launch['command'][-3]='check'
        with self.assertRaisesRegex(ValueError,'invocation'):self.parse()


if __name__=='__main__':unittest.main()
