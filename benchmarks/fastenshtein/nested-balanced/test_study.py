from collections import Counter
import ast,copy,itertools,math,re,struct,tempfile,unittest
from pathlib import Path
from unittest.mock import patch
import protocol
study=protocol.P

class NestedCleanupTests(unittest.TestCase):
    def test_all_46_inputs_answers_and_fixed_rounding_retained(self):
        old=study.NATIVE.load('nested_cleanup_previous',study.ROOT/'benchmarks/fastenshtein/single-column/native.py').cases()
        actual=study.NATIVE.cases();self.assertEqual(46,len(actual))
        for a,b in zip(old,actual):
            self.assertEqual({k:v for k,v in a.items() if k!='Calls'},{k:v for k,v in b.items() if k!='Calls'})
            self.assertEqual(((a['Calls']+47)//48)*48,b['Calls']);self.assertLess(b['Calls']-a['Calls'],48)
        self.assertEqual(8388624,max(r['Calls'] for r in actual));self.assertTrue(all(r['Calls']%48==0 for r in actual))

    def test_full_schedule_permutations_positions_and_directed_neighbors(self):
        for process in range(7):
            groups=study.groups(process);self.assertEqual(920,len(groups));self.assertEqual({(c,s) for c in range(46) for s in range(20)},set(groups))
            self.assertEqual(groups[:46],study.groups(process,1))
            for epoch in range(4):
                orders=Counter();positions=Counter();neighbors=Counter()
                for sample in range(epoch*5,(epoch+1)*5):
                    rows=study.chunks(process,45,sample,480);self.assertEqual(240,len(rows))
                    for i in range(0,240,5):
                        order=tuple(r[0] for r in rows[i:i+5]);orders[order]+=1
                        positions.update((side,position) for position,side in enumerate(order));neighbors.update(zip(order,order[1:]))
                        if i%10==5:self.assertEqual(order,tuple(r[0] for r in rows[i-5:i])[::-1])
                self.assertEqual(set(study.ORDERS),set(orders));self.assertEqual({2},set(orders.values()))
                self.assertEqual({48},set(positions.values()));self.assertEqual({48},set(neighbors.values()))

    def test_complete_output_slots_and_five_buffer_rotation(self):
        for case in range(46):
            for epoch in range(4):
                slots=Counter()
                for sample in range(epoch*5,(epoch+1)*5):
                    rows=study.chunks(4,case,sample,480)
                    for side in range(5):
                        own=[(offset,count,slot) for who,offset,count,slot in rows if who==side]
                        self.assertEqual(list(range(0,480,10)),[v[0] for v in own]);self.assertEqual({10},{v[1] for v in own})
                        self.assertEqual(1,len({v[2] for v in own}));slots[side,own[0][2]]+=1
                self.assertEqual({1},set(slots.values()));self.assertEqual(25,len(slots))

    def test_loading_epochs_balance_all_four_sharpest_positions(self):
        for process in range(7):
            orders=[study.load_order(process,e) for e in range(4)]
            self.assertTrue(all(sorted(o)==list(range(5)) and o[-1]==4 for o in orders))
            for side in range(4):self.assertEqual(list(range(4)),sorted(o.index(side) for o in orders))

    def test_actual_module_bases_must_balance_not_just_load_order(self):
        epochs=[dict(Modules=[dict(Base=100+study.load_order(3,e).index(s)) for s in range(5)]) for e in range(4)]
        self.assertEqual([],study.layout_failures(epochs,3))
        for key in ['repeated','different','missing']:
            bad=copy.deepcopy(epochs)
            if key=='repeated':bad[3]['Modules'][0]['Base']=bad[0]['Modules'][0]['Base']
            elif key=='different':bad[3]['Modules'][0]['Base']=999
            else:bad.pop()
            self.assertTrue(study.layout_failures(bad,3))

    def test_epoch_log_medians_have_equal_weight_before_process_bootstrap(self):
        offsets=[-.2,.1,.1,.9];times={(0,e*5+s,k):math.exp(offsets[e]+(-1 if s==0 else 1 if s==4 else 0)) if k==1 else 1 for e in range(4) for s in range(5) for k in range(2)}
        self.assertAlmostEqual(sum(offsets)/4,study.process_log(times,0,1,0))
        self.assertNotAlmostEqual(.1,study.process_log(times,0,1,0))

    def test_rust_schedule_table_and_budgets_match_independent_model(self):
        host=(study.ROOT/'benchmarks/fastenshtein/nested-balanced/host.rs').read_text(encoding='utf-8')
        actual=ast.literal_eval(re.search(r'const ORDERS:\[\[usize;5\];60\]=(\[.*?\]);',host)[1])
        self.assertEqual([list(o) for o in itertools.permutations(range(5)) if o<o[::-1]],actual)
        self.assertIn('ORDERS[(sample*24+pair+case+index)%60]',host);self.assertIn('c.calls/48',host)
        rows=study.NATIVE.cases();self.assertEqual(7*4*5*46*48*5,1545600)
        self.assertEqual(7*20*5*sum(c['Calls'] for c in rows),25868337600)

    def test_exact_bootstrap_retains_50_tail_correction_and_seven_processes(self):
        logs=[-.12,-.04,-.01,0,.03,.08,.19];actual=study.bounds(logs)
        expanded=sorted(math.exp(sum(logs[i] for i in choice)/7) for choice in itertools.product(range(7),repeat=7))
        self.assertEqual(expanded[math.floor(.05/50*len(expanded))],actual['Lower']);self.assertEqual(expanded[math.ceil((1-.05/50)*len(expanded))-1],actual['Upper'])
        for invalid in [[0]*6,[0]*6+[float('nan')]]:
            with self.assertRaises(ValueError):study.bounds(invalid)

    def report(self,duplicate=1,reference=1,after=1,rust=1,minimum=5):
        values=[1,duplicate,reference,after,rust]
        return dict(kind='formal',**study.analyze([{(c,s,k):100*values[k] for c in range(46) for s in range(20) for k in range(5)} for _ in range(7)],minimum))

    def test_every_control_and_minimum_service_required(self):
        self.assertTrue(self.report()['qualified'])
        for value in [1.04,.96]:self.assertEqual(50,len(self.report(duplicate=value)['qualification_failures']))
        self.assertFalse(self.report(minimum=4.99)['qualified'])

    def test_current_reference_and_rust_protection_cover_every_endpoint(self):
        report=self.report(after=1.11)
        for comparison in ['after/before','after/reference','after/rust']:
            failures=[v for v in report['protection_failures'] if v['comparison']==comparison]
            self.assertEqual(set(range(46))|{n for n,_ in study.AGGREGATES},{v['case'] for v in failures})
        self.assertEqual([],self.report(after=.9)['protection_failures'])

    def test_aggregates_keep_all_legacy_and_single_column_members(self):
        times=[{(c,s,k):100*(4 if c>=20 else 2 if c in [15,16,17] else 1) if k==3 else 100 for c in range(46) for s in range(20) for k in range(5)} for _ in range(7)]
        a=study.analyze(times,5)['families']['after/before']['aggregates']
        self.assertEqual(1,a['main17']['Ratio']);self.assertAlmostEqual(2**(3/20),a['all20']['Ratio']);self.assertEqual(4,a['single26']['Ratio']);self.assertAlmostEqual(2**(55/46),a['all46']['Ratio'])

    def test_full_heap_models_include_last_new_task_and_positive_control(self):
        rows=[]
        for i,c in enumerate(study.NATIVE.cases()):
            n,m=len(c['First']),len(c['Second']);row=dict(Case=i,FirstLength=n,SecondLength=m)
            for key,size,export,count,want in [('Calibration',17,'iat-control',17,0),('Heap',m*4,'distance',m,c['Expected'])]:
                blocks=int(size>0);row[key]=dict(PrimaryBaseline='Rust',Export=export,Count=count,Seed=0,Output=want,Allocations=blocks,Frees=blocks,Reallocations=0,TotalRequestedBytes=size,TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=size,PeakLiveHeapBytes=size,PeakLiveBlocks=blocks,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={str(size)+'/0':1} if blocks else {})
            rows.append(row)
        study.NATIVE.inspect_heap(rows)
        for key in ['Calibration','Heap']:
            bad=copy.deepcopy(rows);bad[-1][key]['Frees']=0
            with self.assertRaises(ValueError):study.NATIVE.inspect_heap(bad)

    def test_abi_every_utf16_unit_length_call_and_answer(self):
        rows=study.NATIVE.cases();data=study.encode(rows);self.assertEqual(46,struct.unpack_from('<i',data)[0]);at=4
        for row in rows:
            for key in ['First','Second']:
                n=struct.unpack_from('<i',data,at)[0];at+=4;actual=list(struct.unpack_from('<'+'H'*n,data,at));at+=2*n;self.assertEqual(row[key],actual)
            self.assertEqual((row['Calls'],row['Expected']),struct.unpack_from('<ii',data,at));at+=8
        self.assertEqual(at,len(data))

    def test_dependencies_and_nested_inventory_include_license(self):
        self.assertEqual(len(study.SOURCES),len(set(study.SOURCES)));self.assertTrue(all((study.ROOT/p).is_file() for p in study.SOURCES));self.assertIn('third_party/fastenshtein/LICENSE',study.SOURCES)
        with tempfile.TemporaryDirectory() as name:
            folder=Path(name);(folder/'manifest.json').write_text('{}');(folder/'child').mkdir();(folder/'child/manifest.json').write_text('{}');self.assertEqual({'child/manifest.json'},set(study.inventory(folder)))

    def test_qualification_keeps_baseline_failures_as_diagnostics(self):
        row=protocol.state('qualification',self.report(after=1.11));self.assertTrue(row['eligible']);self.assertFalse(row['timing_passed']);self.assertEqual(150,len(row['baseline_protection_failures']))

    def test_smoke_and_failed_qualification_never_accept(self):
        for kind in ['smoke','qualification','candidate']:
            report=self.report(after=.9);report['kind']='smoke'
            for inner in [report,self.report(duplicate=1.04,after=.9)]:
                result=protocol.state(kind,inner);self.assertFalse(result['eligible']);self.assertFalse(result['timing_passed'])

    def test_new_improvement_gate_does_not_waive_any_current_reference_or_rust_failure(self):
        self.assertFalse(protocol.state('candidate',self.report())['timing_passed'])
        self.assertTrue(protocol.state('candidate',self.report(after=.9))['timing_passed'])
        report=self.report(after=.9,reference=.8)
        row=protocol.state('candidate',report);self.assertFalse(row['timing_passed']);self.assertTrue(any(f['comparison']=='after/reference' for f in row['acceptance_failures']))

    def test_failed_qualification_blocks_rebuild_and_candidate_before_output(self):
        with patch.object(protocol,'verify',return_value={'eligible':False}),patch.object(protocol.shutil,'copytree') as copy,patch.object(protocol,'freeze') as freeze:
            with self.assertRaises(ValueError):protocol.rebuild(None,None,None)
            with self.assertRaises(ValueError):protocol.candidate(None,None,None)
            copy.assert_not_called();freeze.assert_not_called()

    def test_wrong_prepared_binding_blocks_candidate_before_output_and_sampling(self):
        with patch.object(protocol,'verify',return_value={'eligible':True}),patch.object(protocol,'candidate_inputs',side_effect=ValueError('wrong prepared')),patch.object(protocol,'freeze') as freeze,patch.object(protocol.P,'measure') as measure:
            with self.assertRaises(ValueError):protocol.candidate(None,None,None)
            freeze.assert_not_called();measure.assert_not_called()

if __name__=='__main__':unittest.main()
