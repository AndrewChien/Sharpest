"""Synthetic streams test protocol rejection, never serve as performance evidence."""
import copy,datetime,importlib.util,io,json,math,struct,sys,tempfile,types,unittest
from pathlib import Path
sys.dont_write_bytecode=True
spec=importlib.util.spec_from_file_location('scan_candidate_timing',Path(__file__).with_name('candidate-timing.py'));T=importlib.util.module_from_spec(spec);spec.loader.exec_module(T)
S=T.S


def families():
    result={name:dict(cases=[dict(name=c['name'],ratio=.99,lower=.98,upper=.999) for c in S.cases()],all=dict(ratio=.99,lower=.98,upper=.999)) for name in T.COMPARISONS}
    for name in result:
        if name.endswith('-aa'):
            for r in result[name]['cases']+[result[name]['all']]:r.update(ratio=1.,lower=.99,upper=1.01)
    return result


class Models(unittest.TestCase):
    def test_schedule_balance_and_fixed_budgets(self):
        self.assertEqual(len(T.COMPARISONS),24);self.assertEqual(sum(k.endswith('-aa') for k in T.COMPARISONS),8)
        self.assertEqual(max((r['calls']+8)*4 for r in S.cases()),S.LIMIT)
        for i in range(7):
            self.assertEqual(T.schedule_check(list(T.sequence(i)))['windows'],9216)
            check=list(T.sequence(i,True));self.assertEqual(len(check),1152);self.assertEqual(len(set(check)),1152)

    def test_schedule_damage(self):
        rows=list(T.sequence(0));rows[-1]=rows[0]
        with self.assertRaises(ValueError):T.schedule_check(rows)
        rows=list(T.sequence(0));rows[16:32]=rows[24:32]+rows[16:24]
        with self.assertRaisesRegex(ValueError,'Mode order'):T.schedule_check(rows)
        with self.assertRaises(ValueError):list(T.sequence(7))

    def test_same_path_roles_and_four_files(self):
        args=T.arguments(Path('inputs'),0,'check',Path('check.bin'))
        self.assertEqual(len(args),13)
        for i in [1,3,5,7]:self.assertEqual(args[i],args[i+1])
        self.assertEqual(len(set(args[1:9])),4)

    def test_bootstrap_compositions_and_constant(self):
        self.assertEqual(len(T.T.weights()),1716);self.assertEqual(sum(w for _,w in T.T.weights()),7**7)
        b=T.bounds([math.log(1.25)]*7)
        for k in ['ratio','lower','upper']:self.assertAlmostEqual(b[k],1.25)
        for logs in [[0.]*6,[0.]*6+[float('nan')]]:
            with self.assertRaises(ValueError):T.bounds(logs)

    def test_twenty_four_comparison_tail_ranks(self):
        logs=[-.01,.01,.02,.03,.04,.05,.06]
        # Independent ordered enumeration also checks the multinomial weights.
        import itertools
        values=sorted(math.exp(sum(logs[i] for i in indices)/7) for indices in itertools.product(range(7),repeat=7))
        tail=.05/(2*37*24);b=T.bounds(logs)
        self.assertAlmostEqual(b['lower'],values[math.floor(tail*7**7)])
        self.assertAlmostEqual(b['upper'],values[math.ceil((1-tail)*7**7)-1])

    def test_ratio_directions_and_eight_mirror_pairs(self):
        values={(c,s,m,r):[2.,2.,1.5,1.5,1.,1.,.8,.8][r]*(.5 if m else 1.) for c,s,m,r in T.sequence(0)}
        result=T.summarize([values]*7)
        self.assertAlmostEqual(result['scalar-candidate/parent']['all']['ratio'],.75)
        self.assertAlmostEqual(result['batch-candidate/internal']['all']['ratio'],1.875)
        self.assertAlmostEqual(result['scalar-parent/rust']['all']['ratio'],2.)
        self.assertAlmostEqual(result['scalar-internal/rust']['all']['ratio'],.8)
        self.assertAlmostEqual(result['candidate-batch/scalar']['all']['ratio'],.5)
        self.assertTrue(T.T.qualify(result,[])['qualified'])

    def test_all_gates_and_each_aa_family(self):
        self.assertTrue(T.gates(families(),[])['candidate_runtime_gate'])
        for name in T.COMPARISONS:
            if not name.endswith('-aa'):continue
            data=families();data[name]['all']['lower']=.96
            self.assertFalse(T.gates(data,[])['candidate_runtime_gate'],name)
        self.assertFalse(T.gates(families(),[dict(ms=.99)])['candidate_runtime_gate'])

    def test_parent_aggregate_and_case_regression(self):
        for path in ['scalar','batch']:
            data=families();data[path+'-candidate/parent']['all']['upper']=1.00001
            self.assertFalse(T.gates(data,[])['candidate_runtime_gate'])
            data=families();data[path+'-candidate/parent']['cases'][1]['upper']=1.05001
            result=T.gates(data,[]);self.assertFalse(result['candidate_runtime_gate']);self.assertEqual(len(result['parent_case_regressions']),1)

    def test_targets_and_both_rust_references_block(self):
        for target in ['reverse-0','span_reverse-0','control-0']:
            data=families();next(r for r in data['batch-candidate/parent']['cases'] if r['name']==target)['upper']=1.
            self.assertFalse(T.gates(data,[])['candidate_runtime_gate'],target)
        for path in ['scalar','batch']:
            for ref in ['rust','internal']:
                data=families();data[path+'-candidate/'+ref]['all']['upper']=1.10001
                self.assertFalse(T.gates(data,[])['candidate_runtime_gate'])
        data=families();data['batch-candidate/parent']['cases']=[]
        with self.assertRaises(ValueError):T.gates(data,[])


