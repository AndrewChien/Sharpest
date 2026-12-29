import copy
import unittest
import study

class StudyTests(unittest.TestCase):
    def test_success_has_known_wrapped_value_and_complete_guards(self):
        result=study.expected((1,1,0,0))
        self.assertEqual(result[:3],[1,1,559464247])
        self.assertEqual(result[3:],[0x5A5A5A5A]*4+[0x3F123457]+[0x5A5A5A5A]*4+
            [study.i32(0xA5A5A5A5)]*4+[559464247]+[study.i32(0xA5A5A5A5)]*4)

    def test_capacity_failure_retains_all_storage(self):
        result=study.expected((1,0,-7,0));a,b=study.initial(1,0,-7,0)
        self.assertEqual(result,[0,0,-7,*a,*b])

    def test_copyout_order_can_overwrite_first_output(self):
        self.assertEqual(study.expected((1,1,0,1))[:3],[1,559464247,559464247])

    def test_failed_capacity_still_copies_out_over_views(self):
        result=study.expected((1,0,-7,4));a,b=study.initial(1,0,-7,4);a[4]=0;b[4]=-7
        self.assertEqual(result,[0,0,-7,*a,*b])

    def test_empty_aliased_outputs_preserve_remaining_sentinels(self):
        result=study.expected((0,0,-2147483648,4));a,b=study.initial(0,0,-2147483648,4);a[4]=0;b[4]=-2147483648
        self.assertEqual(result,[1,0,-2147483648,*a,*b])

    def test_matrix_has_no_duplicate_or_missing_boundary_roles(self):
        rows=study.matrix();self.assertEqual(len(rows),664);self.assertEqual(len(set(rows)),664)
        for n in [0,1,7,15,16,17,31,32,33,127,128,129,4096,4097]:
            for seed in [-2147483648,-7,0,2147483647]:self.assertIn((n,n,seed,0),rows)

    def test_zero_heap_report_rejects_each_phantom_resource(self):
        row=dict(Output=1,Allocations=0,Frees=0,Reallocations=0,TotalRequestedBytes=0,TotalResizeRequestedBytes=0,
            PeakLiveRequestedBytes=0,PeakLiveBlocks=0,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={},PeakLiveHeapBytes=0)
        study.check_heap(row,1)
        for key in row:
            with self.subTest(key=key):
                bad=copy.deepcopy(row);bad[key]={'4/0':1} if key=='AllocationHistogram' else row[key]+1
                with self.assertRaises(ValueError):study.check_heap(bad,1)

    def test_positive_control_requires_actual_flags_bytes_and_release(self):
        row=dict(Output=0,Allocations=1,Frees=1,Reallocations=0,TotalRequestedBytes=17,TotalResizeRequestedBytes=0,
            PeakLiveRequestedBytes=17,PeakLiveBlocks=1,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram={'17/0':1},PeakLiveHeapBytes=32)
        study.check_heap(row,0,True)
        for changes in [dict(Frees=0),dict(AllocationHistogram={'17/8':1}),dict(PeakLiveHeapBytes=16),dict(TotalRequestedBytes=0)]:
            with self.subTest(changes=changes):
                with self.assertRaises(ValueError):study.check_heap(dict(row,**changes),0,True)

if __name__=='__main__':unittest.main()
