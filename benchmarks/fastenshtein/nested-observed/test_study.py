import copy
import datetime
import io
import json
from pathlib import Path
import re
import struct
import unittest
from unittest.mock import patch

import protocol
S = protocol.P
OLD = S.NATIVE.load('fixed_contract_tests', S.ROOT/'benchmarks/fastenshtein/nested-fixed/test_study.py')


class FixedContracts(OLD.NestedCleanupTests):
    def test_complete_value_destination_exists_before_external_host_starts(self):
        # Resource helpers retain their own immutable module globals.
        with S.__dict__['tempfile'].TemporaryDirectory() as name:
            folder=Path(name)
            (folder/'probe/release').mkdir(parents=True)
            (folder/'probe/release/before.dll').write_bytes(self.pe_fixture())
            def first_host(_folder,args,_log):
                self.assertTrue(Path(args[-1]).parent.is_dir())
                raise RuntimeError('first external call reached')
            with patch.object(S.FIXED.NATIVE,'command',side_effect=first_host):
                with self.assertRaisesRegex(RuntimeError,'first external call reached'):
                    S.prepare_fixed(folder)


def fixture():
    launch_start=datetime.datetime(2026,12,29,tzinfo=datetime.timezone.utc)
    created=int((launch_start.timestamp()+11644473600)*10000000)+1000
    launch=dict(pid=77,started_utc=launch_start.isoformat(),completed_utc=(launch_start+datetime.timedelta(hours=1)).isoformat())
    recorded=Path('C:/observed-test')
    cases=[dict(Calls=48,Expected=i) for i in range(46)]
    config={'class':0x8000,'relative_priority':2,'boost_disabled':1,'affinity':dict(mask=4,group=0,reserved=[0,0,0]),
            'process_mask':15,'system_mask':15,'groups':1}
    original=copy.deepcopy(config)
    original.update({'class':0x20,'relative_priority':0,'boost_disabled':0})
    original['affinity']['mask']=15
    def snap(tick,configuration=None,cpu=None):
        if cpu is None:
            cpu=tick*10
        cfg=copy.deepcopy(config if configuration is None else configuration)
        return dict(qpc=[tick,tick+1],pid=77,tid=88,processor=[0,2],settings=cfg,
                    thread_times=[created+1,2**64-1,0,cpu],process_times=[created,17,0,cpu],cycles=tick*100)
    meta=dict(Carrier='Native',Mode='smoke',ProcessIndex=0,Warmups=1,Samples=1,Epochs=1,SamplesPerEpoch=1,
              ChunksPerSide=48,PID=77,TID=88,ProcessCreationFileTime=created,AffinityMask=4,PreviousAffinityMask=15,
              ClrModuleHandles=[0]*3,Frequency=1000000,StartQpc=6,OutputCapacity=48,
              OutputBuffers=[0x100000+i*0x10000 for i in range(5)],Host=str(recorded/'inputs/host.exe'),
              HostBase=0x400000,LoopEntry=0x401010,Profile='guarded',Original=snap(1,original),Applied=snap(3))
    epoch=dict(Epoch=0,LoadOrder=list(range(5)),StartQpc=14,BeforeLoad=snap(8),AfterWarmup=snap(11),
               Modules=[dict(Name=s,Base=S.PE.BASES[i],Export=S.PE.BASES[i]+0x1000,
                       Path=str(S.fixed_path(recorded/'inputs',i,s))) for i,s in enumerate(S.SIDES)])
    out=io.BytesIO()
    at={}
    def rec(name,value):
        at[name]=out.tell()
        data=json.dumps(value).encode()
        out.write(struct.pack('<I',len(data))+data)
    out.write(b'FSCH248A')
    rec('meta',meta)
    rec('epoch',epoch)
    tick=20
    for ordinal,(case,sample) in enumerate(S.groups(0,1)):
        before=snap(tick)
        begin=tick+3
        duration=sum(3+100+side for side,_,_,_ in S.chunks(0,case,sample,48))
        finish=begin+duration
        after=snap(finish+3)
        tc=duration*10+10000
        # Accounted CPU can exceed wall; snapshots conservatively enclose it.
        before['thread_times'][3]=before['process_times'][3]=tick*20
        after['thread_times'][3]=after['process_times'][3]=(finish+3)*20
        if ordinal==0:
            at['group']=out.tell()
        out.write(S.GROUP.pack(case,sample,begin,finish,tc,tc,2,2))
        if ordinal==0:
            at['chunk']=out.tell()
        for side,offset,count,slot in S.chunks(0,case,sample,48):
            out.write(S.CHUNK.pack(side,offset,count,slot,3,100+side))
        if ordinal==0:
            at['output']=out.tell()
        for _ in range(5):
            out.write(struct.pack('<IiI',1,cases[case]['Expected'],48))
        rec('observation' if ordinal==0 else f'observation-{ordinal}',dict(Case=case,Sample=sample,Start=before,End=after))
        tick=finish+10
    closed=dict(Epoch=0,CompletedQpc=tick+4,UnloadedHandles=[0]*5,ClrModuleHandles=[0]*3,AfterUnload=snap(tick,cpu=tick*20))
    rec('closure',closed)
    rec('restore',dict(Restored=snap(tick+6,original,cpu=(tick+6)*20)))
    at['footer']=out.tell()
    out.write(b'FSCHEND!'+struct.pack('<IIq',46,11040,tick+10))
    return out.getvalue(),at,cases,recorded,launch


