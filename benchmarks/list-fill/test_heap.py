import copy
import unittest
import heap

class HeapTests(unittest.TestCase):
    def test_histograms_distinguish_zero_initialized_owned_allocations(self):
        self.assertEqual({'96/0':4,'4/8':48},heap.histogram(12,4,'owned',True))
        self.assertEqual({'96/0':4,'4/0':48},heap.histogram(12,4,'owned_control',False))
        self.assertEqual({'48/0':4},heap.histogram(12,4,'scalar',True))
        self.assertEqual({},heap.histogram(0,4,'owned',True))
        self.assertEqual({},heap.histogram(12,0,'owned',False))

    def test_real_counter_contract_rejects_each_damage(self):
        row=dict(Output=123,Allocations=52,Frees=52,Reallocations=0,TotalRequestedBytes=576,
            TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=144,PeakLiveHeapBytes=144,
            PeakLiveBlocks=13,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={'96/0':4,'4/8':48})
        def check(value):heap.check_heap(value,123,[52,0,52,576,0,0,144],{'96/0':4,'4/8':48},13)
        check(row)
        for key in row:
            damaged=copy.deepcopy(row)
            damaged[key]={'96/0':4,'4/0':48} if key=='AllocationHistogram' else (143 if key=='PeakLiveHeapBytes' else row[key]+1)
            with self.subTest(key=key),self.assertRaises(ValueError):check(damaged)

    def test_replay_omits_only_independently_checked_relocations(self):
        self.assertEqual({'Rows':[1],'Runtime':'10.0.10'},heap.stable(dict(Path='old',Base=123,Exports=[456],Rows=[1],Runtime='10.0.10')))

if __name__=='__main__':unittest.main()
