"""Synthetic protocol rejection only; generated streams are never measurement evidence."""
import copy,datetime,importlib.util,io,json,struct,sys,tempfile,types,unittest
from unittest import mock
from pathlib import Path
sys.dont_write_bytecode=True
spec=importlib.util.spec_from_file_location('observed_scan',Path(__file__).with_name('guarded.py'));G=importlib.util.module_from_spec(spec);spec.loader.exec_module(G)
T,S=G.T,G.S


class Models(unittest.TestCase):
    def test_explicit_store_kind_selects_only_the_new_candidate_library(self):
        parent,candidate=Path('parent'),Path('candidate')
        old=T.libraries(parent,candidate);new=T.libraries(parent,candidate,'store')
        self.assertEqual(old,[candidate/'sharpest-parent-o2.dll',candidate/'sharpest-thread-o2.dll',parent/'rust_o2.dll',parent/'rust_internal_o2.dll'])
        self.assertEqual(new,[old[0],candidate/'sharpest-store-o2.dll',*old[2:]])
        for kind in ['', 'unknown', '../store']:
            with self.assertRaises(ValueError):T.libraries(parent,candidate,kind)
            with self.assertRaises(ValueError):G.source_names(kind)

    def test_store_policy_preserves_all_original_thresholds_and_freezes_verifier_dependencies(self):
        old=G.policy();new=G.policy('store');self.assertNotIn('candidate_kind',old)
        self.assertEqual(new.pop('candidate_kind'),'store');self.assertEqual(new,old)
        self.assertEqual(G.source_names(),G.SOURCES+[G.HELPER])
        names=G.source_names('store');self.assertEqual(len(names),len(set(names)))
        self.assertEqual(set(names)-set(G.source_names()),set(G.STORE_SOURCES))
        for name in G.STORE_SOURCES:self.assertTrue((S.ROOT/name).is_file())
        for name in ['eng/candidates/NativeLlvm.StorePaths.cs','eng/candidates/StorePathCandidateTests.cs','lib/Sharpest.Text/Utf8.sp',G.PREFIX+'store-paths.py']:
            self.assertIn(name,names)

    def test_store_prepare_requires_actual_compiler_replay_before_creating_preparation(self):
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp);parent=root/'parent';candidate=root/'candidate';candidate.mkdir();output=root/'output'
            (candidate/'origin.json').write_text(json.dumps(dict(prepared=str(parent),prepared_manifest_sha256='a'*64)))
            verifier=types.SimpleNamespace(verify=mock.Mock(side_effect=ValueError('actual compiler replay refused')))
            with mock.patch.object(G,'os',types.SimpleNamespace(name='nt')),mock.patch.object(G.O,'pinned'),mock.patch.object(S,'load',return_value=verifier):
                with self.assertRaisesRegex(ValueError,'actual compiler replay refused'):
                    G.prepare(parent,candidate,output,'a'*64,'b'*64,'store')
            verifier.verify.assert_called_once_with(candidate);self.assertFalse(output.exists())

    def test_scope_and_original_future_thresholds(self):
        p=G.policy();self.assertFalse(p['timed']);self.assertFalse(p['performance_acceptance']);self.assertFalse(p['production_change'])
        self.assertEqual(p['future_timing'],T.policy());self.assertEqual(p['controls'],G.O.policy())
        self.assertEqual(len(T.COMPARISONS),24);self.assertEqual(max((c['calls']+8)*4 for c in S.cases()),S.LIMIT)

    def test_complete_profiles_and_original_schedule(self):
        self.assertEqual(set(G.schedule()),{(i,p) for i in range(7) for p in G.O.PROFILES})
        self.assertEqual(len(G.schedule()),14)
        for i in range(7):
            self.assertEqual(T.schedule_check(list(T.sequence(i)))['windows'],9216)
            self.assertEqual(len(list(T.sequence(i,True))),1152)

    def test_same_path_roles(self):
        args=G.arguments(Path('in'),0,'check',Path('out'),'guarded')
        self.assertEqual(len(args),14);self.assertEqual(args[-1],'guarded')
        for i in [1,3,5,7]:self.assertEqual(args[i],args[i+1])
        self.assertEqual(len(set(args[1:9])),4)

    def test_shared_host_code_and_frozen_dependencies(self):
        G.host_contract(G.HERE)
        for name in G.O.SOURCES:self.assertIn('benchmarks/fastenshtein/execution-observer/'+name,G.SOURCES)
        for name in ['candidate-timing.py','timing.py','study.py']:self.assertIn(G.PREFIX+name,G.SOURCES)
        self.assertEqual(len(G.SOURCES),len(set(G.SOURCES)))

    def test_json_lengths_and_truncation(self):
        for data in [b'',struct.pack('<I',0),struct.pack('<I',100000),struct.pack('<I',2)+b'{']:
            with self.assertRaises(ValueError):G.object_record(io.BytesIO(data))

    def test_completion_suffix_is_bounded_and_complete(self):
        data=b'prefixENDSB273'+struct.pack('<IqQI',1152,123,15,2)+b'{}'
        self.assertTrue(G.completed_suffix(data))
        for bad in [data[:-1],data+b'\0',b'ENDSB273',b'prefix']:
            self.assertFalse(G.completed_suffix(bad))

    def test_guard_store_has_explicit_identity_complete_sources_and_original_thresholds(self):
        parent,candidate=Path('parent'),Path('candidate')
        self.assertEqual(T.libraries(parent,candidate,'guard-store'),T.libraries(parent,candidate,'store'))
        original=G.policy();composed=G.policy('guard-store')
        self.assertEqual(composed.pop('candidate_kind'),'guard-store');self.assertEqual(composed,original)
        names=G.source_names('guard-store');self.assertEqual(len(names),len(set(names)))
        self.assertEqual(set(names)-set(G.source_names('store')),set(G.GUARD_STORE_SOURCES))
        for name in G.GUARD_STORE_SOURCES:self.assertTrue((S.ROOT/name).is_file())
        self.assertEqual(G.CANDIDATE_VERIFIERS['guard-store'],'guard-store.py')
        for kind in ['guard_store','Guard-Store','../guard-store']:
            with self.assertRaises(ValueError):G.source_names(kind)
            with self.assertRaises(ValueError):T.libraries(parent,candidate,kind)

    def test_guard_store_preparation_requires_its_actual_compiler_replay(self):
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp);parent=root/'parent';candidate=root/'candidate';candidate.mkdir();output=root/'output'
            (candidate/'origin.json').write_text(json.dumps(dict(prepared=str(parent),prepared_manifest_sha256='a'*64)))
            verifier=types.SimpleNamespace(verify=mock.Mock(side_effect=ValueError('composed compiler replay refused')))
            with mock.patch.object(G,'os',types.SimpleNamespace(name='nt')),mock.patch.object(G.O,'pinned'),mock.patch.object(S,'load',return_value=verifier) as loader:
                with self.assertRaisesRegex(ValueError,'composed compiler replay refused'):
                    G.prepare(parent,candidate,output,'a'*64,'b'*64,'guard-store')
            loader.assert_called_once_with('guarded_compiler_candidate',G.HERE/'guard-store.py')
            verifier.verify.assert_called_once_with(candidate);self.assertFalse(output.exists())


