"""Generated protocol/statistic refusal tests; never measurement evidence."""
import copy,importlib.util,io,itertools,json,math,statistics,struct,sys,tempfile,unittest
from pathlib import Path
sys.dont_write_bytecode=True
spec=importlib.util.spec_from_file_location('section_timing',Path(__file__).with_name('section-timing.py'));M=importlib.util.module_from_spec(spec);spec.loader.exec_module(M)
G,T,S=M.G,M.T,M.S
Base=S.load('section_test_fixture',Path(__file__).with_name('test_guarded.py'))


def population():
    out=[]
    for index in range(7):
        rows=[]
        for case,sample,mode,side in M.sequence(index):
            seconds=.01*[2.,2.,1.8,1.8,1.5,1.5,1.,1.,.8,.8][side]*(.5 if mode else 1.)
            rows.append(dict(case=case,sample=sample,mode=mode,side=side,calls=S.cases()[case]['calls'],seconds=seconds,wall_ms=seconds*1000,
                observation_ms=seconds*1000+.01,thread_ticks=156250,process_ticks=156250,signed_wall_minus_thread_ms=-.1,raw_cycle_delta=123))
        out.append(dict(rows=rows,windows=len(rows),results=sum(r['calls'] for r in rows),snapshots=len(rows)*2+3,settings_restored=True))
    return out


