import unittest
import probe

class ProbeTests(unittest.TestCase):
    def test_limits(self):
        self.assertEqual([0,0,1,256,256],[probe.width(n) for n in [-2**31,-1,1,256,2**31-1]])
        self.assertEqual([0,0,1,12,12],[probe.steps(n,12) for n in [-2**31,-1,1,12,2**31-1]])
    def test_empty_keeps_full_seed(self):
        for seed in [-2**31,-1,0,2**31-1]:self.assertEqual(seed,probe.expected(0,7,seed))
    def test_explicit_removal_sequence(self):
        # Seed 1 gives [1,18,35]; remove index 1, then index 0; survivor 35.
        value=1
        for item in [18,2,1,1,35]:value=probe.i32(value*31+item)
        self.assertEqual(value,probe.expected(3,2,1))
    def test_scalar_requests(self):
        self.assertEqual([1,0,1,48,0,0,48],probe.rust_resources(12,12,'scalar'))
        self.assertEqual(probe.rust_resources(12,0,'scalar'),probe.rust_resources(12,12,'scalar'))
    def test_owned_requests(self):
        self.assertEqual([13,0,13,144,0,0,144],probe.rust_resources(12,12,'owned'))
        self.assertEqual(probe.rust_resources(12,0,'owned'),probe.rust_resources(12,12,'owned'))
    def test_zero_capacity(self):
        for name in ['scalar','owned']:self.assertEqual([0]*7,probe.rust_resources(0,7,name))

if __name__=='__main__':unittest.main()
