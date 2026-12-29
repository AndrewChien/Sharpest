"""Protocol failure tests use synthetic native streams, never synthetic performance evidence."""
import datetime,importlib.util,io,json,math,struct,sys,tempfile,types,unittest
from pathlib import Path
sys.dont_write_bytecode=True
spec=importlib.util.spec_from_file_location('scan_timing',Path(__file__).with_name('timing.py'));T=importlib.util.module_from_spec(spec);spec.loader.exec_module(T)
S=T.S


class Models(unittest.TestCase):
    def test_fixed_cases_and_memory_budget(self):
        rows=S.cases();self.assertEqual(len(rows),36);self.assertEqual(len({r['name'] for r in rows}),36)
        self.assertEqual({r['length'] for r in rows},{0,1,7,17,257,4096})
        self.assertEqual(max((r['calls']+8)*4 for r in rows),64*1024*1024)
        self.assertTrue(all(r['calls']>0 and (r['calls']+8)*4<=S.LIMIT for r in rows))

    def test_oracle_wraps_and_reverses(self):
        self.assertEqual(S.expected('forward',0,-2**31),0)
        self.assertEqual(S.expected('forward',1,2**31-1),31^65535)
        for n in [0,1,7,17,257,4096]:
            for seed in [-2**31,-1,0,2**31-1]:
                for name in S.NAMES:
                    values=[(seed+i*31)&65535 for i in range(n)]
                    if name in ['reverse','span_reverse']:values.reverse()
                    value=n
                    for v in values:value=((value*31)&0xffffffff)^v
                    self.assertEqual(S.expected(name,n,seed),value if value<2**31 else value-2**32)

    def test_bundle_layout(self):
        data=S.bundle();self.assertEqual(len(data),4+36*24);self.assertEqual(struct.unpack_from('<i',data)[0],36)
        for i,c in enumerate(S.cases()):self.assertEqual(struct.unpack_from('<6i',data,4+24*i),(c['export'],c['length'],c['seed'],0,c['calls'],c['expected']))

    def test_schedule_balance(self):
        for index in range(7):
            self.assertEqual(T.schedule_check(list(T.sequence(index)))['windows'],5184)
            check=list(T.sequence(index,True));self.assertEqual(len(check),864);self.assertEqual(len(set(check)),864)

    def test_schedule_omission_rejected(self):
        rows=list(T.sequence(0));rows[-1]=rows[0]
        with self.assertRaises(ValueError):T.schedule_check(rows)

    def test_process_index_rejected(self):
        with self.assertRaises(ValueError):list(T.sequence(7))

    def test_bootstrap_weights_and_constant(self):
        self.assertEqual(len(T.weights()),1716);self.assertEqual(sum(w for _,w in T.weights()),7**7)
        b=T.bounds([math.log(1.25)]*7)
        for key in ['ratio','lower','upper']:self.assertAlmostEqual(b[key],1.25)

    def test_nonfinite_bootstrap_rejected(self):
        with self.assertRaises(ValueError):T.bounds([0.]*6+[float('nan')])

    def test_aa_and_short_window_block_qualification(self):
        families={name:dict(cases=[dict(name='x',lower=.99,upper=1.01)],all=dict(lower=.99,upper=1.01)) for name in T.COMPARISONS}
        self.assertTrue(T.qualify(families,[])['qualified'])
        self.assertFalse(T.qualify(families,[dict(ms=.99)])['qualified'])
        families['batch-rust-aa']['cases'][0]['upper']=1.031
        result=T.qualify(families,[]);self.assertFalse(result['qualified']);self.assertEqual(result['aa_failed'][0]['comparison'],'batch-rust-aa')

    def test_internal_reference_aa_also_blocks(self):
        families={name:dict(cases=[dict(name='x',lower=.99,upper=1.01)],all=dict(lower=.99,upper=1.01)) for name in T.COMPARISONS}
        families['batch-internal-aa']['all']['lower']=.96
        self.assertFalse(T.qualify(families,[])['qualified'])

    def test_internal_source_changes_only_boundaries(self):
        source=Path(__file__).with_name('kernels.rs')
        if not source.exists():source=Path(__file__).parents[1]/'sequence-loop-bounds/reference.rs'
        original=source.read_text(encoding='utf-8');actual=S.internal_source(original)
        for name in S.NAMES:
            self.assertEqual(actual.count(f'#[inline]\npub fn {name}('),1)
            actual=actual.replace(f'#[inline]\npub fn {name}(',f'#[unsafe(no_mangle)]\npub extern "C" fn {name}(')
        self.assertEqual(actual,original);self.assertIn('#[inline(never)]\nfn read(',actual)
        with self.assertRaises(ValueError):S.internal_source(original.replace('pub extern "C" fn forward(', 'pub extern "C" fn other('))

    def test_cross_mode_mirror_break_is_rejected(self):
        rows=list(T.sequence(0));rows[12:24]=rows[18:24]+rows[12:18]
        with self.assertRaisesRegex(ValueError,'Mode order'):T.schedule_check(rows)

    def test_ratio_direction_and_mirrored_statistic(self):
        values={(c,s,m,r):([2.,2.,1.,1.,.8,.8][r])*(.5 if m else 1.) for c,s,m,r in T.sequence(0)}
        families=T.summarize([values]*7)
        self.assertAlmostEqual(families['scalar-sharp/rust']['all']['ratio'],2.)
        self.assertAlmostEqual(families['scalar-sharp/internal']['all']['ratio'],2.5)
        self.assertAlmostEqual(families['batch-internal/rust']['all']['ratio'],.8)
        self.assertAlmostEqual(families['sharp-batch/scalar']['all']['ratio'],.5)
        self.assertTrue(T.qualify(families,[])['qualified'])


