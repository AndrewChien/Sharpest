from collections import Counter
import math,tempfile,unittest
from pathlib import Path
from unittest.mock import patch
import study

class CsvImpactTests(unittest.TestCase):
    def test_all_permutations_positions_and_directed_neighbors_balance(self):
        for process in range(7):
            permutations=Counter();positions=Counter();neighbors=Counter()
            for sample in range(12):
                rows=study.chunks(process,13,sample,320)
                self.assertEqual(128,len(rows))
                for i in range(0,128,4):
                    order=tuple(row[0] for row in rows[i:i+4]);permutations[order]+=1
                    for position,side in enumerate(order):positions[side,position]+=1
                    neighbors.update(zip(order,order[1:]))
                    if i%8==4:self.assertEqual(order,tuple(row[0] for row in rows[i-4:i])[::-1])
            self.assertEqual(set(study.ORDERS),set(permutations));self.assertEqual({16},set(permutations.values()))
            self.assertEqual({96},set(positions.values()));self.assertEqual({96},set(neighbors.values()))

    def test_full_output_slices_and_rotating_slots(self):
        for case in range(28):
            slots=Counter()
            for sample in range(12):
                rows=study.chunks(4,case,sample,320)
                for side in range(4):
                    actual=[(offset,count,slot) for who,offset,count,slot in rows if who==side]
                    self.assertEqual(list(range(0,320,10)),[v[0] for v in actual]);self.assertEqual({10},{v[1] for v in actual})
                    self.assertEqual(1,len({v[2] for v in actual}));slots[side,actual[0][2]]+=1
            self.assertEqual({3},set(slots.values()))

    def test_cases_and_samples_are_complete_deterministic(self):
        for index in range(7):
            rows=study.groups(index)
            self.assertEqual(336,len(rows));self.assertEqual({(c,s) for c in range(28) for s in range(12)},set(rows))
            self.assertEqual(rows,study.groups(index));self.assertEqual(rows[:28],study.groups(index,1))
        self.assertNotEqual(study.groups(0),study.groups(1))

    def test_calls_are_fixed_only_by_length_with_all_original_cases(self):
        rows=[dict(Name=str(i),Input=[1]*([0,1,16,257,100000][i%5]),Arguments=[0]*9,Expected=0,Calls=1) for i in range(28)]
        with patch.object(study,'read',return_value=rows):actual=study.timing_cases(Path('unused'))
        self.assertEqual(28,len(actual))
        for a,b in zip(actual,rows):
            self.assertEqual({k:v for k,v in a.items() if k!='Calls'},{k:v for k,v in b.items() if k!='Calls'})
            self.assertEqual(0,a['Calls']%32);self.assertLessEqual(a['Calls'],4194304)
            self.assertEqual(4194304 if not b['Input'] else min(4194304,max(32,((8388608+len(b['Input'])-1)//len(b['Input'])+31)//32*32)),a['Calls'])

    def report(self,duplicate=1,after=1,rust=1,minimum=5):
        values=[1,duplicate,after,rust]
        return study.analyze([{(c,s,k):100*values[k] for c in range(28) for s in range(12) for k in range(4)} for _ in range(7)],minimum)

    def test_identical_control_and_logical_service_gate(self):
        self.assertTrue(self.report()['qualified']);self.assertFalse(self.report(duplicate=1.04)['qualified'])
        self.assertFalse(self.report(duplicate=.96)['qualified']);self.assertFalse(self.report(minimum=4.99)['qualified'])

    def test_all_legacy_csv_rust_and_parent_guards_remain(self):
        r=self.report(after=1.04);self.assertEqual(31,len([v for v in r['protection_failures'] if v['comparison']=='after/before']))
        r=self.report(after=1.11);self.assertEqual(31,len([v for v in r['protection_failures'] if v['comparison']=='after/rust']))
        self.assertEqual([],self.report(after=.9)['protection_failures'])

    def test_exact_bootstrap_uses_seven_processes(self):
        row=study.bounds([math.log(.9)]*7)
        for name in ['Ratio','Lower','Upper']:self.assertAlmostEqual(.9,row[name])
        with self.assertRaises(ValueError):study.bounds([0]*6)

    def test_inventory_detects_extra_file_and_only_excludes_own_manifest(self):
        with tempfile.TemporaryDirectory() as temporary:
            folder=Path(temporary);(folder/'manifest.json').write_text('{}');(folder/'nested').mkdir();(folder/'nested/manifest.json').write_text('{}')
            self.assertEqual({'nested/manifest.json'},set(study.inventory(folder)))
            (folder/'unexpected').write_text('x');self.assertEqual({'nested/manifest.json','unexpected'},set(study.inventory(folder)))

if __name__=='__main__':unittest.main()
