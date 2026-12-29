"""Record-integrity regressions; synthetic records are not benchmark evidence."""
from pathlib import Path
import datetime,gzip,importlib.util,json,math,shutil,struct,tempfile,unittest
from unittest.mock import patch

spec=importlib.util.spec_from_file_location('managed_sequence_study',Path(__file__).with_name('study.py'))
study=importlib.util.module_from_spec(spec);spec.loader.exec_module(study)


def write_json(path,value):
    path.write_text(json.dumps(value),encoding='utf-8')


def refresh_plan(directory,plan):
    write_json(directory/'plan.json',plan)
    launches=study.read(directory/'launches.json');launches['plan_sha256']=study.sha(directory/'plan.json')
    write_json(directory/'launches.json',launches)


def fixture(directory,carrier):
    inputs=directory/'inputs';host=inputs/'host';host.mkdir(parents=True)
    name='ManagedJit.dll' if carrier=='jit-pgo' else 'ManagedAot.exe'
    (host/name).write_bytes(b'synthetic host for record-parser tests only')
    for name in ('sharpest.dll','rust.dll'):(inputs/name).write_bytes(name.encode())
    (inputs/'inputs.bin').write_bytes(study.TIMING.bundle())
    plan={'carrier':carrier,'recorded_directory':str(directory),'policy':study.policy(),
          'input_sha256':{str(p.relative_to(inputs)):study.sha(p) for p in inputs.rglob('*') if p.is_file()}}
    write_json(directory/'plan.json',plan);launches=[]
    for index in range(7):
        start=datetime.datetime(2026,12,29,12,index,tzinfo=datetime.timezone.utc)
        created=start+datetime.timedelta(milliseconds=10)
        pid=1000+index+(100 if carrier=='nativeaot' else 0)
        meta={'Carrier':carrier,'ProcessIndex':index,'LoadOrder':index%2,'Pid':pid,
            'RuntimeVersion':'10.0.10','FrameworkDescription':'.NET 10.0.10','Architecture':'X64','ServerGc':False,
            'Frequency':1000000,'InitialPauseTicks':0,'ProcessStartedUtc':created.isoformat(),
            'TieredCompilation':'1' if carrier=='jit-pgo' else None,
            'TieredPgo':'1' if carrier=='jit-pgo' else None,'ReadyToRun':'0' if carrier=='jit-pgo' else None,
            'SharpestSha256':plan['input_sha256']['sharpest.dll'],'RustSha256':plan['input_sha256']['rust.dll']}
        metadata=json.dumps(meta).encode();data=bytearray(b'LOOPNET1'+struct.pack('<i',len(metadata))+metadata)
        clock=(index+1)*1000000;count=0;allocated=0
        for ci,sample,side in study.sequence(index):
            c=study.TIMING.cases()[ci];duration=(ci+1)*[4,2,3,1][side]
            amount=32 if side==2 else 0;allocated+=amount
            data+=study.ROW.pack(ci,sample,side,c['Calls'],clock,clock+duration,amount,0,0,0,0,1)
            data+=struct.pack('<ii',c['Expected'],c['Calls']);clock+=1000;count+=1
        data+=b'OUTRTEND'+struct.pack('<iq',count,clock)+study.FOOT.pack(allocated+1024,1,0,0,100)
        (inputs/f'{index}.bin.gz').write_bytes(gzip.compress(data))
        cmd=[str(host/('ManagedJit.dll' if carrier=='jit-pgo' else 'ManagedAot.exe')),carrier,
             str(inputs/'sharpest.dll'),str(inputs/'rust.dll'),str(inputs/'inputs.bin'),str(index),str(index%2),str(inputs/f'{index}.bin')]
        if carrier=='jit-pgo':cmd=['C:/tools/dotnet.exe',*cmd]
        launches.append({'index':index,'pid':pid,'exit_code':0,'command':cmd,'started_utc':start.isoformat(),
            'completed_utc':(start+datetime.timedelta(seconds=10)).isoformat(),'elapsed_seconds':10})
    write_json(directory/'launches.json',{'plan_sha256':study.sha(directory/'plan.json'),'launches':launches})