class Models(unittest.TestCase):
    def test_prefix_kind_keeps_all_thresholds_roles_and_actual_controls(self):
        old=M.policy();new=M.policy('prefix')
        self.assertEqual(new.pop('candidate_kind'),'prefix')
        self.assertIn('guard-store-composed',new.pop('layout_control'));self.assertEqual(new,old)
        self.assertEqual(M.verifier_name('prefix'),'prefix-padding.py')
        self.assertEqual(M.verifier_name('paired'),'paired-layout.py')
        self.assertEqual(M.verifier_name('section'),'function-sections.py')
        self.assertTrue(set(M.SOURCES)<=set(M.source_names('prefix')))
        self.assertTrue(set(G.source_names('guard-store'))<=set(M.source_names('prefix')))
        self.assertEqual(len(M.source_names('prefix')),len(set(M.source_names('prefix'))))
        self.assertEqual(M.libraries(Path('production'),Path('prefix')),[Path(p) for p in ['production/sharpest-o2.dll','prefix/parent/sharpest-o2.dll','prefix/store/sharpest-store-o2.dll','production/rust_o2.dll','production/rust_internal_o2.dll']])

    def test_frozen_candidate_policies_cannot_be_relabelled(self):
        with tempfile.TemporaryDirectory() as temp:
            folder=Path(temp)
            for kind in ['section','paired','prefix']:
                (folder/M.verifier_name(kind)).write_text('def policy():return '+repr(dict(candidate=kind)),encoding='utf-8')
            values={kind:M.candidate_policy(folder,kind) for kind in ['section','paired','prefix']}
            self.assertEqual(values,{kind:dict(candidate=kind) for kind in values})
            with self.assertRaises(ValueError):M.candidate_policy(folder,'guard-store')
            (folder/'prefix-padding.py').unlink()
            with self.assertRaises(FileNotFoundError):M.candidate_policy(folder,'prefix')

    def test_prefix_ancestry_preserves_original_production_parent(self):
        with tempfile.TemporaryDirectory() as temp:
            folder=Path(temp);parent=folder/'production';candidate=folder/'prefix';candidate.mkdir();digest='a'*64
            S.save(candidate/'origin.json',dict(prepared=str(parent),prepared_sha256=digest))
            M.parent_contract(parent,candidate,digest,'prefix')
            for other,other_digest in [(folder/'other',digest),(parent,'b'*64)]:
                with self.assertRaisesRegex(ValueError,'Same actual production'):M.parent_contract(other,candidate,other_digest,'prefix')

    def test_prefix_summary_preserves_every_original_statistic_and_gate(self):
        rows=population();old=M.summarize(rows,[]);new=M.summarize(rows,[],'prefix')
        self.assertEqual(new.pop('policy'),M.policy('prefix'));old.pop('policy');self.assertEqual(old,new)
        self.assertEqual((new['timed_windows'],new['logical_results'],new['timed_snapshots']),(100800,295651910400,201621))
        for key in ['adopted','production_change','performance_acceptance']:self.assertFalse(new[key])

    def test_paired_kind_is_explicit_and_preserves_every_original_threshold(self):
        old=M.policy();paired=M.policy('paired')
        self.assertNotIn('candidate_kind',old);self.assertEqual(paired.pop('candidate_kind'),'paired')
        self.assertIn('common function RVA',paired.pop('layout_control'));self.assertEqual(paired,old)
        self.assertEqual(M.source_names(),M.SOURCES)
        self.assertEqual(M.source_names('paired'),M.SOURCES)
        self.assertEqual(M.libraries(Path('production'),Path('paired')),[Path(p) for p in ['production/sharpest-o2.dll','paired/parent/sharpest-o2.dll','paired/store/sharpest-store-o2.dll','production/rust_o2.dll','production/rust_internal_o2.dll']])
        for kind in ['store','unknown','']:
            with self.assertRaisesRegex(ValueError,'known section'):M.policy(kind)
            with self.assertRaisesRegex(ValueError,'known section'):M.source_names(kind)

    def test_paired_ancestry_requires_frozen_section_input_and_same_production_parent(self):
        with tempfile.TemporaryDirectory() as temp:
            folder=Path(temp);section=folder/'section';paired=folder/'paired';section.mkdir();paired.mkdir()
            parent=folder/'production';digest='1'*64
            S.save(section/'origin.json',dict(prepared=str(parent),prepared_sha256=digest));S.save(section/'manifest.json',S.inventory(section))
            S.save(paired/'origin.json',dict(archive=str(section),archive_sha256=M.sha(section/'manifest.json')))
            M.parent_contract(parent,section,digest);M.parent_contract(parent,paired,digest,'paired')
            with self.assertRaisesRegex(ValueError,'section input'):M.parent_contract(parent,paired,digest)
            with self.assertRaisesRegex(ValueError,'paired-link input'):M.parent_contract(parent,section,digest,'paired')
            with self.assertRaisesRegex(ValueError,'Same actual production'):M.parent_contract(parent,paired,'2'*64,'paired')
            with self.assertRaisesRegex(ValueError,'Same actual production'):M.parent_contract(folder/'other',paired,digest,'paired')
            (section/'extra').write_bytes(b'unexpected')
            with self.assertRaises(ValueError):M.parent_contract(parent,paired,digest,'paired')

    def test_paired_summary_keeps_all_results_statistics_and_no_adoption(self):
        p=population();old=M.summarize(p,[]);paired=M.summarize(p,[],'paired')
        self.assertEqual(paired.pop('policy'),M.policy('paired'));old.pop('policy');self.assertEqual(paired,old)
        self.assertEqual(paired['timed_windows'],100800)
        for key in ['adopted','production_change','performance_acceptance']:self.assertFalse(paired[key])

    def test_every_process_case_position_adjacency_and_mode_is_balanced(self):
        for i in range(7):
            self.assertEqual(M.schedule_check(list(M.sequence(i))),dict(windows=14400,role_position_count=2,directed_adjacency_count=2))
            self.assertEqual(len(list(M.sequence(i,True))),1440)
        for i in [-1,7]:
            with self.assertRaises(ValueError):list(M.sequence(i))
        rows=list(M.sequence(0));rows[-1]=rows[0]
        with self.assertRaises(ValueError):M.schedule_check(rows)

    def test_actual_parent_is_retained_and_five_distinct_libraries_are_explicit(self):
        p,c=Path('parent'),Path('candidate')
        self.assertEqual(M.libraries(p,c),[p/'sharpest-o2.dll',c/'parent/sharpest-o2.dll',c/'store/sharpest-store-o2.dll',p/'rust_o2.dll',p/'rust_internal_o2.dll'])
        args=M.arguments(p,0,'check',c,'guarded');self.assertEqual(len(args),16)
        for i in [1,3,5,7,9]:self.assertEqual(args[i],args[i+1])
        self.assertEqual(len(set(args[1:11])),5)

    def test_all_original_thresholds_and_all_1295_endpoints(self):
        p=M.policy();self.assertEqual(p['candidate_gate'],T.policy()['candidate_gate']);self.assertEqual(p['calls'],T.policy()['calls'])
        self.assertEqual((p['minimum_window_ms'],p['aa_factor'],p['maximum_result_buffer_bytes']),(1,1.03,S.LIMIT))
        self.assertEqual(len(M.COMPARISONS),35);self.assertEqual(sum(n.endswith('-aa') for n in M.COMPARISONS),10)
        self.assertEqual(len(M.COMPARISONS)*37,1295)
        self.assertEqual(M.COMPARISONS['scalar-candidate/parent'],(0,4,0,0))
        self.assertEqual(M.COMPARISONS['batch-candidate/layout'],(1,4,1,2))
        self.assertEqual(M.COMPARISONS['scalar-layout/parent'],(0,2,0,0))
        for n in M.SOURCES:self.assertTrue((S.ROOT/n).is_file() or n==G.HELPER)

    def test_shared_loader_loops_inputs_and_checker_remain_exact(self):
        old=(M.HERE/'guarded-host.rs').read_text();new=(M.HERE/'section-host.rs').read_text()
        for begin,end in [('fn clock(', 'fn orders('),('#[derive(PartialEq,Eq)]','fn main()')]:
            self.assertEqual(old[old.index(begin):old.index(end)],new[new.index(begin):new.index(end)])
        args=M.build_args('rustc',Path('out'))
        self.assertEqual(args[1],Path('out/source/benchmarks/sequence-batches/section-host.rs'));self.assertEqual(args[-3],'scan_section_host')
        self.assertEqual(args[2:-4],G.build_args('rustc',Path('out'))[2:-4])

    def test_bootstrap_quantiles_match_all_ordered_resamples(self):
        logs=[-.02,-.01,0.,.01,.02,.03,.04];actual=M.bounds(logs)
        values=sorted(math.exp(sum(logs[i] for i in indices)/7) for indices in itertools.product(range(7),repeat=7));tail=.05/(2*37*35)
        self.assertAlmostEqual(actual['lower'],values[math.floor(tail*7**7)],places=14)
        self.assertAlmostEqual(actual['upper'],values[math.ceil((1-tail)*7**7)-1],places=14)
        self.assertAlmostEqual(actual['ratio'],math.exp(statistics.mean(logs)))
        for values in [logs[:-1],[float('nan')]*7]:
            with self.assertRaises(ValueError):M.bounds(values)

    def test_full_population_comparison_directions_and_no_automatic_adoption(self):
        r=M.summarize(population(),[])
        self.assertEqual((r['timed_windows'],r['logical_results'],r['timed_snapshots']),(100800,295651910400,201621))
        self.assertEqual(sum(len(v['cases'])+1 for v in r['families'].values()),1295)
        self.assertEqual(r['observed']['negative_wall_minus_thread'],100800)
        for n,ratio in [('scalar-candidate/parent',.75),('scalar-candidate/layout',1.5/1.8),('scalar-layout/parent',.9),('batch-candidate/internal',1.875),('candidate-batch/scalar',.5)]:
            self.assertAlmostEqual(r['families'][n]['all']['ratio'],ratio)
        self.assertTrue(r['qualification']['qualified']);self.assertFalse(r['candidate_runtime_gate'])
        for key in ['adopted','production_change','performance_acceptance']:self.assertFalse(r[key])
        f=copy.deepcopy(r['families'])
        for ref in ['rust','internal']:
            for path in ['scalar','batch']:f[path+'-candidate/'+ref]['all']['upper']=1.0
        self.assertTrue(M.gates(f,[])['candidate_runtime_gate'])
        for comparison in ['scalar-candidate/parent','batch-candidate/layout']:
            changed=copy.deepcopy(f);changed[comparison]['cases'][0]['upper']=1.06
            self.assertFalse(M.gates(changed,[])['candidate_runtime_gate'])
        changed=copy.deepcopy(f);changed['scalar-layout-aa']['all']['upper']=1.031
        self.assertFalse(M.gates(changed,[])['candidate_runtime_gate'])
        self.assertFalse(M.gates(f,[dict(ms=.9)])['candidate_runtime_gate'])

    def test_no_missing_duplicate_nan_or_check_budget_statistics(self):
        p=population();p[0]['rows'].pop()
        with self.assertRaisesRegex(ValueError,'complete formal'):M.summarize(p,[])
        p=population();p[0]['rows'][-1]=p[0]['rows'][0]
        with self.assertRaisesRegex(ValueError,'complete formal'):M.summarize(p,[])
        p=population();p[0]['rows'][0]['seconds']=float('nan')
        with self.assertRaisesRegex(ValueError,'finite positive'):M.summarize(p,[])


