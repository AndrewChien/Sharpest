from collections import Counter
import copy,itertools,math,struct,tempfile,unittest
from pathlib import Path
import study

class SingleColumnTests(unittest.TestCase):
    def test_all_legacy_inputs_and_results_retained_with_exact_double_repetitions(self):
        old=study.NATIVE.load('single_column_legacy',study.ROOT/'benchmarks/fastenshtein/drop-impact/native.py').cases();actual=study.NATIVE.cases()
        self.assertEqual(46,len(actual));self.assertEqual(3,sum(not a['First'] or not a['Second'] for a in actual))
        for a,b in zip(old,actual[:20]):
            self.assertEqual({k:v for k,v in a.items() if k!='Calls'},{k:v for k,v in b.items() if k!='Calls'})
            self.assertEqual(2*a['Calls'],b['Calls'])

    def test_new_twenty_six_inputs_are_distinct_single_columns_with_independent_answers(self):
        rows=study.NATIVE.cases()[20:]
        self.assertEqual(Counter({1:2,8:6,64:6,256:6,1024:6}),Counter(len(r['First']) for r in rows))
        self.assertEqual(26,len({(tuple(r['First']),tuple(r['Second'])) for r in rows}))
        for r in rows:
            n=len(r['First']);self.assertEqual([0xd800],r['Second']);self.assertEqual(n-int(0xd800 in r['First']),r['Expected'])
            self.assertEqual(study.NATIVE.ORACLE.oracle(r['First'],r['Second']),r['Expected'])
            hits=[i for i,v in enumerate(r['First']) if v==0xd800]
            if '-hit-all-' in r['Name']:self.assertEqual(list(range(n)),hits)
            if '-miss-all-' in r['Name']:self.assertEqual([],hits)
            if '-hit-first-' in r['Name']:self.assertEqual([0],hits)
            if '-hit-last-' in r['Name']:self.assertEqual([n-1],hits)
            if '-alternating-' in r['Name']:self.assertEqual(list(range(0,n,2)),hits)
            if '-seeded-half-' in r['Name']:self.assertTrue(0<len(hits)<n)

    def test_new_budgets_are_fixed_before_observation_and_complete_counts(self):
        rows=study.NATIVE.cases()
        for row in rows[20:]:
            n=len(row['First']);self.assertEqual(min(1048576,max(32,math.ceil(16777216/n/32)*32)),row['Calls'])
        self.assertTrue(all(r['Calls']%32==0 for r in rows));self.assertEqual(8388608,max(r['Calls'] for r in rows))
        self.assertEqual(12416323584,sum(r['Calls'] for r in rows)*4*12*7);self.assertEqual(494592,len(rows)*12*7*128)

    def test_complete_shuffled_schedule_and_all_permutations_positions_neighbors(self):
        for process in range(7):
            groups=study.groups(process);self.assertEqual(552,len(groups));self.assertEqual({(c,s) for c in range(46) for s in range(12)},set(groups))
            self.assertEqual(groups[:46],study.groups(process,1));orders=Counter();positions=Counter();neighbors=Counter()
            for sample in range(12):
                rows=study.chunks(process,45,sample,320);self.assertEqual(128,len(rows))
                for i in range(0,128,4):
                    order=tuple(r[0] for r in rows[i:i+4]);orders[order]+=1
                    for position,side in enumerate(order):positions[side,position]+=1
                    neighbors.update(zip(order,order[1:]))
                    if i%8==4:self.assertEqual(order,tuple(r[0] for r in rows[i-4:i])[::-1])
            self.assertEqual(set(study.ORDERS),set(orders));self.assertEqual({16},set(orders.values()))
            self.assertEqual({96},set(positions.values()));self.assertEqual({96},set(neighbors.values()))

    def test_all_output_slots_are_covered_and_physical_buffers_rotate(self):
        for case in range(46):
            slots=Counter()
            for sample in range(12):
                rows=study.chunks(4,case,sample,320)
                for side in range(4):
                    own=[(offset,count,slot) for who,offset,count,slot in rows if who==side]
                    self.assertEqual(list(range(0,320,10)),[v[0] for v in own]);self.assertEqual({10},{v[1] for v in own})
                    self.assertEqual(1,len({v[2] for v in own}));slots[side,own[0][2]]+=1
            self.assertEqual({3},set(slots.values()))

    def test_exact_bootstrap_uses_fifty_tails_and_seven_processes(self):
        logs=[-.12,-.04,-.01,0,.03,.08,.19];actual=study.bounds(logs)
        expanded=sorted(math.exp(sum(logs[i] for i in choice)/7) for choice in itertools.product(range(7),repeat=7))
        self.assertEqual(expanded[math.floor(.05/50*len(expanded))],actual['Lower'])
        self.assertEqual(expanded[math.ceil((1-.05/50)*len(expanded))-1],actual['Upper'])
        for invalid in [[0]*6,[0]*6+[float('nan')]]:
            with self.assertRaises(ValueError):study.bounds(invalid)

    def report(self,duplicate=1,after=1,rust=1,minimum=5):
        values=[1,duplicate,after,rust]
        return study.analyze([{(c,s,k):100*values[k] for c in range(46) for s in range(12) for k in range(4)} for _ in range(7)],minimum)

    def test_every_identical_control_and_minimum_service_is_required(self):
        self.assertTrue(self.report()['qualified'])
        for value in [1.04,.96]:self.assertEqual(50,len(self.report(duplicate=value)['qualification_failures']))
        self.assertFalse(self.report(minimum=4.99)['qualified'])

    def test_all_cases_and_all_four_aggregates_have_both_protection_gates(self):
        for value,comparison in [(1.04,'after/before'),(1.11,'after/rust')]:
            failures=[v for v in self.report(after=value)['protection_failures'] if v['comparison']==comparison]
            self.assertEqual(set(range(46))|{n for n,_ in study.AGGREGATES},{v['case'] for v in failures})
        self.assertEqual([],self.report(after=.9)['protection_failures'])

    def test_legacy_and_new_aggregates_keep_their_full_independent_members(self):
        times=[{(c,s,k):100*(4 if c>=20 else 2 if c in [15,16,17] else 1) if k==2 else 100 for c in range(46) for s in range(12) for k in range(4)} for _ in range(7)]
        a=study.analyze(times,5)['families']['after/before']['aggregates']
        self.assertEqual(1,a['main17']['Ratio']);self.assertAlmostEqual(2**(3/20),a['all20']['Ratio'])
        self.assertEqual(4,a['single26']['Ratio']);self.assertAlmostEqual(2**(55/46),a['all46']['Ratio'])

    def test_heap_controls_and_last_new_task_are_actually_checked(self):
        rows=[]
        for i,c in enumerate(study.NATIVE.cases()):
            n,m=len(c['First']),len(c['Second']);row=dict(Case=i,FirstLength=n,SecondLength=m)
            for key,size,export,count,want in [('Calibration',17,'iat-control',17,0),('Heap',m*4,'distance',m,c['Expected'])]:
                blocks=int(size>0)
                row[key]=dict(PrimaryBaseline='Rust',Export=export,Count=count,Seed=0,Output=want,Allocations=blocks,Frees=blocks,Reallocations=0,TotalRequestedBytes=size,TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=size,PeakLiveHeapBytes=size,PeakLiveBlocks=blocks,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={str(size)+'/0':1} if blocks else {})
            rows.append(row)
        study.NATIVE.inspect_heap(rows)
        for key in ['Calibration','Heap']:
            bad=copy.deepcopy(rows);bad[-1][key]['Frees']=0
            with self.assertRaises(ValueError):study.NATIVE.inspect_heap(bad)

    def test_abi_encoding_retains_every_utf16_unit_length_call_and_answer(self):
        rows=study.NATIVE.cases();data=study.encode(rows);self.assertEqual(46,struct.unpack_from('<i',data)[0]);at=4
        for row in rows:
            for key in ['First','Second']:
                n=struct.unpack_from('<i',data,at)[0];at+=4;actual=list(struct.unpack_from('<'+'H'*n,data,at));at+=2*n
                self.assertEqual(row[key],actual)
            self.assertEqual((row['Calls'],row['Expected']),struct.unpack_from('<ii',data,at));at+=8
        self.assertEqual(at,len(data))

    def test_all_protocol_dependencies_exist_and_nested_manifests_are_inventoried(self):
        self.assertEqual(len(study.SOURCES),len(set(study.SOURCES)));self.assertTrue(all((study.ROOT/p).is_file() for p in study.SOURCES))
        self.assertIn('third_party/fastenshtein/LICENSE',study.SOURCES)
        with tempfile.TemporaryDirectory() as name:
            folder=Path(name);(folder/'manifest.json').write_text('{}');(folder/'child').mkdir();(folder/'child/manifest.json').write_text('{}')
            self.assertEqual({'child/manifest.json'},set(study.inventory(folder)))
            (folder/'unexpected').write_text('x');self.assertEqual({'child/manifest.json','unexpected'},set(study.inventory(folder)))

if __name__=='__main__':unittest.main()
