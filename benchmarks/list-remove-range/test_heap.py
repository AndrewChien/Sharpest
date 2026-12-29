import copy
import unittest
import heap

class HeapTests(unittest.TestCase):
    def test_domain_includes_timing_shapes_and_clamp_edges(self):
        rows=heap.domain()
        self.assertEqual(832,len(rows));self.assertEqual(len(rows),len(set(rows)))
        normalized={(heap.probe.width(n),heap.probe.bounded(i,heap.probe.width(n)),
            heap.probe.bounded(c,heap.probe.width(n)-heap.probe.bounded(i,heap.probe.width(n)))) for n,i,c,_,_ in rows}
        for shape in [(0,0,0),(1,1,0),(1,0,1),(16,0,8),(16,4,8),(16,8,8),(256,64,128),(256,0,256)]:
            self.assertIn(shape,normalized)
        for column in range(3):
            self.assertIn(-2**31,{r[column] for r in rows});self.assertIn(2**31-1,{r[column] for r in rows})

    def test_histograms_preserve_container_and_owned_flags(self):
        self.assertEqual({'96/0':1,'4/8':12},heap.histogram(12,'owned',True))
        self.assertEqual({'96/0':1,'4/0':12},heap.histogram(12,'owned_repeated',False))
        self.assertEqual({'4/0':1},heap.histogram(1,'scalar',True))
        self.assertEqual({'2048/0':1,'4/8':256},heap.histogram(2**31-1,'owned',True))
        self.assertEqual({},heap.histogram(-1,'owned',False))

    def test_whole_task_requests_do_not_claim_deletion_phase(self):
        for name in heap.probe.NAMES:
            full=heap.probe.rust_resources(12,0,12,name)
            empty=heap.probe.rust_resources(12,12,0,name)
            self.assertEqual(full[-1],empty[-1])
            if name.startswith('owned'):self.assertNotEqual(full[1],empty[1])

    def test_each_real_counter_damage_is_rejected(self):
        row=dict(Output=123,Allocations=13,Frees=13,Reallocations=0,TotalRequestedBytes=144,
            TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=144,PeakLiveHeapBytes=144,
            PeakLiveBlocks=13,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={'96/0':1,'4/8':12})
        def check(value):heap.check_heap(value,123,[13,0,13,144,0,0,144],{'96/0':1,'4/8':12},13)
        check(row)
        for key in row:
            damaged=copy.deepcopy(row)
            damaged[key]={'96/0':1,'4/0':12} if key=='AllocationHistogram' else (143 if key=='PeakLiveHeapBytes' else row[key]+1)
            with self.subTest(key=key),self.assertRaises(ValueError):check(damaged)

    def test_resize_positive_control_counts_resize_separately(self):
        row=dict(Output=0,Allocations=1,Frees=1,Reallocations=1,TotalRequestedBytes=17,
            TotalResizeRequestedBytes=33,PeakLiveRequestedBytes=33,PeakLiveHeapBytes=33,
            PeakLiveBlocks=1,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={'17/0':1})
        heap.check_heap(row,0,[1,1,1,17,33,0,33],{'17/0':1},1)
        for key in ['Reallocations','TotalResizeRequestedBytes','PeakLiveRequestedBytes']:
            damaged=copy.deepcopy(row);damaged[key]=0
            with self.subTest(key=key),self.assertRaises(ValueError):heap.check_heap(damaged,0,[1,1,1,17,33,0,33],{'17/0':1},1)

    def test_replay_omits_only_checked_relocations(self):
        self.assertEqual({'Rows':[1],'Runtime':'10.0.10'},heap.stable(dict(Path='old',Base=123,Exports=[456],Rows=[1],Runtime='10.0.10')))

if __name__=='__main__':unittest.main()
