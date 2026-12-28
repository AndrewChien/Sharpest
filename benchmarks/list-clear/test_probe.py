import unittest
import probe

class ProbeTests(unittest.TestCase):
    def test_limits(self):
        self.assertEqual([0,0,1,256,256],[probe.width(n) for n in [-2**31,-1,1,256,2**31-1]])
        self.assertEqual([0,0,1,16,16],[probe.rounds(n) for n in [-2**31,-1,1,16,2**31-1]])
    def test_empty_keeps_full_seed(self):
        for seed in [-2**31,-1,0,2**31-1]:
            self.assertEqual(seed,probe.expected(0,4,seed));self.assertEqual(seed,probe.expected(12,0,seed))
    def test_complete_two_batch_value(self):
        self.assertEqual(6964,probe.expected(1,2,7))
        self.assertEqual(-2147483424,probe.expected(1,1,-2**31+7))
    def test_scalar_reuse(self):
        self.assertEqual([1,0,1,48,0,0,48],probe.rust_resources(12,4,'scalar_reuse'))
        self.assertEqual([4,0,4,192,0,0,48],probe.rust_resources(12,4,'scalar_rebuild'))
    def test_owned_reuse_releases_all_leaves(self):
        self.assertEqual([49,0,49,288,0,0,144],probe.rust_resources(12,4,'owned_reuse'))
        self.assertEqual([52,0,52,576,0,0,144],probe.rust_resources(12,4,'owned_rebuild'))
    def test_zero_round_buffer_boundary(self):
        self.assertEqual([1,0,1,96,0,0,96],probe.rust_resources(12,0,'owned_reuse'))
        self.assertEqual([0]*7,probe.rust_resources(12,0,'owned_rebuild'))
        self.assertEqual([0]*7,probe.rust_resources(0,4,'owned_reuse'))

if __name__=='__main__':unittest.main()
