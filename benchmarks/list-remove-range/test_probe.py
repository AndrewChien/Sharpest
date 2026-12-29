import unittest
import probe

class ProbeTests(unittest.TestCase):
    def test_bounds(self):
        self.assertEqual([0,0,1,256,256],[probe.width(n) for n in [-2**31,-1,1,256,2**31-1]])
        self.assertEqual([0,0,1,12,12],[probe.bounded(n,12) for n in [-2**31,-1,1,12,2**31-1]])
    def test_explicit_middle_removal(self):
        # [1,18,35], consume 18, remove it, consume length 2 then survivors 1,35.
        value=1
        for item in [18,2,1,35]:value=probe.i32(value*31+item)
        self.assertEqual(value,probe.expected(3,1,1,1))
    def test_empty_still_consumes_length(self):
        for seed in [-2**31,-1,0,2**31-1]:self.assertEqual(probe.i32(seed*31),probe.expected(0,7,9,seed))
    def test_all_removal_keeps_order(self):
        value=1
        for item in [1,18,35,0]:value=probe.i32(value*31+item)
        self.assertEqual(value,probe.expected(3,0,3,1))
    def test_copy_deletion_keeps_storage_live(self):
        self.assertEqual([[1,0,0,48,0,48,48],[1,0,0,48,0,48,48],[1,0,1,48,0,0,48]],probe.rust_resources(12,2,7,'scalar'))
    def test_owned_deletion_releases_only_removed_payload(self):
        expected=[[13,0,0,144,0,144,144],[13,0,7,144,0,116,144],[13,0,13,144,0,0,144]]
        self.assertEqual(expected,probe.rust_resources(12,2,7,'owned'))
        self.assertEqual(expected,probe.rust_resources(12,2,7,'owned_repeated'))
    def test_zero_storage_and_end_range(self):
        self.assertEqual([[0]*7]*3,probe.rust_resources(0,7,9,'owned'))
        self.assertEqual(probe.rust_resources(12,12,12,'owned'),probe.rust_resources(12,0,0,'owned'))

if __name__=='__main__':unittest.main()
