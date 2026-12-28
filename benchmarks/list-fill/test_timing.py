import unittest
import timing

class TimingTests(unittest.TestCase):
    def test_complete_domain_and_groups(self):
        cases=timing.cases()
        self.assertEqual(32,len(cases));self.assertEqual(32,len({c['Name'] for c in cases}))
        self.assertEqual(12,sum(c['Group']=='target' for c in cases))
        self.assertEqual({0,1,16,256},{c['First'] for c in cases})
    def test_role_balance_in_each_case(self):
        for process in range(7):
            sequence=timing.sequence(process)
            self.assertEqual(32*12*3,len(sequence))
            for case in range(32):
                orders=[tuple(side for c,s,side in sequence if c==case and s==sample) for sample in range(12)]
                self.assertEqual({tuple(order):2 for order in timing.ORDERS},{order:orders.count(order) for order in orders})
    def test_equal_observations_have_exact_unit_interval(self):
        result=timing.bounds([0.0]*7)
        self.assertEqual((1,1,1),(result['ratio'],result['lower'],result['upper']))
    def test_full_binary_inputs(self):
        self.assertEqual(4+32*24,len(timing.bundle()))
        self.assertTrue(all(1<=c['Calls']<=4194304 for c in timing.cases()))

if __name__=='__main__':unittest.main()
