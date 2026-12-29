import unittest
import probe


class ProbeTests(unittest.TestCase):
    def test_bounds(self):
        self.assertEqual([0,0,1,256,256],[probe.width(n) for n in [-2**31,-1,1,256,2**31-1]])
        self.assertEqual([0,0,1,12,12],[probe.bounded(n,12) for n in [-2**31,-1,1,12,2**31-1]])

    def test_middle_order(self):
        # Existing [1,18,35], inserted value 52^32768, then length and all items.
        result=1*31+4
        for value in [1,52^32768,18,35]:result=probe.i32(result*31+value)
        self.assertEqual(result,probe.expected(3,1,1))

    def test_empty_still_inserts(self):
        self.assertEqual(probe.i32(31+(32768)),probe.expected(0,0,0))

    def test_prefix_and_suffix_differ(self):
        self.assertNotEqual(probe.expected(12,0,7),probe.expected(12,12,7))
        self.assertEqual(probe.expected(12,12,7),probe.expected(12,2**31-1,7))

    def test_reserved_scalar(self):
        self.assertEqual([[1,0,0,52,0,52,52],[1,0,0,52,0,52,52],[1,0,1,52,0,0,52]],probe.rust_resources(12,7,'scalar'))

    def test_reserved_owned(self):
        self.assertEqual([[13,0,0,152,0,152,152],[14,0,0,156,0,156,156],[14,0,14,156,0,0,156]],probe.rust_resources(12,7,'owned'))

    def test_full_growth(self):
        self.assertEqual([[13,0,0,144,0,144,144],[14,1,0,148,192,244,244],[14,1,14,148,192,0,244]],probe.rust_resources(12,7,'owned_grow'))

    def test_empty_growth_and_small_rust_minimum(self):
        self.assertEqual([[0]*7,[2,0,0,36,0,36,36],[2,0,2,36,0,0,36]],probe.rust_resources(0,0,'owned_grow'))
        self.assertEqual(16,probe.rust_resources(1,0,'scalar_grow')[1][4])


if __name__=='__main__':unittest.main()
