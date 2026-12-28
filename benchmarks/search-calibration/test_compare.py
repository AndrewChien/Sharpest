"""Four-role balancing, acceptance, and full-return rejection models."""
import copy
import itertools
import math
import unittest
from collections import Counter
from unittest.mock import patch
import compare as study

class PairedTests(unittest.TestCase):
    def test_all_seven_schedules_balance_every_case_position_and_adjacency(self):
        expected=set(itertools.product(range(180),range(8),range(4)))
        for index in range(7):
            rows=list(study.sequence(index));self.assertEqual(len(rows),5760);self.assertEqual(set(rows),expected)
            grouped={c:[] for c in range(180)}
            for at in range(0,len(rows),4):grouped[rows[at][0]].append(tuple(r[2] for r in rows[at:at+4]))
            for orders in grouped.values():
                self.assertEqual(len(set(orders)),4);self.assertEqual(set(Counter(orders).values()),{2})
                self.assertEqual(Counter((s,p) for o in orders for p,s in enumerate(o)),dict.fromkeys(itertools.product(range(4),repeat=2),2))
                self.assertEqual(Counter((a,b) for o in orders for a,b in zip(o,o[1:])),{(a,b):2 for a in range(4) for b in range(4) if a!=b})
                for at in range(0,8,2):self.assertEqual(orders[at],orders[at+1][::-1])
        with self.assertRaises(ValueError):list(study.sequence(7))

    def test_fourth_role_short_windows_remain_rust_and_fail_qualification(self):
        c=study.C.cases()[0];row=dict(case=0,sample=0,side=3,calls=c['calls'],start=10,end=110,thread_cpu=1,process_cpu=1,first_cpu=2,last_cpu=2,source_intact=True,returns=[[-1,c['calls']]])
        _,short=study.parse_window(row,(0,0,3),0,1000000,1,False);self.assertEqual(short['side'],'rust')
        for damage in ['order','value','count','source','clock','bool']:
            bad=copy.deepcopy(row)
            if damage=='order':bad['side']=2
            elif damage=='value':bad['returns'][0][0]=0
            elif damage=='count':bad['returns'][0][1]-=1
            elif damage=='source':bad['source_intact']=False
            elif damage=='clock':bad['end']=bad['start']
            else:bad['side']=True
            with self.subTest(damage=damage):
                with self.assertRaises(ValueError):study.parse_window(bad,(0,0,3),0,1000000,1,False)

    def test_bootstrap_bounds_keep_constant_scale_and_complete_weight(self):
        self.assertEqual(sum(w for _,w in study.C.weights()),7**7)
        for ratio in [.5,1,2]:
            result=study.bounds([math.log(ratio)]*7)
            for key in ['ratio','lower','upper']:self.assertAlmostEqual(result[key],ratio)
        with self.assertRaises(ValueError):study.bounds([0]*6+[float('nan')])

    def test_aa_failure_never_adopts_an_otherwise_fast_candidate(self):
        families={n:dict(cases=[dict(width=1,length=1,shape='miss',lower=.99,upper=1.01)],aggregates={'all180':dict(lower=.99,upper=1.01)}) for n in ['b/a','after/a','after/rust']}
        self.assertTrue(study.decision(families,[])['local_timing_conditions_met'])
        for damage in ['wide','bias','short','parent','rust']:
            value=copy.deepcopy(families);short=[]
            if damage=='wide':value['b/a']['cases'][0].update(lower=.98,upper=1.02)
            elif damage=='bias':value['b/a']['cases'][0].update(lower=1.04,upper=1.05)
            elif damage=='short':short=[dict(ms=.1)]
            elif damage=='parent':value['after/a']['cases'][0]['upper']=1.04
            else:value['after/rust']['aggregates']['all180']['upper']=1.11
            with self.subTest(damage=damage):self.assertFalse(study.decision(value,short)['local_timing_conditions_met'])

    def test_all_three_ratio_directions_and_four_mirror_statistic(self):
        times={(c,s,k):[2.,4.,1.,.5][k] for c in range(180) for s in range(8) for k in range(4)}
        with patch.object(study,'bounds',side_effect=lambda logs:dict(ratio=math.exp(sum(logs)/7),process_logs=logs)):
            families=study.summarize([dict(times=times)]*7)
        for name,expected in [('b/a',2),('after/a',.5),('after/rust',2)]:self.assertEqual(families[name]['aggregates']['all180']['ratio'],expected)

if __name__=='__main__':unittest.main()
