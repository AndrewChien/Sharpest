import unittest
from unittest.mock import patch
from pathlib import Path
import tempfile
import interleaved as measure

class InterleavedTests(unittest.TestCase):
    def test_exact_complete_slices_and_mirrored_roles(self):
        for process in range(7):
            for case in range(32):
                for sample in [0,5,11]:
                    rows=measure.chunks(process,case,sample);count=measure.BASE.cases()[case]['Calls']//32
                    self.assertEqual(96,len(rows))
                    for pair in range(16):self.assertEqual([r[0] for r in rows[pair*6:pair*6+3]][::-1],[r[0] for r in rows[pair*6+3:pair*6+6]])
                    for side in range(3):self.assertEqual([(i*count,count) for i in range(32)],[(offset,n) for s,offset,n,_ in rows if s==side])

    def test_physical_buffers_and_orders_balanced_across_samples(self):
        for side in range(3):
            slots=[next(slot for role,_,_,slot in measure.chunks(4,17,s) if role==side) for s in range(12)]
            self.assertEqual([4,4,4],[slots.count(slot) for slot in range(3)])
        orders=[tuple(r[0] for r in measure.chunks(4,17,s)[pair*6:pair*6+3]) for s in range(12) for pair in range(16)]
        self.assertEqual({32},{orders.count(tuple(order)) for order in measure.BASE.ORDERS})

    def test_all_case_sample_groups_once(self):
        for index in range(7):
            self.assertEqual({(case,s) for case in range(32) for s in range(12)},set(measure.groups(index)))
            self.assertEqual(384,len(measure.groups(index)))
            self.assertEqual(32,len(measure.groups(index,1)))

    def test_fixed_equivalence_limits_not_relaxed(self):
        for after,want in [(100,0),(104,35),(96,35)]:
            times=[{(case,s,side):(after if side==1 else 100) for case in range(32) for s in range(12) for side in range(3)} for _ in range(7)]
            report=measure.analyze(times,5,'qualification')
            self.assertEqual(want,len(report['qualification_failures']))
        report=measure.analyze(times,4.99,'qualification');self.assertEqual('minimum_logical_service_ms',report['qualification_failures'][-1]['name'])

    def test_smoke_or_failed_qualification_cannot_create_candidate(self):
        for report in [dict(kind='smoke',qualification_batch=False,qualification_failures=[]),dict(kind='qualification',qualification_batch=True,qualification_failures=[dict(name='failed')])]:
            with tempfile.TemporaryDirectory() as temporary,patch.object(measure,'verify',return_value=report):
                output=Path(temporary)/'must-not-exist'
                with self.assertRaisesRegex(ValueError,'Passing independent qualification'):measure.candidate(Path(temporary),Path(temporary)/'missing.dll',output)
                self.assertFalse(output.exists())

if __name__=='__main__':unittest.main()
