import copy
import unittest
import heap

class HeapTests(unittest.TestCase):
    def test_domain_covers_timing_and_growth_edges(self):
        rows=heap.domain();self.assertEqual(720,len(rows));self.assertEqual(len(rows),len(set(rows)))
        normalized={(heap.probe.width(n),heap.probe.bounded(i,heap.probe.width(n))) for n,i,_,_ in rows}
        for shape in [(0,0),(1,1),(16,0),(16,8),(16,16),(256,0),(256,128),(256,256)]:self.assertIn(shape,normalized)
        for column in [0,1]:
            self.assertIn(-2**31,{r[column] for r in rows});self.assertIn(2**31-1,{r[column] for r in rows})

    def test_one_element_growth_preserves_language_capacity_difference(self):
        self.assertEqual([1,1,1,4,8,0,8],heap.requests(1,'scalar_grow',True))
        self.assertEqual([1,1,1,4,16,0,16],heap.requests(1,'scalar_grow',False))
        self.assertEqual([3,1,3,16,16,0,24],heap.requests(1,'owned_grow',True))
        self.assertEqual([3,1,3,16,32,0,40],heap.requests(1,'owned_grow',False))
        for n in [0,2,3,12,16,256]:
            for name in heap.probe.NAMES:self.assertEqual(heap.requests(n,name,True),heap.requests(n,name,False))

    def test_empty_insert_still_allocates_and_owns_new_item(self):
        self.assertEqual([1,0,1,4,0,0,4],heap.requests(0,'scalar',True))
        self.assertEqual([1,0,1,16,0,0,16],heap.requests(0,'scalar_grow',True))
        self.assertEqual([2,0,2,12,0,0,12],heap.requests(0,'owned',True))
        self.assertEqual([2,0,2,36,0,0,36],heap.requests(0,'owned_grow',True))

    def test_histograms_count_container_and_new_owned_leaf(self):
        self.assertEqual({'104/0':1,'4/8':13},heap.histogram(12,'owned',True))
        self.assertEqual({'96/0':1,'4/0':13},heap.histogram(12,'owned_grow',False))
        self.assertEqual({'8/0':1,'4/0':2},heap.histogram(1,'owned_grow',False))
        self.assertEqual({'8/0':1,'4/0':1},heap.histogram(0,'owned',False))

    def test_all_numeric_and_histogram_damage_is_rejected(self):
        row=dict(Output=123,Allocations=3,Frees=3,Reallocations=1,TotalRequestedBytes=16,TotalResizeRequestedBytes=16,
            PeakLiveRequestedBytes=24,PeakLiveHeapBytes=24,PeakLiveBlocks=3,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={'8/0':1,'4/8':2})
        def check(value):heap.check_heap(value,123,[3,1,3,16,16,0,24],{'8/0':1,'4/8':2},3)
        check(row)
        for key in row:
            value=copy.deepcopy(row);value[key]={'8/0':1,'4/0':2} if key=='AllocationHistogram' else (23 if key=='PeakLiveHeapBytes' else value[key]+1)
            with self.subTest(key=key),self.assertRaises(ValueError):check(value)
        for key in [k for k in row if k!='AllocationHistogram']:
            value=copy.deepcopy(row);value[key]=True
            with self.subTest(type_key=key),self.assertRaises(ValueError):check(value)
        value=copy.deepcopy(row);value['AllocationHistogram']['8/0']=True
        with self.assertRaises(ValueError):check(value)

    def test_positive_resize_control_cannot_disappear(self):
        row=dict(Output=0,Allocations=1,Frees=1,Reallocations=1,TotalRequestedBytes=17,TotalResizeRequestedBytes=33,
            PeakLiveRequestedBytes=33,PeakLiveHeapBytes=33,PeakLiveBlocks=1,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={'17/0':1})
        heap.check_heap(row,0,[1,1,1,17,33,0,33],{'17/0':1},1)
        for key in ['Reallocations','TotalResizeRequestedBytes','PeakLiveRequestedBytes']:
            value=copy.deepcopy(row);value[key]=0
            with self.subTest(key=key),self.assertRaises(ValueError):heap.check_heap(value,0,[1,1,1,17,33,0,33],{'17/0':1},1)

    def test_replay_omits_only_verified_relocations(self):
        self.assertEqual({'Rows':[1],'Runtime':'10.0.10'},heap.stable(dict(Path='old',Base=123,Exports=[456],Rows=[1],Runtime='10.0.10')))

if __name__=='__main__':unittest.main()
