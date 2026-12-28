import unittest
import probe

class ProbeTests(unittest.TestCase):
    def test_count_boundaries(self):
        self.assertEqual([0,0,1,4096,4096],[probe.size(n) for n in [-2**31,-1,1,4096,2**31-1]])
    def test_empty_preserves_complete_signed_seed(self):
        for seed in [-2**31,-1,0,2**31-1]:self.assertEqual(seed,probe.expected(0,-1,seed))
    def test_nonempty_full_width_result(self):
        self.assertEqual(-2147476680,probe.expected(1,1,-2**31+7))
    def test_rust_reserved_batch_requests(self):
        self.assertEqual([1,1,1,4,68,0,68],probe.rust_resources(1,16,True))
    def test_rust_natural_growth_requests(self):
        self.assertEqual([1,4,1,4,240,0,128],probe.rust_resources(1,16,False))
    def test_reserve_does_not_shrink_or_construct_spare_elements(self):
        self.assertEqual([1,0,1,4,0,0,4],probe.rust_resources(0,0,True))
        self.assertEqual([1,0,1,4,0,0,4],probe.rust_resources(1,0,True))

if __name__=='__main__':unittest.main()
