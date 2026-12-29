import collections,math,struct,unittest
import diagnose

class DiagnosticTests(unittest.TestCase):
    def test_three_complete_inputs(self):
        data=diagnose.bundle();self.assertEqual(3,struct.unpack_from('<i',data)[0]);self.assertEqual(76,len(data))
        for i,c in enumerate(diagnose.cases()):
            self.assertEqual(tuple(c[n] for n in ['Export','Width','Index','Seed','Calls','Expected']),struct.unpack_from('<iiiiii',data,4+i*24))
            self.assertEqual(131072,c['Calls']);self.assertEqual(1,c['Width']);self.assertEqual(diagnose.study.ORACLE.expected(1,1,7),c['Expected'])

    def test_every_cell_sample_once(self):
        for process in range(6):
            rows=list(diagnose.groups(process,12));self.assertEqual(144,len(rows));self.assertEqual({(c,s) for c in range(12) for s in range(12)},set(rows))

    def test_all_outputs_fully_written_without_overlap(self):
        for cell,c in enumerate(diagnose.cells()):
            rows=list(diagnose.chunks(3,cell,8));self.assertEqual(c['Parts']*4,len(rows))
            for position in range(4):
                selected=[(offset,n) for p,_,_,offset,n in rows if p==position]
                self.assertEqual([(i*131072//c['Parts'],131072//c['Parts']) for i in range(c['Parts'])],selected)

    def test_mapping_and_order_are_crossed(self):
        for process in range(6):
            for cell,c in enumerate(diagnose.cells()):
                table=collections.Counter()
                for sample in range(12):
                    rows=list(diagnose.chunks(process,cell,sample))[:4]
                    self.assertEqual(rows[0][1],rows[3][1]);self.assertEqual(rows[1][1],rows[2][1]);self.assertNotEqual(rows[0][1],rows[1][1])
                    mapping=next(module for _,role,module,_,_ in rows if role==0)
                    table[rows[0][1],mapping]+=1
                    self.assertEqual(1 if c['Endpoint']=='same' else 2,len({r[2] for r in rows}))
                self.assertEqual({3},set(table.values()));self.assertEqual(4,len(table))

    def test_role_and_physical_bias_are_reported_separately(self):
        processes=[]
        for process in range(6):
            rows=[]
            for cell,sample in diagnose.groups(process,12):
                rows.append(dict(cell=cell,sample=sample,role_log=math.log(1.02),physical_log=math.log(.98) if diagnose.cells()[cell]['Endpoint']=='distinct' else None,position_log=math.log(1.01)))
            processes.append(({},rows))
        for row in diagnose.summarize(processes):
            self.assertAlmostEqual(1.02,row['role_b_over_a']);self.assertAlmostEqual(1.01,row['outside_over_inside'])
            if row['Endpoint']=='distinct':self.assertAlmostEqual(.98,row['physical_b_over_a'])
            else:self.assertIsNone(row['physical_b_over_a'])

if __name__=='__main__':unittest.main()
