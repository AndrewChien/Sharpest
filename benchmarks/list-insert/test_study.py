import collections,math,struct,unittest
import study

class StudyTests(unittest.TestCase):
    def test_complete_tasks_and_three_int_binary_protocol(self):
        data=study.bundle();self.assertEqual(32,struct.unpack_from('<i',data)[0]);self.assertEqual(4+32*24,len(data))
        self.assertEqual(28,sum(c['Group']=='core' for c in study.cases()))
        for i,c in enumerate(study.cases()):
            self.assertEqual(tuple(c[k] for k in ['Export','Width','Index','Seed','Calls','Expected']),struct.unpack_from('<iiiiii',data,4+i*24))
            self.assertEqual(0,c['Calls']%32)
            self.assertEqual(study.ORACLE.expected(c['Width'],c['Index'],c['Seed']),c['Expected'])

    def test_every_case_once_per_sample(self):
        for index in range(7):
            rows=study.groups(index);self.assertEqual(384,len(rows));self.assertEqual({(c,s) for c in range(32) for s in range(12)},set(rows))
            self.assertEqual(32,len(study.groups(index,1)))

    def test_every_output_written_once_per_role(self):
        for case in range(32):
            rows=study.chunks(3,case,7);self.assertEqual(96,len(rows))
            for side in range(3):
                chunks=[(a,b) for s,a,b,slot in rows if s==side]
                self.assertEqual([(i*study.cases()[case]['Calls']//32,study.cases()[case]['Calls']//32) for i in range(32)],chunks)

    def test_mirrors_and_rotation_balance(self):
        orders=collections.Counter()
        for sample in range(12):
            rows=study.chunks(4,17,sample)
            for pair in range(16):
                first=tuple(r[0] for r in rows[pair*6:pair*6+3]);second=tuple(r[0] for r in rows[pair*6+3:pair*6+6])
                self.assertEqual(first[::-1],second);orders[first]+=1
        self.assertEqual({32},set(orders.values()))
        for side in range(3):
            slots=[next(slot for role,_,_,slot in study.chunks(4,17,s) if role==side) for s in range(12)]
            self.assertEqual([4,4,4],[slots.count(i) for i in range(3)])

    def test_exact_process_bootstrap_constant(self):
        weights=list(study.PE.REFERENCE.weights());self.assertEqual(1716,len(weights));self.assertEqual(7**7,sum(w for _,w in weights))
        result=study.bounds([math.log(1.125)]*7)
        for name in ['ratio','lower','upper']:self.assertAlmostEqual(1.125,result[name])

    def test_qualification_blocks_both_bias_directions_and_short_windows(self):
        for value,count in [(100,0),(104,35),(96,35)]:
            times=[{(c,s,k):(value if k==1 else 100) for c in range(32) for s in range(12) for k in range(3)} for _ in range(7)]
            result=study.analyze(times,5);self.assertEqual(count,len(result['qualification_failures']));self.assertEqual(not count,result['qualified'])
        self.assertFalse(study.analyze(times,4.99)['qualified'])

if __name__=='__main__':unittest.main()
