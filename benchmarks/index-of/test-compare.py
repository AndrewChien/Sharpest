"""Single search oracle, statistical scale, and rejection of misleading native records."""
import copy
import importlib.util
import math
from pathlib import Path
import unittest

spec=importlib.util.spec_from_file_location('single_compare',Path(__file__).with_name('compare.py'))
study=importlib.util.module_from_spec(spec);spec.loader.exec_module(study)

class SearchComparisonTests(unittest.TestCase):
    def records(self):
        folder=Path('frozen-study');rows=[]
        for width in [2,1]:
            for length in study.LENGTHS:
                for shape in study.SHAPES:
                    w,n,s,expected,calls=study.case(width,length,shape)
                    rows.append(dict(width=w,length=n,shape=s,expected=expected,calls=calls,samples_ns=[[100,200,50] for _ in range(12)]))
        worker=dict(pid=123,process=0,protocol='index-of-v1',clr_absent=True,load_order=[0,1,2],rows=rows)
        launch=dict(command=study.invocation(folder,0),exit_code=0,pid=123)
        return worker,launch,folder

    def test_first_match_oracle_including_empty_and_duplicate_hits(self):
        self.assertEqual(-1,study.case(2,0,'both')[3])
        self.assertEqual(-1,study.case(1,33,'miss')[3])
        self.assertEqual(0,study.case(2,33,'both')[3])
        self.assertEqual(16,study.case(2,33,'middle')[3])
        self.assertEqual(32,study.case(1,33,'last')[3])

    def test_exact_bootstrap_mass_and_constant_ratio(self):
        weights=study.weights();self.assertEqual(1716,len(weights));self.assertEqual(7**7,sum(w for _,w in weights))
        for value in [0.5,1,2]:
            for bound in study.bounds([math.log(value)]*7).values():self.assertAlmostEqual(value,bound)

    def test_candidate_over_control_direction_is_preserved(self):
        worker,launch,folder=self.records();logs,outputs,shortest=study.process_logs(worker,0,launch,folder)
        self.assertAlmostEqual(0.5,math.exp(logs[0][0]));self.assertAlmostEqual(2,math.exp(logs[1][0]))
        self.assertGreater(outputs,0);self.assertEqual(50,shortest)

    def test_wrong_result_order_or_missing_case_is_rejected(self):
        for damage in ['result','order','missing']:
            with self.subTest(damage=damage):
                worker,launch,folder=self.records()
                if damage=='result':worker['rows'][7]['expected']+=1
                elif damage=='order':worker['rows'].reverse()
                else:worker['rows'].pop()
                with self.assertRaises(ValueError):study.process_logs(worker,0,launch,folder)

    def test_bad_samples_or_process_receipts_are_rejected(self):
        worker,launch,folder=self.records()
        for damage in ['zero','bool','columns','sample','pid','protocol','clr','invocation','load']:
            with self.subTest(damage=damage):
                w=copy.deepcopy(worker);receipt=copy.deepcopy(launch)
                if damage=='zero':w['rows'][-1]['samples_ns'][-1][-1]=0
                elif damage=='bool':w['rows'][-1]['samples_ns'][-1][-1]=True
                elif damage=='columns':w['rows'][-1]['samples_ns'][-1].pop()
                elif damage=='sample':w['rows'][-1]['samples_ns'].pop()
                elif damage=='pid':receipt['pid']+=1
                elif damage=='protocol':w['protocol']='index-of-any-v4'
                elif damage=='clr':w['clr_absent']=False
                elif damage=='invocation':receipt['command'][-1]='other.dll'
                else:w['load_order']=[0,2,1]
                with self.assertRaises(ValueError):study.process_logs(w,0,receipt,folder)

if __name__=='__main__':unittest.main()