class Streams(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup);self.folder=Path(self.tmp.name);self.inputs=self.folder/'inputs';self.inputs.mkdir();self.path=self.folder/'0.bin'
        exports={n:256+16*i for i,n in enumerate(S.NAMES+[n+'_batch' for n in S.NAMES])}
        self.pe=types.SimpleNamespace(image=lambda p:([(256,4096)],exports))
        begin=datetime.datetime(2026,12,30,tzinfo=datetime.timezone.utc);end=begin+datetime.timedelta(seconds=30)
        self.launch=dict(index=0,command=T.arguments(self.inputs,0,'time',self.path),pid=123,exit_code=0,started_utc=begin.isoformat(),completed_utc=end.isoformat(),elapsed_seconds=30.,qpc_before=1,qpc_after=300000000,frequency=10000000)
        modules=[]
        for i,name in enumerate(T.MODULES):
            base=0x200000+i*0x10000;m=dict(Base=base,Path=str(self.inputs/(name+'.dll')),Scalars=[base+exports[n] for n in S.NAMES],Batches=[base+exports[n+'_batch'] for n in S.NAMES]);modules.extend([copy.deepcopy(m),copy.deepcopy(m)])
        self.meta=dict(Carrier='Native',Index=0,Testing=False,PID=123,TID=456,Creation=int((begin.timestamp()+1+11644473600)*1e7),Frequency=10000000,Start=100,
            Affinity=4,PreviousAffinity=15,Warmups=2,Samples=16,LoadOrder=T.LOADS[0],Clr=[0,0,0],Host=str(self.inputs/'host.exe'),HostBase=0x100000,Loops=[0x100100,0x100200],Output=0x800000,Modules=modules)

    def write(self):
        data=io.BytesIO();meta=json.dumps(self.meta).encode();data.write(b'SCANB271'+struct.pack('<I',len(meta))+meta);self.first=data.tell();last=100
        checking=self.meta['Testing'];rows=list(T.sequence(0,checking))
        for ci,si,mi,ki in rows:
            c=S.cases()[ci];calls=128 if checking else c['calls'];start=last+10;last=start+20000;data.write(T.ROW.pack(ci,si,mi,ki,calls,start,last,20000,20000,2,2))
            data.write(struct.pack('<IiI8i',1,c['expected'],calls,*([0x5A5A5A5A]*8)))
        data.write(b'ENDSB271'+struct.pack('<IqQ',len(rows),last+10,15));self.path.write_bytes(data.getvalue())

    def parse(self):return T.parse(self.path,self.launch,self.inputs,0,pe=self.pe)
    def mutate(self,offset,fmt,value):
        data=bytearray(self.path.read_bytes());struct.pack_into(fmt,data,offset,value);self.path.write_bytes(data)

    def test_full_stream(self):
        self.write();result=self.parse();self.assertEqual(len(result['times']),9216);self.assertEqual(result['short'],[])
        self.assertEqual(result['total'],sum(c['calls'] for c in S.cases())*16*16)

    def test_check_subtick_and_time_zero_rejection(self):
        self.write();start=struct.unpack_from('<q',self.path.read_bytes(),self.first+20)[0];self.mutate(self.first+28,'q',start)
        with self.assertRaisesRegex(ValueError,'clocks'):self.parse()
        self.meta.update(Testing=True,Warmups=0,Samples=2);self.path=self.folder/'check-0.bin';self.launch['command']=T.arguments(self.inputs,0,'check',self.path)
        self.write();start=struct.unpack_from('<q',self.path.read_bytes(),self.first+20)[0];self.mutate(self.first+28,'q',start)
        result=T.parse(self.path,self.launch,self.inputs,0,True,self.pe);self.assertEqual(len(result['times']),1152);self.assertEqual(min(result['durations']),0.)

    def test_wrong_result_and_count(self):
        for offset,fmt,value in [(T.ROW.size+4,'i',123),(T.ROW.size+8,'I',1)]:
            self.write();self.mutate(self.first+offset,fmt,value)
            with self.assertRaisesRegex(ValueError,'Every actual'):self.parse()

    def test_guards(self):
        for i in range(8):
            self.write();self.mutate(self.first+T.ROW.size+12+i*4,'i',0)
            with self.assertRaisesRegex(ValueError,'guards'):self.parse()

    def test_omitted_truncated_extra(self):
        self.write();data=self.path.read_bytes();size=T.ROW.size+44
        for damaged in [data[:self.first]+data[self.first+size:],data[:-1],data+b'\0']:
            self.path.write_bytes(damaged)
            with self.assertRaises(ValueError):self.parse()

    def test_long_window_cpu_and_cpu_time(self):
        for offset,fmt,value in [(28,'q',self.launch['qpc_after']+1),(T.ROW.size-4,'I',3),(36,'q',10**12)]:
            self.write();self.mutate(self.first+offset,fmt,value)
            with self.assertRaises(ValueError):self.parse()

    def test_pid_creation_frequency_and_clr(self):
        original=copy.deepcopy(self.meta)
        for key,value in [('PID',124),('Creation',self.meta['Creation']-100000000),('Frequency',1000000),('Clr',[1,0,0])]:
            self.meta=copy.deepcopy(original);self.meta[key]=value;self.write()
            with self.assertRaises(ValueError):self.parse()

    def test_renamed_aa_module_rejected(self):
        self.meta['Modules'][1]['Path']='renamed.dll';self.write()
        with self.assertRaisesRegex(ValueError,'A/A'):self.parse()

    def test_different_aa_base_rejected(self):
        self.meta['Modules'][1]['Base']+=1;self.write()
        with self.assertRaisesRegex(ValueError,'four modules'):self.parse()

    def test_same_base_different_aa_export_rejected(self):
        self.meta['Modules'][1]['Batches'][0]+=1;self.write()
        with self.assertRaisesRegex(ValueError,'A/A'):self.parse()

    def test_missing_candidate_module_rejected(self):
        self.meta['Modules']=self.meta['Modules'][:2]+self.meta['Modules'][4:];self.write()
        with self.assertRaisesRegex(ValueError,'Eight roles'):self.parse()

    def test_cross_implementation_base_alias_rejected(self):
        self.meta['Modules'][2:4]=copy.deepcopy(self.meta['Modules'][:2]);self.write()
        with self.assertRaisesRegex(ValueError,'four modules'):self.parse()

    def test_wrong_paired_path_and_export_rejected(self):
        for key in ['Path','Scalars']:
            original=copy.deepcopy(self.meta)
            for i in [0,1]:
                if key=='Path':self.meta['Modules'][i]['Path']='other.dll'
                else:self.meta['Modules'][i]['Scalars'][0]+=1
            self.write()
            with self.assertRaises(ValueError):self.parse()
            self.meta=original

    def test_wrong_load_order_host_and_output_rejected(self):
        original=copy.deepcopy(self.meta)
        for key,value in [('LoadOrder',self.meta['LoadOrder'][::-1]),('Loops',[1,2]),('Output',3)]:
            self.meta=copy.deepcopy(original);self.meta[key]=value;self.write()
            with self.assertRaises(ValueError):self.parse()

    def test_wrong_launch_command_and_restore(self):
        self.write();self.launch['command'][1]='other.dll'
        with self.assertRaisesRegex(ValueError,'invocation'):self.parse()
        self.launch['command']=T.arguments(self.inputs,0,'time',self.path);self.mutate(self.path.stat().st_size-8,'Q',4)
        with self.assertRaisesRegex(ValueError,'restoration'):self.parse()


