"""Portable protocol models; real execution controls remain a separate native gate."""
import importlib.util,io,math,struct,unittest
from pathlib import Path
spec=importlib.util.spec_from_file_location('csv_index_tested',Path(__file__).with_name('index-timing.py'))
M=importlib.util.module_from_spec(spec);spec.loader.exec_module(M)


def oracle():
    rows=M.datasets()+[dict(Name=f'original-{i}',Input=[],Delimiter=59,Quote=34,Escape=34,Skip=False,
                            Comment=-1,Capacity=0,Group='correctness') for i in range(159)]
    for c in rows:c.update(Rows=[],Expected=M.C.expected([]),ScratchCapacity=0,SavedCapacity=0)
    return rows


def families():
    return {k:dict(cases=[dict(name=str(i),lower=.999,upper=1.001,ratio=1) for i in range(32)],
                   all=dict(lower=.999,upper=1.001,ratio=1)) for k in M.COMPARISONS}


class IndexTimingTests(unittest.TestCase):
    def test_all_seven_complete_balanced_schedules(self):
        for i in range(7):
            self.assertEqual(M.schedule_check(i),dict(windows=2304,role_position_count=2,directed_adjacency_count=2))
            self.assertEqual(len(list(M.sequence(i,True))),384)
        self.assertNotEqual(list(M.sequence(0)),list(M.sequence(1)))

    def test_invalid_process_index_refused(self):
        for index in [-1,7]:
            with self.assertRaises(ValueError):list(M.sequence(index))

    def test_fixed_budget_and_storage_limit(self):
        self.assertEqual([M.budget(n) for n in [0,1,64,65,65536,2**31-1]],
                         [1048576,65536,65536,4194304//65,64,64])
        self.assertLessEqual(max((M.budget(n)+8)*4 for n in [0,1,64,65,65536]),64*1024*1024)
        with self.assertRaises(ValueError):M.budget(-1)

    def test_preserves_old_corpus_and_adds_comment_tasks(self):
        data=M.datasets();self.assertEqual(data[:14],M.C.datasets())
        self.assertEqual([c['Name'] for c in data[14:]],['comment-mixed-8','comment-mixed-512'])
        self.assertTrue(all(c['Comment']==35 for c in data[14:]))
        self.assertTrue(all('# ignored;"unclosed' in bytes(struct.pack('<'+'H'*len(c['Input']),*c['Input'])).decode('utf-16-le') for c in data[14:]))
        rows=M.cases(oracle());self.assertEqual(len(rows),32)
        self.assertEqual([c['args'][0] for c in rows],[0,1]*16)
        self.assertEqual(sum(c['group']=='comment' for c in rows),4)

    def test_oracle_input_mutation_refused(self):
        data=oracle();data[0]['Input'][0]^=1
        with self.assertRaises(ValueError):M.cases(data)

    def test_oracle_digest_and_capacity_mutations_refused(self):
        for field in ['Expected','SavedCapacity','ScratchCapacity']:
            data=oracle();data[-1][field]^=1
            with self.assertRaises(ValueError):M.cases(data)

    def test_negative_bundle_changes_only_first_expected(self):
        rows=M.cases(oracle());good=M.bundle(rows);wrong=M.wrong_bundle(rows)
        offset=8+2*len(rows[0]['units'])+40
        self.assertEqual(good[:offset],wrong[:offset]);self.assertEqual(good[offset+4:],wrong[offset+4:])
        self.assertEqual(struct.unpack_from('<i',wrong,offset)[0],rows[0]['expected']^1)

    def test_full_actual_rle_and_guards(self):
        data=struct.pack('<IiI8i',1,-42,1048576,*([0x5A5A5A5A]*8));stream=io.BytesIO(data)
        M.results(stream,dict(expected=-42),1048576);self.assertEqual(stream.read(),b'')
        for offset in [0,4,8,*range(12,44,4)]:
            wrong=bytearray(data);wrong[offset]^=1
            with self.assertRaises(ValueError):M.results(io.BytesIO(wrong),dict(expected=-42),1048576)
        with self.assertRaises(ValueError):M.results(io.BytesIO(data[:-1]),dict(expected=-42),1048576)

    def test_multinomial_weights_and_constant_bounds(self):
        self.assertEqual(len(M.T.weights()),1716);self.assertEqual(sum(w for _,w in M.T.weights()),7**7)
        value=M.bounds([math.log(1.02)]*7)
        for key in ['lower','upper','ratio']:self.assertAlmostEqual(value[key],1.02)
        with self.assertRaises(ValueError):M.bounds([0]*6)
        with self.assertRaises(ValueError):M.bounds([0]*6+[float('nan')])

    def test_mirrored_pair_statistics_keep_process_as_unit(self):
        rows=M.cases(oracle());processes=[]
        for process in range(7):
            p={}
            for case in range(32):
                for sample in range(12):
                    for side,factor in enumerate([1,1,.98,.98,.9,.9]):
                        mirrored=math.exp((1 if sample%2 else -1)*(side+1)*.01)
                        p[case,sample,side]=(process+1)*(case+1)*(sample//2+1)*factor*mirrored
            processes.append(p)
        result=M.summarize(processes,rows)
        for k,ratio in [('parent-aa',1),('candidate-aa',1),('rust-aa',1),('candidate/parent',.98),('candidate/rust',.98/.9),('parent/rust',1/.9)]:
            self.assertAlmostEqual(result[k]['all']['ratio'],ratio)
            self.assertEqual(len(result[k]['all']['process_logs']),7)
            self.assertTrue(all(abs(r['ratio']-ratio)<1e-12 for r in result[k]['cases']))

    def test_any_aa_endpoint_blocks_entire_candidate_gate(self):
        for name in ['parent-aa','candidate-aa','rust-aa']:
            for endpoint in ['cases','all']:
                data=families();data['candidate/parent']['all']['upper']=.99
                (data[name]['cases'][31] if endpoint=='cases' else data[name]['all'])['lower']=.96
                result=M.verdict(data,[]);self.assertFalse(result['qualified']);self.assertFalse(result['candidate_gate'])

    def test_short_window_blocks_entire_gate(self):
        data=families();data['candidate/parent']['all']['upper']=.99
        self.assertFalse(M.verdict(data,[dict(ms=.99)])['candidate_gate'])

    def test_parent_aggregate_and_each_case_are_protected(self):
        data=families();self.assertFalse(M.verdict(data,[])['candidate_gate'])
        data['candidate/parent']['all']['upper']=.99;self.assertTrue(M.verdict(data,[])['candidate_gate'])
        data['candidate/parent']['cases'][31]['upper']=1.051
        result=M.verdict(data,[]);self.assertFalse(result['candidate_gate']);self.assertEqual(len(result['parent_regressions']),1)

    def test_rust_gate_and_all_large_case_ratios_disclosed(self):
        data=families();data['candidate/parent']['all']['upper']=.99;data['candidate/rust']['all']['upper']=1.101
        data['parent/rust']['cases'][0]['upper']=1.251;data['candidate/rust']['cases'][31]['upper']=1.4
        result=M.verdict(data,[]);self.assertFalse(result['candidate_gate'])
        self.assertEqual([len(v) for v in result['rust_case_exceedances'].values()],[1,1])
        self.assertFalse(result['adopted']);self.assertFalse(result['production_change'])

    def test_roles_reuse_identical_paths(self):
        args=M.arguments(Path('inputs'),0,'time',Path('output'),'guarded')
        self.assertEqual(args[1:7:2],args[2:7:2]);self.assertEqual(len(set(args[1:7])),3)
        self.assertEqual(M.policy()['endpoints_per_family']*M.policy()['comparison_families'],198)


if __name__=='__main__':unittest.main()