class Streams(Base.Streams):
    checking=True

    def setUp(self):
        Base.Streams.setUp(self);self.launch['command']=M.arguments(self.folder/'prepared/inputs',0,'check',self.path,'guarded');self.meta['LoadOrder']=M.LOADS[0]
        template=self.meta['Modules'][0];modules=[]
        for i,name in enumerate(M.MODULES):
            m=copy.deepcopy(template);offset=i*0x10000;m['Base']+=offset;m['Path']=str(self.folder/'prepared/inputs'/(name+'.dll'))
            for key in ['Scalars','Batches']:m[key]=[v+offset for v in m[key]]
            modules.extend([m,copy.deepcopy(m)])
        self.meta['Modules']=modules

    def write(self):
        if not self.checking:
            self.path=self.folder/'0.bin';self.launch['command']=M.arguments(self.folder/'prepared/inputs',0,'time',self.path,'guarded')
            self.launch['qpc_after']=1000000000;self.meta.update(Testing=False,Warmups=2,Samples=20)
        stream=io.BytesIO()
        def obj(value):
            data=json.dumps(value).encode();stream.write(struct.pack('<I',len(data))+data)
        stream.write(b'SCANB279');obj(self.meta);last=30;rows=0
        for ordinal,(ci,si,mi,ki) in enumerate(M.sequence(0,self.checking)):
            calls=128 if self.checking else S.cases()[ci]['calls'];ticks=1 if self.checking else 20000
            before=self.snap(last+10,ticks=ordinal*312500);after=self.snap(last+ticks+14,ticks=ordinal*312500+156250)
            row=[ci,si,mi,ki,calls,last+12,last+12+ticks,156250,156250,2,2];result=[1,S.cases()[ci]['expected'],calls,*([0x5A5A5A5A]*8)]
            if ordinal==0:self.edit_before(before);self.edit_after(after);self.edit_row(row);self.edit_result(result)
            stream.write(M.ROW.pack(*row));stream.write(struct.pack('<IiI8i',*result));obj(before);obj(after);last+=ticks+20;rows+=1
        stream.write(b'ENDSB279');stream.write(struct.pack('<IqQ',rows,last+22,15));restored=self.snap(last+20,False,ticks=rows*312500);self.edit_restored(restored);obj(restored)
        self.path.write_bytes(stream.getvalue())

    def parse(self):return M.parse(self.path,self.launch,self.folder,0,'guarded',self.checking,self.pe)

    def test_complete_stream_preserves_negative_gap_and_live_exit(self):
        self.write();r=self.parse();self.assertEqual((r['windows'],r['results'],r['snapshots']),(1440,184320,2883))
        self.assertTrue(r['settings_restored']);self.assertTrue(all(v['signed_wall_minus_thread_ms']<0 for v in r['rows']))
        data=self.path.read_bytes();self.assertTrue(M.completed_suffix(data));self.assertFalse(G.completed_suffix(data))
        for bad in [data[:-1],data+b'\0',b'ENDSB279']:self.assertFalse(M.completed_suffix(bad))

    def test_fifth_module_is_checked_and_cannot_substitute_for_another(self):
        self.meta['Modules'][9]['Batches'][5]+=1;self.reject('A/A')
        self.meta['Modules'][9]=copy.deepcopy(self.meta['Modules'][8]);self.meta['Modules'][8]['Batches'][5]+=1
        self.meta['Modules'][9]=copy.deepcopy(self.meta['Modules'][8]);self.reject('export')
        self.meta['Modules'][8]=copy.deepcopy(self.meta['Modules'][6]);self.meta['Modules'][9]=copy.deepcopy(self.meta['Modules'][6]);self.reject('five modules')