class ObservedRecordTests(unittest.TestCase):
    def setUp(self):
        self.data,self.at,self.cases,self.recorded,self.launch=fixture()

    def parse(self,data=None):
        return S.parse_process(io.BytesIO(self.data if data is None else data),0,self.launch,self.cases,self.recorded,
                               {s:dict(RVA=0x1000) for s in S.SIDES},[(0x1000,0x2000)],smoke=True)

    def changed(self,name,mutate):
        at=self.at[name]
        size=struct.unpack_from('<I',self.data,at)[0]
        value=json.loads(self.data[at+4:at+4+size])
        mutate(value)
        raw=json.dumps(value).encode()
        return self.data[:at]+struct.pack('<I',len(raw))+raw+self.data[at+4+size:]

    def test_complete_records_and_all_wall_services_preserved(self):
        row=self.parse()
        self.assertEqual((46,11040,11040),(len(row['group_accounting']),row['chunks'],row['outputs']))
        self.assertTrue(all(r['signed_wall_minus_thread_ms']<0 for r in row['group_accounting']))
        self.assertEqual(1,len(row['phase_accounting']))
        self.assertEqual(15,row['restored']['settings']['affinity']['mask'])
        self.assertEqual({(c,0,s) for c in range(46) for s in range(5)},set(row['times']))
        for case in range(46):
            for side in range(5):
                self.assertEqual(48*(100+side),row['times'][case,0,side])

    def test_nonzero_live_exit_fields_are_uninterpreted(self):
        self.assertEqual(2**64-1,self.parse()['metadata']['Original']['thread_times'][1])

    def test_wrong_original_or_active_policy_rejected(self):
        for key,value in [('class',0x20),('relative_priority',0),('boost_disabled',0)]:
            with self.subTest(key=key),self.assertRaises(ValueError):
                self.parse(self.changed('meta',lambda x:x['Applied']['settings'].update({key:value})))
        with self.assertRaises(ValueError):
            self.parse(self.changed('meta',lambda x:x.update(PreviousAffinityMask=4)))

    def test_observation_pid_affinity_and_cpu_rejected(self):
        for change in [lambda x:x['Start'].update(pid=99),
                       lambda x:x['Start']['settings']['affinity'].update(mask=8),
                       lambda x:x['Start'].update(processor=[0,3])]:
            with self.subTest(change=change),self.assertRaises(ValueError):
                self.parse(self.changed('observation',change))

    def test_snapshots_must_be_outside_timed_chunks(self):
        begin,finish=struct.unpack_from('<qq',self.data,self.at['group']+8)
        for field,clock in [('Start',[begin,begin+1]),('End',[finish-1,finish])]:
            with self.subTest(field=field),self.assertRaises(ValueError):
                self.parse(self.changed('observation',lambda x:x[field].update(qpc=clock)))

    def test_observations_cannot_be_rebound_to_other_case_or_sample(self):
        for change in [dict(Case=999),dict(Sample=1)]:
            with self.assertRaises(ValueError):
                self.parse(self.changed('observation',lambda x:x.update(change)))

    def test_decreasing_counters_and_cycles_rejected(self):
        for change in [lambda x:x['End'].update(cycles=0),
                       lambda x:x['End']['thread_times'].__setitem__(3,0),
                       lambda x:x['Start']['process_times'].__setitem__(0,0)]:
            with self.assertRaises(ValueError):
                self.parse(self.changed('observation',change))

    def test_phase_warmup_unload_and_actual_restore_required(self):
        changes=[('epoch',lambda x:x['BeforeLoad']['settings'].update(boost_disabled=0)),
                 ('epoch',lambda x:x['AfterWarmup'].update(qpc=[99,100])),
                 ('closure',lambda x:x['AfterUnload'].update(cycles=0)),
                 ('closure',lambda x:x.update(UnloadedHandles=[1,0,0,0,0])),
                 ('restore',lambda x:x['Restored']['settings'].update(boost_disabled=1)),
                 ('restore',lambda x:x['Restored']['settings']['affinity'].update(mask=4))]
        for name,change in changes:
            with self.subTest(name=name),self.assertRaises(ValueError):
                self.parse(self.changed(name,change))

    def test_actual_fixed_addresses_and_disjoint_buffers_required(self):
        def shifted(x):
            x['Modules'][0]['Base']+=65536
            x['Modules'][0]['Export']+=65536
        for name,change in [('epoch',shifted),('meta',lambda x:x['OutputBuffers'].__setitem__(1,x['OutputBuffers'][0]))]:
            with self.assertRaises(ValueError):
                self.parse(self.changed(name,change))

    def test_corrupted_order_duration_outputs_and_truncation_rejected(self):
        for at,fmt,value in [(self.at['chunk'],'<i',99),(self.at['chunk']+24,'<q',-1),
                             (self.at['output']+4,'<i',999),(self.at['output']+8,'<I',47)]:
            data=bytearray(self.data)
            struct.pack_into(fmt,data,at,value)
            with self.subTest(at=at),self.assertRaises(ValueError):
                self.parse(data)
        for data in [self.data[:3],self.data[:-1],self.data+b'x',self.data[:self.at['restore']]+self.data[self.at['footer']:]]:
            with self.assertRaises((ValueError,UnicodeDecodeError,json.JSONDecodeError)):
                self.parse(data)

    def test_current_compiler_and_native_timing_schedule_are_explicit(self):
        self.assertEqual('aa804f086de0218bf4f32873426deda36cadba30652facd640939f9bc6d1075d',S.NATIVE.BEFORE)
        host=(S.ROOT/'benchmarks/fastenshtein/nested-observed/host.rs').read_text(encoding='utf-8')
        self.assertIn('FSCH248A',host)
        self.assertIn('ORDERS[(sample*24+pair+case+index)%60]',host)
        self.assertLess(host.index('let group_start=observed()'),host.index('let begin=clock()'))
        self.assertGreater(host.index('let group_end=observed()'),host.index('let finish=clock()'))
        self.assertLess(host.index('guard.finish()'),host.index('file.write_all(b"FSCHEND!")'))
        self.assertEqual(S.FIXED.AGGREGATES,S.AGGREGATES)
        self.assertEqual(S.FIXED.policy()['statistic'],S.policy()['statistic'])
        self.assertEqual(S.FIXED.policy()['qualification'],S.policy()['qualification'])
        self.assertEqual(S.FIXED.policy()['protection'],S.policy()['protection'])

    def test_failed_known_controls_block_preparation_before_output(self):
        for change in [dict(controls_passed=False),dict(valid_records=41),dict(eligible=True),dict(adopted=True)]:
            row=dict(controls_passed=True,valid_records=42,eligible=False,adopted=False)
            row.update(change)
            with patch.object(S.OBSERVE,'verify',return_value=row),patch.object(S,'freeze') as freeze:
                with self.assertRaises(ValueError):
                    S.prepare(None,None,None,None,None)
                freeze.assert_not_called()

    def test_shared_fixed_resources_do_not_mutate_historical_cli_pin(self):
        self.assertEqual('7412d865abe299746dae5ab170a6580060df0338a90d9829be2f375ad30cd934',S.FIXED.NATIVE.BEFORE)
        self.assertNotEqual(S.NATIVE.BEFORE,S.FIXED.NATIVE.BEFORE)
        self.assertEqual(S.FIXED.NATIVE.REFERENCE,S.NATIVE.REFERENCE)


if __name__=='__main__':
    unittest.main()