class BuildArtifacts(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup);self.folder=Path(self.tmp.name)
        self.inputs=self.folder/'inputs';self.inputs.mkdir();(self.folder/'source').mkdir()
        for name in ['parent.dll','candidate.dll','rust.dll','internal.dll','host.exe','host.s','host.pdb','wrong.bin']:(self.inputs/name).write_bytes(b'build artifact')
        (self.inputs/'inputs.bin').write_bytes(S.bundle())

    def plan(self):
        path=self.folder/'plan.json'
        if path.exists():path.unlink()
        S.save(path,dict(policy=T.policy(),cases=S.cases(),recorded_directory=str(self.folder),input_sha256=T.T.input_inventory(self.inputs),source_sha256={}))

    def test_actual_host_build_products_pass_inventory(self):
        self.plan()
        # Stop at the next validation, after accepting the real rustc outputs.
        with self.assertRaisesRegex(ValueError,'Full frozen source identity'):T.analyze(self.folder)

    def test_missing_or_unexpected_build_products_rejected(self):
        for name in ['host.s','host.pdb']:
            path=self.inputs/name;original=path.read_bytes();path.unlink();self.plan()
            with self.assertRaisesRegex(ValueError,'input names'):T.analyze(self.folder)
            path.write_bytes(original)
        (self.inputs/'unexpected.dll').write_bytes(b'extra');self.plan()
        with self.assertRaisesRegex(ValueError,'input names'):T.analyze(self.folder)

    def legacy_source(self):
        current=Path(T.__file__).read_text(encoding='utf-8').split('def replay(',1)[0]
        fixed=next(line for line in current.splitlines() if "'Exact measurement input names, including actual host build products'" in line)
        legacy="    require(set(plan['input_sha256'])=={n+'.dll' for n in MODULES}|{'host.exe','inputs.bin','wrong.bin'},'Exact measurement input names')"
        (self.folder/'source/candidate-timing.py').write_text(current.replace(fixed,legacy)+"if __name__=='__main__':pass\n",encoding='utf-8')
        for name in ['timing.py','study.py','cleanup.py']:(self.folder/'source'/name).write_bytes((T.HERE/name).read_bytes())

    def test_replay_accepts_only_declared_single_line_correction(self):
        self.legacy_source();T.replay_contract(self.folder)
        path=self.folder/'source/candidate-timing.py';original=path.read_text(encoding='utf-8')
        for before,after in [('aa_factor=1.03','aa_factor=1.04'),('range(1 if checking else 8)','range(1 if checking else 7)')]:
            self.assertIn(before,original);path.write_text(original.replace(before,after),encoding='utf-8')
            with self.assertRaisesRegex(ValueError,'declared input-name'):T.replay_contract(self.folder)
        path.write_text(original,encoding='utf-8');(self.folder/'source/study.py').write_text('different',encoding='utf-8')
        with self.assertRaisesRegex(ValueError,'dependencies'):T.replay_contract(self.folder)


if __name__=='__main__':unittest.main()
