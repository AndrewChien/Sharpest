import datetime,unittest
from pathlib import Path
import memory as s

class MemoryTests(unittest.TestCase):
    def record(self,role='sharpest'):
        root=Path('G:/memory-fixture');row=dict(case=0,index=0,role=role);c=s.cases()[0]
        args=[str(root/'prepared/host.exe'),'-' if role=='control' else str(root/'prepared/release'/(role+'.dll')),
            str(root/'prepared/tasks/00.bin'),'0','0',role,str(root/'records'/('00-0-'+role+'.json'))]
        begin=datetime.datetime(2026,12,29,tzinfo=datetime.timezone.utc)
        launch=dict(command=args,pid=123,exit_code=0,elapsed_seconds=1,started_utc=begin.isoformat(),completed_utc=(begin+datetime.timedelta(seconds=1)).isoformat())
        snaps=[dict(Stage=stage,Qpc=[10+i,10+i],WorkingSet=8192,PeakWorkingSet=8192,PrivateUsage=4096,PeakCommit=4096,PageFaultCount=i) for i,stage in enumerate(s.STAGES)]
        r=dict(Revision=1,Carrier='Native',Case=0,ProcessIndex=0,Role=role,PID=123,TID=456,
            ProcessCreationFileTime=int((begin.timestamp()+11644473600)*10000000),Host=args[0],HostBase=65536,LoopEntry=69632,
            Binary=args[1],ModuleBase=0 if role=='control' else 131072,Export=0 if role=='control' else 135168,
            InputPath=args[2],InputBytes=28,InputFileCapacityBytes=28,ScalarParameterBytes=24,OriginalTimingCalls=c['Calls'],
            InputUnchanged=True,Unloaded=True,StartQpc=10,EndQpc=15,ClrModuleHandles=[0,0,0],
            MemoryApi='K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX',Values=[~c['Expected'] if role=='control' else c['Expected']]*40,Snapshots=snaps)
        images={role:dict(ranges=[[4096,8192]],exports={name:4096+i*16 for i,name in enumerate(s.P.NAMES)}) for role in ['host','sharpest','rust']}
        return r,launch,row,c,root,images
    def test_actual_and_empty_records_accept_equal_clock_boundaries(self):
        for role in s.ROLES:s.check_record(*self.record(role))
    def test_record_identity_results_storage_and_counters_are_checked(self):
        changes=[lambda r:r.update(Case=1),lambda r:r.update(Role='rust'),lambda r:r.update(PID=124),
            lambda r:r.update(ProcessCreationFileTime=1),lambda r:r.update(ClrModuleHandles=[1,0,0]),
            lambda r:r.update(InputUnchanged=False),lambda r:r.update(Unloaded=False),lambda r:r.update(InputBytes=0),
            lambda r:r.update(ScalarParameterBytes=0),lambda r:r.update(Export=r['Export']+1),lambda r:r.update(LoopEntry=r['HostBase']),
            lambda r:r['Values'].__setitem__(0,1),lambda r:r.update(Values=r['Values'][:-1]),
            lambda r:r['Snapshots'][1].update(Stage='AfterLoad'),lambda r:r['Snapshots'][1].update(Qpc=[9,11]),
            lambda r:r['Snapshots'][1].update(Qpc=[12,11]),lambda r:r.update(EndQpc=14),
            lambda r:r['Snapshots'][1].update(PrivateUsage=-1),lambda r:r['Snapshots'][1].update(WorkingSet=True),
            lambda r:r['Snapshots'][1].update(PeakWorkingSet=4096),lambda r:r['Snapshots'][1].update(PeakCommit=2048),
            lambda r:r['Snapshots'][2].update(PageFaultCount=0)]
        for i,change in enumerate(changes):
            args=self.record();change(args[0])
            with self.subTest(i=i),self.assertRaises(ValueError):s.check_record(*args)
    def test_control_cannot_load_or_produce_results(self):
        for key,value in [('ModuleBase',65536),('Export',4096),('Values',[0]*40)]:
            args=self.record('control');args[0][key]=value
            with self.subTest(key=key),self.assertRaises(ValueError):s.check_record(*args)
    def test_launch_arguments_and_status_are_checked(self):
        for key,value in [('command',[]),('exit_code',1),('pid',124),('elapsed_seconds',0)]:
            args=self.record();args[1][key]=value
            with self.subTest(key=key),self.assertRaises(ValueError):s.check_record(*args)
    def test_all_timing_tasks_and_three_roles_have_seven_processes(self):
        from collections import Counter
        import study
        self.assertEqual([{k:v for k,v in c.items() if k!='Group'} for c in study.cases()],s.cases())
        rows=s.schedule();self.assertEqual(672,len(rows));self.assertEqual(672,len({tuple(r.values()) for r in rows}))
        self.assertEqual({(c,r):7 for c in range(32) for r in s.ROLES},dict(Counter((r['case'],r['role']) for r in rows)))
    def test_frozen_sources_include_dynamic_probe_dependencies(self):
        self.assertIn('benchmarks/list-insert/codegen.py',s.SOURCES)
    def test_summary_preserves_every_value_and_signed_difference(self):
        records=[]
        for row in s.schedule():
            r=self.record(row['role'])[0];r.update(Case=row['case'],ProcessIndex=row['index'])
            for snap in r['Snapshots']:snap['WorkingSet']=5000+row['index']+(1 if row['role']=='rust' else 0)
            records.append(r)
        report=s.summarize(records);self.assertEqual(32,len(report))
        for task in report:
            self.assertEqual([-1]*7,task['sharpest_minus_rust']['AfterWork']['WorkingSet']['values'])
            self.assertEqual(list(range(5000,5007)),task['by_role']['sharpest']['AfterWork']['WorkingSet']['values'])
    def test_busy_nodes_and_other_build_tools_are_rejected(self):
        node=dict(Id=1,Created='same',CPU100ns=10,NodeFlag=True);s.check_tools([node],[node])
        for changed in [dict(node,CPU100ns=11),dict(node,Id=2),dict(node,NodeFlag=False)]:
            with self.subTest(changed=changed),self.assertRaises(ValueError):s.check_tools([node],[changed])
        s.check_tools([],[])

if __name__=='__main__':unittest.main()