class Streams(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup);self.folder=Path(self.tmp.name);self.inputs=self.folder/'inputs';self.inputs.mkdir();self.path=self.folder/'0.bin'
        names=S.NAMES+[n+'_batch' for n in S.NAMES];exports={n:256+16*i for i,n in enumerate(names)}
        self.pe=types.SimpleNamespace(image=lambda p:([(256,4096)],exports))
        begin=datetime.datetime(2026,12,29,tzinfo=datetime.timezone.utc);end=begin+datetime.timedelta(seconds=20)
        self.launch=dict(index=0,command=list(map(str,[self.inputs/'host.exe',*[self.inputs/(s+'.dll') for s in T.SIDES],self.inputs/'inputs.bin',0,'time',self.path])),
            pid=123,exit_code=0,started_utc=begin.isoformat(),completed_utc=end.isoformat(),elapsed_seconds=20.,qpc_before=1,qpc_after=200000000,frequency=10000000)
        self.meta=dict(Carrier='Native',Index=0,Testing=False,PID=123,TID=456,Creation=int((begin.timestamp()+1+11644473600)*1e7),Frequency=10000000,Start=100,
            Affinity=4,PreviousAffinity=15,Warmups=2,Samples=12,LoadOrder=T.LOADS[0],Clr=[0,0,0],Host=str(self.inputs/'host.exe'),HostBase=0x100000,Loops=[0x100100,0x100200],Output=0x800000,
            Modules=[dict(Base=0x200000+i*0x10000,Path=str(self.inputs/(s+'.dll')),Scalars=[0x200000+i*0x10000+exports[n] for n in S.NAMES],Batches=[0x200000+i*0x10000+exports[n+'_batch'] for n in S.NAMES]) for i,s in enumerate(T.SIDES)])

    def write(self):
        data=io.BytesIO();meta=json.dumps(self.meta).encode();data.write(b'SCANB269'+struct.pack('<I',len(meta))+meta);self.first=data.tell();last=100
        checking=self.meta['Testing'];rows=list(T.sequence(0,checking))
        for ci,si,mi,ki in rows:
            c=S.cases()[ci];calls=128 if checking else c['calls'];start=last+10;last=start+20000;data.write(T.ROW.pack(ci,si,mi,ki,calls,start,last,20000,20000,2,2))
            data.write(struct.pack('<IiI8i',1,c['expected'],calls,*([0x5A5A5A5A]*8)))
        data.write(b'ENDSB269'+struct.pack('<IqQ',len(rows),last+10,15));self.path.write_bytes(data.getvalue())

    def parse(self):return T.parse(self.path,self.launch,self.inputs,0,pe=self.pe)
    def mutate(self,offset,fmt,value):
        data=bytearray(self.path.read_bytes());struct.pack_into(fmt,data,offset,value);self.path.write_bytes(data)

    def test_full_stream(self):
        self.write();result=self.parse();self.assertEqual(len(result['times']),5184);self.assertEqual(result['short'],[])
        self.assertEqual(result['total'],sum(c['calls'] for c in S.cases())*12*12)

    def test_check_allows_subtick_but_time_rejects_zero(self):
        self.write();start=struct.unpack_from('<q',self.path.read_bytes(),self.first+20)[0];self.mutate(self.first+28,'q',start)
        with self.assertRaisesRegex(ValueError,'clocks'):self.parse()
        self.meta.update(Testing=True,Warmups=0,Samples=2);self.path=self.folder/'check-0.bin';self.launch['command'][9:]=['check',str(self.path)]
        self.write();start=struct.unpack_from('<q',self.path.read_bytes(),self.first+20)[0];self.mutate(self.first+28,'q',start)
        result=T.parse(self.path,self.launch,self.inputs,0,True,self.pe);self.assertEqual(len(result['times']),864);self.assertEqual(min(result['durations']),0.)

    def test_wrong_result(self):
        self.write();self.mutate(self.first+T.ROW.size+4,'i',123)
        with self.assertRaisesRegex(ValueError,'Every actual'):self.parse()

    def test_lost_result(self):
        self.write();self.mutate(self.first+T.ROW.size+8,'I',1)
        with self.assertRaises(ValueError):self.parse()

    def test_guard_damage(self):
        self.write();self.mutate(self.first+T.ROW.size+12,'i',0)
        with self.assertRaisesRegex(ValueError,'guards'):self.parse()

    def test_missing_window(self):
        self.write();data=self.path.read_bytes();size=T.ROW.size+44;self.path.write_bytes(data[:self.first]+data[self.first+size:])
        with self.assertRaises(ValueError):self.parse()

    def test_truncated_and_extra_bytes(self):
        self.write();data=self.path.read_bytes()
        for damaged in [data[:-1],data+b'\0']:
            self.path.write_bytes(damaged)
            with self.assertRaises(ValueError):self.parse()

    def test_fabricated_long_window(self):
        self.write();self.mutate(self.first+28,'q',self.launch['qpc_after']+1)
        with self.assertRaisesRegex(ValueError,'clocks'):self.parse()

    def test_wrong_cpu(self):
        self.write();self.mutate(self.first+T.ROW.size-4,'I',3)
        with self.assertRaisesRegex(ValueError,'clocks'):self.parse()

    def test_wrong_pid(self):
        self.meta['PID']=124;self.write()
        with self.assertRaisesRegex(ValueError,'identity'):self.parse()

    def test_reused_pid_creation_rejected(self):
        self.meta['Creation']-=100000000;self.write()
        with self.assertRaisesRegex(ValueError,'creation'):self.parse()

    def test_wrong_loaded_module(self):
        self.meta['Modules'][0]['Path']='other.dll';self.write()
        with self.assertRaisesRegex(ValueError,'module'):self.parse()

    def test_wrong_export_address(self):
        self.meta['Modules'][0]['Batches'][0]+=1;self.write()
        with self.assertRaisesRegex(ValueError,'addresses'):self.parse()

    def test_missing_internal_module_rejected(self):
        self.meta['Modules']=self.meta['Modules'][:4];self.write()
        with self.assertRaisesRegex(ValueError,'Six modules'):self.parse()

    def test_wrong_load_order_rejected(self):
        self.meta['LoadOrder']=self.meta['LoadOrder'][::-1];self.write()
        with self.assertRaisesRegex(ValueError,'protocol'):self.parse()

    def test_clr_carrier_rejected(self):
        self.meta['Clr'][0]=1;self.write()
        with self.assertRaisesRegex(ValueError,'carrier'):self.parse()

    def test_wrong_launch_command(self):
        self.write();self.launch['command'][1]='other.dll'
        with self.assertRaisesRegex(ValueError,'invocation'):self.parse()

    def test_missing_affinity_restore(self):
        self.write();self.mutate(self.path.stat().st_size-8,'Q',4)
        with self.assertRaisesRegex(ValueError,'restoration'):self.parse()

    def test_fake_frequency(self):
        self.meta['Frequency']=1000000;self.write()
        with self.assertRaisesRegex(ValueError,'frequency'):self.parse()


if __name__=='__main__':unittest.main()
