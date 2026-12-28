from collections import Counter
import copy,itertools,math,tempfile,unittest
from pathlib import Path
import study

class StaticImpactTests(unittest.TestCase):
    def test_all_twenty_tasks_and_fixed_calls_include_empty_and_asymmetric(self):
        original=study.NATIVE.COST.cases();actual=study.NATIVE.cases()
        self.assertEqual(20,len(actual));self.assertEqual(3,sum(not a['First'] or not a['Second'] for a in actual))
        self.assertEqual(['asymmetric-long-first','asymmetric-long-second'],[a['Name'] for a in actual[-2:]])
        for old,new in zip(original,actual):
            self.assertEqual({k:v for k,v in old.items() if k!='Calls'},{k:v for k,v in new.items() if k!='Calls'})
            work=len(new['First'])*len(new['Second'])
            expected=4194304 if work==0 else min(4194304,max(32,math.ceil(8388608/work/32)*32))
            self.assertEqual(expected,new['Calls']);self.assertEqual(0,new['Calls']%32)
        self.assertEqual(4452059136,sum(c['Calls'] for c in actual)*4*12*7)

    def test_complete_shuffled_schedule_and_mirrored_balanced_chunks(self):
        for process in range(7):
            self.assertEqual({(c,s) for c in range(20) for s in range(12)},set(study.groups(process)))
            self.assertEqual(240,len(study.groups(process)));self.assertEqual(study.groups(process)[:20],study.groups(process,1))
            orders=Counter();positions=Counter();neighbors=Counter()
            for sample in range(12):
                rows=study.chunks(process,13,sample,320);self.assertEqual(128,len(rows))
                for i in range(0,128,4):
                    order=tuple(r[0] for r in rows[i:i+4]);orders[order]+=1
                    for position,side in enumerate(order):positions[side,position]+=1
                    neighbors.update(zip(order,order[1:]))
                    if i%8==4:self.assertEqual(order,tuple(r[0] for r in rows[i-4:i])[::-1])
            self.assertEqual(set(study.ORDERS),set(orders));self.assertEqual({16},set(orders.values()))
            self.assertEqual({96},set(positions.values()));self.assertEqual({96},set(neighbors.values()))

    def test_every_output_slot_is_covered_and_physical_buffers_rotate(self):
        for case in range(20):
            slots=Counter()
            for sample in range(12):
                rows=study.chunks(4,case,sample,320)
                for side in range(4):
                    own=[(offset,count,slot) for who,offset,count,slot in rows if who==side]
                    self.assertEqual(list(range(0,320,10)),[v[0] for v in own]);self.assertEqual({10},{v[1] for v in own})
                    self.assertEqual(1,len({v[2] for v in own}));slots[side,own[0][2]]+=1
            self.assertEqual({3},set(slots.values()))

    def test_bootstrap_exact_seven_process_enumeration_uses_twenty_two_tails(self):
        logs=[-.12,-.04,-.01,0,.03,.08,.19];actual=study.bounds(logs)
        expanded=sorted(math.exp(sum(logs[i] for i in choice)/7) for choice in itertools.product(range(7),repeat=7))
        self.assertEqual(expanded[math.floor(.05/22*len(expanded))],actual['Lower'])
        self.assertEqual(expanded[math.ceil((1-.05/22)*len(expanded))-1],actual['Upper'])
        for invalid in [[0]*6,[0]*6+[float('nan')]]:
            with self.assertRaises(ValueError):study.bounds(invalid)

    def report(self,duplicate=1,after=1,rust=1,minimum=5):
        values=[1,duplicate,after,rust]
        return study.analyze([{(c,s,k):100*values[k] for c in range(20) for s in range(12) for k in range(4)} for _ in range(7)],minimum)

    def test_identical_control_and_service_qualification(self):
        self.assertTrue(self.report()['qualified'])
        for kwargs in [dict(duplicate=1.04),dict(duplicate=.96),dict(minimum=4.99)]:
            self.assertFalse(self.report(**kwargs)['qualified'])

    def test_every_case_and_both_aggregates_have_parent_and_rust_protection(self):
        for value,comparison in [(1.04,'after/before'),(1.11,'after/rust')]:
            failures=[v for v in self.report(after=value)['protection_failures'] if v['comparison']==comparison]
            self.assertEqual(set(range(20))|{'main17','all20'},{v['case'] for v in failures})
        self.assertEqual([],self.report(after=.9)['protection_failures'])

    def test_main17_excludes_only_empty_while_all20_keeps_them(self):
        times=[{(c,s,k):(400 if c in [15,16,17] and k==2 else 100) for c in range(20) for s in range(12) for k in range(4)} for _ in range(7)]
        aggregates=study.analyze(times,5)['families']['after/before']['aggregates']
        self.assertEqual(1,aggregates['main17']['Ratio']);self.assertAlmostEqual(4**(3/20),aggregates['all20']['Ratio'])

    def test_positive_heap_control_is_checked_independently_of_task_results(self):
        rows=[]
        for i,c in enumerate(study.NATIVE.cases()):
            n,m=len(c['First']),len(c['Second']);row=dict(Case=i,FirstLength=n,SecondLength=m)
            for key,size,export,count,want in [('Calibration',17,'iat-control',17,0),('Heap',m*4,'distance',m,c['Expected'])]:
                blocks=int(size>0)
                row[key]=dict(PrimaryBaseline='Rust',Export=export,Count=count,Seed=0,Output=want,Allocations=blocks,Frees=blocks,Reallocations=0,TotalRequestedBytes=size,TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=size,PeakLiveHeapBytes=size,PeakLiveBlocks=blocks,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={str(size)+'/0':1} if blocks else {})
            rows.append(row)
        study.NATIVE.inspect_heap(rows)
        for key in ['Calibration','Heap']:
            bad=copy.deepcopy(rows);bad[0][key]['Frees']=0
            with self.assertRaises(ValueError):study.NATIVE.inspect_heap(bad)

    def test_inventory_and_all_frozen_source_paths(self):
        self.assertEqual(len(study.SOURCES),len(set(study.SOURCES)));self.assertTrue(all((study.ROOT/p).is_file() for p in study.SOURCES))
        with tempfile.TemporaryDirectory() as name:
            folder=Path(name);(folder/'manifest.json').write_text('{}');(folder/'child').mkdir();(folder/'child/manifest.json').write_text('{}')
            self.assertEqual({'child/manifest.json'},set(study.inventory(folder)))
            (folder/'unexpected').write_text('x');self.assertEqual({'child/manifest.json','unexpected'},set(study.inventory(folder)))

if __name__=='__main__':unittest.main()