class Formal(unittest.TestCase):
    setUp=Streams.setUp
    snap=Base.Streams.snap
    write=Streams.write
    parse=Streams.parse
    checking=False

    def test_full_formal_original_seconds_budgets_and_all_results(self):
        self.write();r=self.parse();self.assertEqual((r['windows'],r['results'],r['snapshots']),(14400,42235987200,28803))
        self.assertTrue(all(v['seconds']==.002 for v in r['rows']))
        self.assertEqual({r['calls'] for r in r['rows']},{c['calls'] for c in S.cases()})

    def test_formal_budget_and_zero_clock_rejected(self):
        for offset,value,pattern in [(4,128,'budget'),(6,42,'clocks')]:
            self.edit_row=lambda row:row.__setitem__(offset,value);self.write()
            with self.assertRaisesRegex(ValueError,pattern):self.parse()

    def test_formal_guard_and_execution_settings_are_still_required(self):
        self.edit_after=lambda s:s['settings'].update(boost_disabled=0);self.write()
        with self.assertRaisesRegex(ValueError,'requested settings'):self.parse()
        self.edit_after=lambda s:None;self.edit_result=lambda r:r.__setitem__(10,0);self.write()
        with self.assertRaisesRegex(ValueError,'guards'):self.parse()


if __name__=='__main__':unittest.main()