class Records(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.storage=tempfile.TemporaryDirectory();cls.base=Path(cls.storage.name)
        cls.jit=cls.base/'jit';cls.aot=cls.base/'aot';fixture(cls.jit,'jit-pgo');fixture(cls.aot,'nativeaot')

    @classmethod
    def tearDownClass(cls):cls.storage.cleanup()

    def setUp(self):
        self.temp=tempfile.TemporaryDirectory();self.folder=Path(self.temp.name)/'record';shutil.copytree(self.jit,self.folder)

    def tearDown(self):self.temp.cleanup()

    def parse(self):return study.read_batch(self.folder,set(),study.TIMING.cases())

    def record(self,change):
        path=self.folder/'inputs/0.bin.gz';data=bytearray(gzip.decompress(path.read_bytes()));change(data)
        path.write_bytes(gzip.compress(data))

    def row(self,data):return 12+struct.unpack_from('<i',data,8)[0]

    def test_complete_replay_and_diagnostic_status(self):
        result=study.verify(self.jit,self.aot)
        self.assertEqual(result['timed_returns'],2984083200)
        self.assertFalse(result['qualification']['performance_acceptance'])
        self.assertAlmostEqual(result['dotnet_supplement']['aggregate']['ratio'],4)
        self.assertEqual(len(result['threshold_exceedances']),37)
        self.assertEqual(result['gc']['jit-pgo']['worker']['collections'],[7,0,0])
        self.assertEqual(result['gc']['jit-pgo']['sample_windows']['dotnet-direct']['sample_allocated_bytes'],7*432*32)

    def test_relocated_archive_uses_recorded_launch_paths(self):self.assertEqual(len(self.parse()[1]),7)

    def test_changed_input_byte(self):
        (self.folder/'inputs/sharpest.dll').write_bytes(b'changed')
        with self.assertRaisesRegex(ValueError,'Frozen input changed'):self.parse()

    def test_missing_inventory_entry_even_after_plan_refresh(self):
        plan=study.read(self.folder/'plan.json');del plan['input_sha256']['rust.dll'];refresh_plan(self.folder,plan)
        with self.assertRaisesRegex(ValueError,'inventory'):self.parse()

    def test_extra_unfrozen_file(self):
        (self.folder/'inputs/extra.bin').write_bytes(b'extra')
        with self.assertRaisesRegex(ValueError,'inventory'):self.parse()

    def test_policy_tampering_even_after_plan_refresh(self):
        plan=study.read(self.folder/'plan.json');plan['policy']['warmups']=0;refresh_plan(self.folder,plan)
        with self.assertRaisesRegex(ValueError,'policy'):self.parse()

    def test_noncanonical_task_even_after_fingerprint_refresh(self):
        path=self.folder/'inputs/inputs.bin';data=bytearray(path.read_bytes());struct.pack_into('<i',data,20,1);path.write_bytes(data)
        plan=study.read(self.folder/'plan.json');plan['input_sha256']['inputs.bin']=study.sha(path);refresh_plan(self.folder,plan)
        with self.assertRaisesRegex(ValueError,'Canonical'):self.parse()

    def test_wrong_return(self):
        def change(data):
            offset=self.row(data)+study.ROW.size;struct.pack_into('<i',data,offset,123456789)
        self.record(change)
        with self.assertRaisesRegex(ValueError,'oracle'):self.parse()

    def test_wrong_sample_order(self):
        def change(data):struct.pack_into('<i',data,self.row(data),99)
        self.record(change)
        with self.assertRaisesRegex(ValueError,'Sample order'):self.parse()

    def test_nonpositive_window(self):
        def change(data):
            offset=self.row(data);start=struct.unpack_from('<q',data,offset+16)[0];struct.pack_into('<q',data,offset+24,start)
        self.record(change)
        with self.assertRaisesRegex(ValueError,'clocks'):self.parse()

    def test_fabricated_long_window(self):
        def change(data):
            offset=self.row(data);start=struct.unpack_from('<q',data,offset+16)[0]
            # Shift every timestamp while retaining positive ordered sample windows.
            count=36*12*4
            for index in range(count):
                off=offset+index*(study.ROW.size+8)
                for delta in (16,24):
                    value=struct.unpack_from('<q',data,off+delta)[0];struct.pack_into('<q',data,off+delta,value+index*1000000)
            struct.pack_into('<q',data,len(data)-study.FOOT.size-8,start+count*1001000)
        self.record(change)
        with self.assertRaisesRegex(ValueError,'lifetime'):self.parse()

    def test_negative_gc_counter(self):
        def change(data):struct.pack_into('<i',data,self.row(data)+48,-1)
        self.record(change)
        with self.assertRaisesRegex(ValueError,'GC counters'):self.parse()

    def test_whole_worker_allocation_smaller_than_windows(self):
        def change(data):struct.pack_into('<q',data,len(data)-study.FOOT.size,0)
        self.record(change)
        with self.assertRaisesRegex(ValueError,'Window counters'):self.parse()

    def test_whole_worker_collections_smaller_than_windows(self):
        def change(data):
            struct.pack_into('<i',data,self.row(data)+48,2)
        self.record(change)
        with self.assertRaisesRegex(ValueError,'Window collections'):self.parse()

    def test_trailing_record_bytes(self):
        self.record(lambda data:data.extend(b'extra'))
        with self.assertRaisesRegex(ValueError,'footer'):self.parse()

    def test_overlapping_worker_launches(self):
        path=self.folder/'launches.json';launches=study.read(path);row=launches['launches'][1]
        row['started_utc']=launches['launches'][0]['started_utc'];row['completed_utc']=launches['launches'][0]['completed_utc'];write_json(path,launches)
        with self.assertRaisesRegex(ValueError,'sequential launch'):self.parse()

    def test_wrong_worker_command(self):
        path=self.folder/'launches.json';launches=study.read(path);launches['launches'][0]['command'][2]='nativeaot';write_json(path,launches)
        with self.assertRaisesRegex(ValueError,'worker command'):self.parse()

    def test_different_native_library_across_carriers(self):
        # Keep the second batch internally consistent, including its recorded metadata.
        second=Path(self.temp.name)/'other';shutil.copytree(self.aot,second)
        path=second/'inputs/rust.dll';path.write_bytes(b'different Rust task')
        plan=study.read(second/'plan.json');old=plan['input_sha256']['rust.dll'];new=study.sha(path);plan['input_sha256']['rust.dll']=new;refresh_plan(second,plan)
        for i in range(7):
            path=second/'inputs'/f'{i}.bin.gz';data=gzip.decompress(path.read_bytes());path.write_bytes(gzip.compress(data.replace(old.encode(),new.encode())))
        with self.assertRaisesRegex(ValueError,'cross-carrier'):study.verify(self.jit,second)


class Statistics(unittest.TestCase):
    def test_exact_constant_bootstrap(self):
        result=study.bounds([math.log(2)]*7)
        for key in ('lower','ratio','upper'):self.assertAlmostEqual(result[key],2)

    def test_invalid_bootstrap_inputs(self):
        for logs in ([0]*6,[0]*6+[float('nan')],[0]*6+[float('inf')]):
            with self.subTest(logs=logs),self.assertRaises(ValueError):study.bounds(logs)
        with self.assertRaises(ValueError):study.bounds([0]*7,0)

    def test_randomized_inventory(self):
        expected={(case,sample,side) for case in range(36) for sample in range(12) for side in range(4)}
        for index in range(7):self.assertEqual(set(study.sequence(index)),expected)
        self.assertNotEqual(list(study.sequence(0)),list(study.sequence(1)))


class Launches(unittest.TestCase):
    def test_failed_worker_keeps_command_identity_and_log(self):
        class FailedWorker:
            pid=42
            def wait(self):return 70
        with tempfile.TemporaryDirectory() as name:
            folder=Path(name);host=folder/'host';host.mkdir();(host/'ManagedJit.dll').write_bytes(b'test')
            sharp=folder/'sharpest.dll';sharp.write_bytes(b'test');rust=folder/'rust.dll';rust.write_bytes(b'test')
            output=folder/'failed'
            with patch.object(study.subprocess,'check_output',return_value='test toolchain'),patch.object(study.subprocess,'Popen',return_value=FailedWorker()) as worker:
                with self.assertRaisesRegex(ValueError,'launch identity'):study.launch('jit-pgo',host,sharp,rust,output)
            arguments=worker.call_args.args[0]
            self.assertEqual(arguments[2],'jit-pgo')
            self.assertEqual(len(arguments),9)
            identity=study.read(output/'launch-0.json')
            self.assertEqual((identity['pid'],identity['exit_code'],identity['command']),(42,70,arguments))
            self.assertTrue((output/'0.bin').is_file())
            self.assertFalse((output/'launches.json').exists())


if __name__=='__main__':unittest.main()