class Streams(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup);self.folder=Path(self.tmp.name);self.path=self.folder/G.filename(0,'guarded')
        exports={n:256+16*i for i,n in enumerate(S.NAMES+[n+'_batch' for n in S.NAMES])}
        self.pe=types.SimpleNamespace(image=lambda p:([(256,4096)],exports))
        begin=datetime.datetime(2026,12,30,tzinfo=datetime.timezone.utc);end=begin+datetime.timedelta(seconds=30)
        self.launch=dict(index=0,profile='guarded',command=G.arguments(self.folder/'prepared/inputs',0,'check',self.path,'guarded'),pid=123,exit_code=0,
            started_utc=begin.isoformat(),completed_utc=end.isoformat(),elapsed_seconds=30.,qpc_before=1,qpc_after=300000000,frequency=10000000)
        self.created=int((begin.timestamp()+1+11644473600)*1e7)
        self.original=self.snap(10,False);self.applied=self.snap(20)
        modules=[]
        for i,name in enumerate(T.MODULES):
            base=0x200000+i*0x10000;module=dict(Base=base,Path=str(self.folder/'prepared/inputs'/(name+'.dll')),
                Scalars=[base+exports[n] for n in S.NAMES],Batches=[base+exports[n+'_batch'] for n in S.NAMES]);modules.extend([copy.deepcopy(module),copy.deepcopy(module)])
        self.meta=dict(Carrier='Native',Index=0,Testing=True,PID=123,TID=456,Creation=self.created,Frequency=10000000,Start=30,
            Affinity=4,PreviousAffinity=15,Warmups=0,Samples=2,LoadOrder=T.LOADS[0],Clr=[0,0,0],Host=str(self.folder/'prepared/inputs/host.exe'),
            HostBase=0x100000,Loops=[0x100100,0x100200],Output=0x800000,Modules=modules,
            Execution=dict(Profile='guarded',Original=self.original,Applied=self.applied))
        self.edit_before=lambda x:None;self.edit_after=lambda x:None;self.edit_restored=lambda x:None
        self.edit_row=lambda x:None;self.edit_result=lambda x:None

    def snap(self,qpc,active=True,ticks=0):
        return dict(qpc=[qpc,qpc+1],pid=123,tid=456,processor=[0,2],settings=dict(
            **{'class':0x8000 if active else 0x20},relative_priority=2 if active else 0,boost_disabled=1 if active else 0,
            affinity=dict(mask=4 if active else 15,group=0,reserved=[0,0,0]),process_mask=15,system_mask=15,groups=1),
            thread_times=[self.created,0xdeadbeef,0,ticks],process_times=[self.created,0xcafebabe,0,ticks],cycles=qpc*100)

    def write(self):
        stream=io.BytesIO()
        def obj(value):
            data=json.dumps(value).encode();stream.write(struct.pack('<I',len(data))+data)
        stream.write(b'SCANB273');obj(self.meta);last=30
        for ordinal,(ci,si,mi,ki) in enumerate(T.sequence(0,True)):
            calls=128;c=S.cases()[ci];before=self.snap(last+10,ticks=ordinal*312500);after=self.snap(last+14,ticks=ordinal*312500+156250)
            row=[ci,si,mi,ki,calls,last+12,last+13,156250,156250,2,2];result=[1,c['expected'],calls,*([0x5A5A5A5A]*8)]
            if ordinal==0:self.edit_before(before);self.edit_after(after);self.edit_row(row);self.edit_result(result)
            stream.write(T.ROW.pack(*row));stream.write(struct.pack('<IiI8i',*result));obj(before);obj(after);last+=20
        stream.write(b'ENDSB273');stream.write(struct.pack('<IqQ',1152,last+22,15))
        restored=self.snap(last+20,False,ticks=1152*312500);self.edit_restored(restored);obj(restored)
        self.path.write_bytes(stream.getvalue())

    def parse(self):return G.parse(self.path,self.launch,self.folder,0,'guarded',pe=self.pe)

    def reject(self,pattern=None):
        self.write()
        with self.assertRaisesRegex(ValueError,pattern or '.'):
            self.parse()

    def test_complete_stream_preserves_negative_gap_and_live_exit(self):
        self.write();r=self.parse();self.assertEqual((r['windows'],r['results'],r['snapshots']),(1152,147456,2307))
        self.assertTrue(r['settings_restored']);self.assertTrue(all(v['signed_wall_minus_thread_ms']<0 for v in r['rows']))
        self.assertTrue(all(v['observation_ms']>=v['wall_ms'] for v in r['rows']));self.assertTrue(G.completed_suffix(self.path.read_bytes()))

    def test_profile_and_thread_identity_rejection(self):
        self.edit_before=lambda x:x.update(tid=999);self.reject('identity')
        self.edit_before=lambda x:x['settings'].update(relative_priority=0);self.reject('requested settings')

    def test_boost_affinity_group_and_processor_rejection(self):
        for edit in [lambda x:x['settings'].update(boost_disabled=0),lambda x:x['settings']['affinity'].update(mask=12),
                     lambda x:x['settings'].update(groups=2),lambda x:x.update(processor=[0,3])]:
            self.edit_after=edit;self.reject()

    def test_overlapping_observation_rejected(self):
        self.edit_before=lambda x:x.update(qpc=[40,43]);self.reject('outside')
        self.edit_before=lambda x:None;self.edit_after=lambda x:x.update(qpc=[42,44]);self.reject('outside')

    def test_cpu_and_cycle_regression_rejected(self):
        self.edit_after=lambda x:x.update(cycles=1);self.reject('cycles')
        self.edit_after=lambda x:x['thread_times'].__setitem__(3,1)
        self.reject('CPU fields')

    def test_cpu_fields_cannot_hide_raw_counters(self):
        self.edit_row=lambda x:x.__setitem__(7,0);self.reject('CPU fields')

    def test_creation_and_snapshot_shape_rejected(self):
        self.edit_after=lambda x:x['thread_times'].__setitem__(0,self.created+1);self.reject('creation')
        self.edit_after=lambda x:x.pop('cycles');self.reject('snapshot fields')

    def test_actual_restoration_required(self):
        self.edit_restored=lambda x:x['settings'].update(boost_disabled=1);self.reject('restoration')
        self.edit_restored=lambda x:x.update(qpc=[1,2]);self.reject('brackets')

    def test_actual_results_count_and_every_guard(self):
        for offset in range(1,11):
            self.edit_result=lambda x,k=offset:x.__setitem__(k,0);self.reject('result|guards')

    def test_same_module_and_actual_export_addresses(self):
        self.meta['Modules'][1]['Path']='renamed.dll';self.reject('A/A')
        self.meta['Modules'][1]=copy.deepcopy(self.meta['Modules'][0]);self.meta['Modules'][1]['Scalars'][0]+=1;self.reject('A/A')
        self.meta['Modules'][1]=copy.deepcopy(self.meta['Modules'][0]);self.meta['Modules'][2]['Scalars'][0]+=1;self.meta['Modules'][3]=copy.deepcopy(self.meta['Modules'][2]);self.reject('export')

    def test_actual_launch_and_clr_rejected(self):
        self.launch['command'][-1]='normal';self.reject('invocation')
        self.launch['command'][-1]='guarded';self.meta['Clr']=[1,0,0];self.reject('Native carrier')

    def test_missing_truncated_and_extra_data_rejected(self):
        self.write();data=self.path.read_bytes()
        for bad in [data[:-1],data+b'\0',data[:200]]:
            self.path.write_bytes(bad)
            with self.assertRaises(ValueError):self.parse()

    def test_fixed_budget_and_order_rejected(self):
        self.edit_row=lambda x:x.__setitem__(4,127);self.reject('inventory')
        self.edit_row=lambda x:x.__setitem__(3,7-x[3]);self.reject('inventory')

    def test_check_allows_subtick_but_never_reverses_clock(self):
        self.edit_row=lambda x:x.__setitem__(6,x[5]);self.write();self.assertEqual(self.parse()['rows'][0]['wall_ms'],0.)
        self.edit_row=lambda x:x.__setitem__(6,x[5]-1);self.reject('clocks')


if __name__=='__main__':unittest.main()
