"""Independent oracle, balancing, statistics, and rejection checks for search calibration."""
import copy
import itertools
import math
import unittest
from collections import Counter
from unittest.mock import patch

import calibrate as study


class CalibrationTests(unittest.TestCase):
    def test_all_existing_shapes_remain_including_equal_and_zero_length(self):
        self.assertEqual(len(study.cases()),180)
        self.assertEqual(Counter(c['shape'] for c in study.cases()),dict.fromkeys(study.BUILD.SHAPES,30))
        for c in study.cases():
            source=[0x8181 if c['width']==2 else 0x81]*c['length']
            if c['length'] and c['shape']!='miss':
                index=0 if c['shape']=='first' else c['length']//2 if c['shape']=='middle' else c['length']-1
                source[index]=c['second']
                if c['shape']=='both':source[0]=c['first']
            expected=next((i for i,v in enumerate(source) if v in [c['first'],c['second']]),-1)
            self.assertEqual(expected,c['expected'])
            scanned=c['length'] if expected<0 else expected+1
            self.assertEqual(c['calls'],min(2097152,max(256,67108864//max(scanned,1))))
            self.assertLessEqual(c['calls']*4,8*1024*1024)

    def test_every_process_and_case_has_exact_mirrors_positions_and_adjacencies(self):
        expected=set(itertools.product(range(180),range(12),range(3)))
        for index in range(7):
            rows=list(study.sequence(index));self.assertEqual(len(rows),6480);self.assertEqual(set(rows),expected)
            for case in range(180):
                orders=[tuple(row[2] for row in rows[at:at+3]) for at in range(0,len(rows),3) if rows[at][0]==case]
                self.assertEqual(Counter(orders),dict.fromkeys(itertools.permutations(range(3)),2))
                self.assertEqual(Counter((role,position) for order in orders for position,role in enumerate(order)),dict.fromkeys(itertools.product(range(3),repeat=2),4))
                self.assertEqual(Counter((a,b) for order in orders for a,b in zip(order,order[1:])),{(a,b):4 for a in range(3) for b in range(3) if a!=b})
                for at in range(0,12,2):self.assertEqual(orders[at],orders[at+1][::-1])
        with self.assertRaises(ValueError):list(study.sequence(7))

    def test_bootstrap_weight_and_ratio_scale(self):
        weights=study.weights();self.assertEqual(len(weights),1716);self.assertEqual(sum(w for _,w in weights),7**7)
        for ratio in [.5,1,2]:
            result=study.bounds([math.log(ratio)]*7)
            for name in ['ratio','lower','upper']:self.assertAlmostEqual(result[name],ratio)
        with self.assertRaises(ValueError):study.bounds([0]*6+[float('nan')])

    def fixture(self):
        c=study.cases()[7];expected=(7,0,1)
        row=dict(case=7,sample=0,side=1,calls=c['calls'],start=10,end=2010,thread_cpu=1,process_cpu=2,first_cpu=2,last_cpu=2,source_intact=True,returns=[[c['expected'],c['calls']]])
        return c,expected,row

    def test_full_returns_counts_source_timestamps_and_schedule_are_required(self):
        c,expected,row=self.fixture();seconds,short=study.parse_window(row,expected,c,0,1000000,1,False)
        self.assertEqual(seconds,.002);self.assertIsNone(short)
        for damage in ['value','missing','sentinel','bool-return','call-count','duplicate-run','source','clock','migrate','sample','bool-clock']:
            bad=copy.deepcopy(row)
            if damage=='value':bad['returns'][0][0]+=1
            elif damage=='missing':bad['returns'][0][1]-=1
            elif damage=='sentinel':bad['returns'][0][0]=-2**31
            elif damage=='bool-return':bad['returns'][0][1]=True
            elif damage=='call-count':bad['calls']+=1
            elif damage=='duplicate-run':bad['returns'].append(bad['returns'][0])
            elif damage=='source':bad['source_intact']=False
            elif damage=='clock':bad['end']=bad['start']
            elif damage=='migrate':bad['last_cpu']=3
            elif damage=='sample':bad['sample']=1
            else:bad['start']=True
            with self.subTest(damage=damage):
                with self.assertRaises(ValueError):study.parse_window(bad,expected,c,0,1000000,1,False)

    def test_short_windows_fail_qualification_instead_of_disappearing(self):
        c,expected,row=self.fixture();row['end']=row['start']+100
        _,short=study.parse_window(row,expected,c,0,1000000,1,False);self.assertIsNotNone(short)
        _,short=study.parse_window(dict(row,calls=128,returns=[[c['expected'],128]]),expected,c,0,1000000,1,True);self.assertIsNone(short)
        family=dict(cases=[dict(lower=.99,upper=1.01)],aggregates={})
        self.assertTrue(study.qualification(family,[])['qualified'])
        self.assertFalse(study.qualification(family,[dict(ms=.1)])['qualified'])

    def test_bias_and_wide_intervals_both_block_qualification(self):
        for lower,upper in [(1.04,1.05),(.95,.96),(.98,1.02)]:
            report=study.qualification(dict(cases=[dict(lower=lower,upper=upper)],aggregates={}),[])
            self.assertFalse(report['qualified']);self.assertTrue(report['failures'])

    def test_rust_ratio_direction_and_mirrored_pair_statistic(self):
        times={(c,s,k):[2.,4.,1.][k] for c in range(180) for s in range(12) for k in range(3)}
        def fast_bounds(logs):return dict(ratio=math.exp(sum(logs)/len(logs)),process_logs=logs)
        with patch.object(study,'bounds',side_effect=fast_bounds):families=study.summarize([dict(times=times)]*7)
        self.assertEqual(families['b/a']['cases'][0]['ratio'],2)
        self.assertEqual(families['a/rust']['aggregates']['all180']['ratio'],2)


if __name__=='__main__':unittest.main()
