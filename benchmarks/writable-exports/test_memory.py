import datetime,unittest
from pathlib import Path
from unittest.mock import patch
import memory


def fixture(role='candidate'):
    root=Path('fixture').resolve();index=0
    dll='-' if role=='control' else str(root/'protocol/inputs'/('a.dll' if role=='a' else role+'.dll'))
    started=datetime.datetime(2026,1,1,tzinfo=datetime.timezone.utc)
    launch=dict(command=[str(root/'host.exe'),dll,str(root/'protocol/inputs/inputs.bin'),'0',role,str(root/f'0-{role}.json')],
        pid=123,exit_code=0,elapsed_seconds=1,started_utc=started.isoformat(),completed_utc=(started+datetime.timedelta(seconds=1)).isoformat())
    values=[] if role=='control' else [[i,s,c['result'],c['written'],c['error'],0,128] for s in range(6) for i,c in enumerate(memory.t.cases())]
    record=dict(Revision=1,Carrier='Native',ProcessIndex=0,Role=role,PID=123,TID=1,
        ProcessCreationFileTime=int((started.timestamp()+11644473600)*10000000),Host=str(root/'host.exe'),InputPath=str(root/'protocol/inputs/inputs.bin'),
        HostBase=1000,LoopEntry=1100,Binary=dll,ModuleBase=0 if role=='control' else 2000,Exports=[0,0] if role=='control' else [2100,2200],
        ClrModuleHandles=[0,0,0],InputUnchanged=True,PoolAndStateBytes=memory.policy()['pool_and_state_bytes'],
        MemoryApi='K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX',Values=values,StartQpc=1,EndQpc=10,
        Snapshots=[dict(Stage=stage,Qpc=i+2,PageFaultCount=i,WorkingSet=100+i,PeakWorkingSet=200+i,PrivateUsage=300+i,PeakCommit=400+i) for i,stage in enumerate(memory.STAGES)])
    return root,index,record,launch


class MemoryTests(unittest.TestCase):
    def check(self,record,launch,root):
        with patch.object(memory.t,'image',return_value=([(0,300)],dict(decode=100,encode=200))):
            memory.check_record(record,launch,0,record['Role'],root,root)

    def test_all_roles_keep_all_cases_and_fixed_process_inventory(self):
        rows=memory.schedule()
        self.assertEqual(len(rows),28)
        self.assertEqual({(r['index'],r['role']) for r in rows},{(i,r) for i in range(7) for r in memory.ROLES})
        self.assertEqual(memory.policy()['pool_and_state_bytes'],45386752)
        for role in memory.ROLES:
            root,_,record,launch=fixture(role);self.check(record,launch,root)

    def test_every_scalar_and_last_case_are_required(self):
        for field in range(2,7):
            root,_,record,launch=fixture();record['Values'][-1][field]+=1
            with self.subTest(field=field),self.assertRaisesRegex(ValueError,'Every memory call'):self.check(record,launch,root)
        for change in ['missing','duplicate']:
            root,_,record,launch=fixture()
            if change=='missing':record['Values'].pop()
            else:record['Values'][-1]=record['Values'][0]
            with self.subTest(change=change),self.assertRaises(ValueError):self.check(record,launch,root)

    def test_launch_dll_host_and_carrier_identity_are_checked(self):
        mutations=[('PID',2),('Carrier','CLR'),('ProcessIndex',7),('InputUnchanged',False),('ClrModuleHandles',[1,0,0]),
            ('LoopEntry',2000),('Exports',[2100,2201]),('PoolAndStateBytes',0),('Host','other'),('Binary','other')]
        for field,value in mutations:
            root,_,record,launch=fixture();record[field]=value
            with self.subTest(field=field),self.assertRaises(ValueError):self.check(record,launch,root)
        root,_,record,launch=fixture();launch['command'][-1]+='other'
        with self.assertRaises(ValueError):self.check(record,launch,root)

    def test_missing_reordered_negative_and_reset_peak_stages_are_rejected(self):
        for kind in ['missing','order','negative','clock','peak','current']:
            root,_,record,launch=fixture();snaps=record['Snapshots']
            if kind=='missing':snaps.pop()
            elif kind=='order':snaps[2],snaps[3]=snaps[3],snaps[2]
            elif kind=='negative':snaps[0]['PageFaultCount']=-1
            elif kind=='clock':snaps[1]['Qpc']=snaps[0]['Qpc']
            elif kind=='peak':snaps[-1]['PeakCommit']=400
            else:snaps[0]['PrivateUsage']=401
            with self.subTest(kind=kind),self.assertRaises(ValueError):self.check(record,launch,root)

    def test_control_cannot_claim_kernel_results_or_a_library(self):
        for field,value in [('Values',[[0]*7]),('ModuleBase',1),('Exports',[1,0]),('Binary','fake.dll')]:
            root,_,record,launch=fixture('control');record[field]=value
            with self.subTest(field=field),self.assertRaises(ValueError):self.check(record,launch,root)

    def test_final_snapshot_may_share_the_end_tick_but_cannot_pass_it(self):
        root,_,record,launch=fixture();record['EndQpc']=record['Snapshots'][-1]['Qpc']
        self.check(record,launch,root)
        record['EndQpc']-=1
        with self.assertRaisesRegex(ValueError,'Ordered memory snapshot clocks'):self.check(record,launch,root)

    def test_summaries_keep_signed_deltas_and_all_seven_observations(self):
        records=[]
        for role in memory.ROLES:
            for i in range(7):
                _,_,record,_=fixture(role)
                record['Snapshots'][5]['WorkingSet']=90-i
                records.append(record)
        report=memory.summarize(records)
        self.assertEqual(list(report['by_role']),['rust','candidate','a','control'])
        for role in memory.ROLES:
            self.assertEqual(report['by_role'][role]['AfterWork']['WorkingSet']['values'],[90-i for i in range(7)])
            self.assertEqual(report['within_process_deltas'][role]['work']['WorkingSet']['values'],[-14-i for i in range(7)])
            self.assertEqual(report['within_process_deltas'][role]['work']['WorkingSet']['median'],-17)


if __name__=='__main__':unittest.main()
