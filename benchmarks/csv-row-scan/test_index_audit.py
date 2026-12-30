import copy,datetime,importlib.util,itertools,json,math,tempfile,unittest
from pathlib import Path
def load(name,file):
    s=importlib.util.spec_from_file_location(name,Path(__file__).with_name(file));m=importlib.util.module_from_spec(s);s.loader.exec_module(m);return m
A=load('index_auditor','index-audit.py')
M=load('index_audited_protocol','index-timing.py')


class IndexAuditTests(unittest.TestCase):
    def test_independent_schedule_matches_all_native_contracts(self):
        for i in range(7):
            for checking in [True,False]:self.assertEqual(list(A.schedule(i,checking)),list(M.sequence(i,checking)))

    def test_interval_matches_all_823543_ordered_resamples(self):
        logs=[-.12,-.02,-.01,0,.01,.03,.19]
        values=sorted(math.exp(sum(logs[i] for i in sample)/7) for sample in itertools.product(range(7),repeat=7))
        tail=.05/396;actual=A.interval(logs)
        expected=(math.exp(sum(logs)/7),values[math.floor(tail*len(values))],values[math.ceil((1-tail)*len(values))-1])
        for a,b in zip(actual,expected):self.assertAlmostEqual(a,b,places=14)

    def test_complete_inventory_rejects_changes_and_extra_files(self):
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp);(root/'source').mkdir();file=root/'source/protocol.py';file.write_text('protocol',encoding='utf-8')
            (root/'manifest.json').write_text(json.dumps({'source/protocol.py':A.digest(file)}),encoding='utf-8');pin=A.digest(root/'manifest.json')
            A.inventory(root,pin);file.write_text('altered',encoding='utf-8')
            with self.assertRaises(ValueError):A.inventory(root,pin)
            file.write_text('protocol',encoding='utf-8');(root/'extra').write_text('extra',encoding='utf-8')
            with self.assertRaises(ValueError):A.inventory(root,pin)

    def test_snapshot_rejects_identity_settings_clock_and_cpu_mutations(self):
        start='2026-12-30T12:00:00+00:00';end='2026-12-30T12:00:10+00:00'
        created=int((datetime.datetime.fromisoformat(start).timestamp()+11644473600)*1e7)
        settings=dict(process_mask=255,system_mask=255,groups=1,affinity=dict(mask=4,group=0,reserved=[0,0,0]),
                      boost_disabled=1,relative_priority=2,**{'class':0x8000})
        original=dict(qpc=[10,20],pid=100,tid=200,processor=[0,2],settings=settings,
                      thread_times=[created,2**64-1,10,20],process_times=[created,234,30,40],cycles=100)
        launch=dict(pid=100,qpc_before=1,qpc_after=100,started_utc=start,completed_utc=end)
        after=copy.deepcopy(original);after['qpc']=[30,40];after['cycles']=200
        A.snapshot(after,original,original,launch,'guarded',original)
        for field,value in [('pid',101),('tid',201),('processor',[0,3]),('qpc',[19,40]),('cycles',99)]:
            wrong=copy.deepcopy(after);wrong[field]=value
            with self.assertRaises(ValueError):A.snapshot(wrong,original,original,launch,'guarded',original)
        for field in ['relative_priority','boost_disabled','class','process_mask']:
            wrong=copy.deepcopy(after);wrong['settings'][field]^=1
            with self.assertRaises(ValueError):A.snapshot(wrong,original,original,launch,'guarded',original)
        wrong=copy.deepcopy(after);wrong['thread_times'][2]=9
        with self.assertRaises(ValueError):A.snapshot(wrong,original,original,launch,'guarded',original)


if __name__=='__main__':unittest.main()
