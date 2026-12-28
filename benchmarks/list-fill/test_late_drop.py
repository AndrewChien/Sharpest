import math,tempfile,unittest
from pathlib import Path
from unittest.mock import patch
import late_drop as measure

def report(kind,empty=1,nonempty=1):
    times=[{(case,sample,side):100*(empty if c['First']==0 else nonempty) if side==1 else 100
        for case,c in enumerate(measure.chunks.BASE.cases()) for sample in range(12) for side in range(3)} for _ in range(7)]
    return dict(kind=kind,qualification_batch=kind=='qualification',**measure.chunks.analyze(times,5,kind))

class LateDropTests(unittest.TestCase):
    def test_exact_empty_aggregate_preserves_all_inherited_gates(self):
        value=measure.summarize(report('qualification'))
        self.assertTrue(value['eligible']);self.assertEqual(1,value['empty']['after/before']['ratio'])
        self.assertEqual([],value['qualification_failures'])
        self.assertFalse(measure.summarize(report('qualification',empty=1.04))['eligible'])

    def test_improvement_required_in_both_empty_and_original_nonempty_targets(self):
        self.assertEqual([],measure.summarize(report('candidate',empty=.9,nonempty=.99))['acceptance_failures'])
        value=measure.summarize(report('candidate',empty=1,nonempty=.9))
        self.assertTrue(any(f['name']=='empty' for f in value['acceptance_failures']))
        value=measure.summarize(report('candidate',empty=.9,nonempty=1.04))
        self.assertTrue(any(f['name']=='target' for f in value['acceptance_failures']))
        self.assertTrue(any(f['name'].startswith('owned=') for f in value['acceptance_failures']))

    def test_empty_uses_all_four_exports_and_both_seeds(self):
        inner=report('qualification');selected=[]
        for row,c in zip(inner['families']['after/before']['cases'],measure.chunks.BASE.cases()):
            if c['First']==0:
                row['process_logs']=[math.log(1+(len(selected)+1)/100)]*7;selected.append(c)
        actual=measure.summarize(inner)['empty']['after/before']['ratio']
        expected=math.prod(1+i/100 for i in range(1,9))**(1/8)
        self.assertAlmostEqual(expected,actual)
        self.assertEqual({0,1,2,3},{c['Export'] for c in selected})
        self.assertEqual({7,-2147483648},{c['Flag'] for c in selected})

    def test_smoke_and_failure_refuse_before_output_creation(self):
        for value in [dict(kind='smoke',eligible=False),dict(kind='qualification',eligible=False)]:
            with tempfile.TemporaryDirectory() as temporary,patch.object(measure,'verify',return_value=value):
                output=Path(temporary)/'must-not-exist'
                with self.assertRaisesRegex(ValueError,'Passing independent late-drop'):
                    measure.candidate(Path(temporary),Path(temporary)/'missing.dll',output)
                self.assertFalse(output.exists())

if __name__=='__main__':unittest.main()
