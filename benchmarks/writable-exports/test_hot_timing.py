import datetime,json,math,struct,tempfile,unittest
from collections import Counter
from pathlib import Path
from unittest.mock import patch
import hot_timing as timing


class ProtocolTests(unittest.TestCase):
    def test_exact_input_names_allow_only_optional_host_symbols(self):
        names={'a.dll','b.dll','candidate.dll','rust.dll','host.exe','inputs.bin'}
        timing.check_input_names(names);timing.check_input_names(names|{'host.pdb'})
        for bad in [names-{'host.exe'},names|{'unexpected.dll'},names|{'other.pdb'},names|{'host.pdb','other.pdb'}]:
            with self.assertRaises(ValueError):timing.check_input_names(bad)

    def test_inventory_and_all_capacity_outcomes(self):
        rows=timing.cases()
        self.assertEqual(len(rows),50)
        self.assertEqual(Counter(c['result'] for c in rows),{1:34,0:16})
        self.assertEqual(sum(c['shortage'] for c in rows),8)
        self.assertEqual(sum(c['error']>=0 for c in rows),8)
        self.assertEqual(rows[16]['name'],'empty-decode')
        self.assertEqual(rows[41]['name'],'tiny-33-encode')
        for c in rows:
            raw=bytes.fromhex(c['source']);width=2 if c['kind']==0 else 1
            converted,error=timing.oracle(c['kind'],raw)
            self.assertEqual((converted.hex(),error),(c['output'],c['error']))
            count=len(converted)//width
            self.assertEqual(c['capacity'],count-1 if c['shortage'] else count)
            self.assertEqual(c['written'],count if c['result'] else 0)
            self.assertEqual(c['stride'],(32+c['capacity']*width+3)&~3)
            self.assertLessEqual(c['calls']*12+c['stride']*64,64*1024*1024)
            self.assertGreaterEqual(c['calls'],128)
            self.assertLessEqual(c['calls'],4194304)
            if c['name'].startswith('tiny-'):self.assertEqual(c['calls'],4194304)

    def test_strict_oracle_offsets_and_embedded_nuls(self):
        self.assertEqual(timing.oracle(0,b'A\xff'),(b'',1))
        self.assertEqual(timing.oracle(1,b'A\0\0\xd8'),(b'',1))
        self.assertEqual(timing.oracle(0,'中\0😀'.encode()),('中\0😀'.encode('utf-16-le'),-1))
        self.assertEqual(timing.oracle(1,'😀\0中'.encode('utf-16-le')),('😀\0中'.encode(),-1))

    def test_bundle_contains_every_complete_array_and_element_count(self):
        data=timing.bundle();self.assertEqual(struct.unpack_from('<ii',data),(0x00890004,50));at=8
        for c in timing.cases():
            kind,error,n,m,capacity,calls=struct.unpack_from('<iiiiii',data,at);at+=24
            source=bytes.fromhex(c['source']);output=bytes.fromhex(c['output'])
            self.assertEqual((kind,error,capacity,calls),(c['kind'],c['error'],c['capacity'],c['calls']))
            self.assertEqual((n*(1 if kind==0 else 2),m*(2 if kind==0 else 1)),(len(source),len(output)))
            self.assertEqual(data[at:at+len(source)],source);at+=len(source)
            self.assertEqual(data[at:at+len(output)],output);at+=len(output)
        self.assertEqual(at,len(data))

    def test_exact_mirrored_sequence_and_full_inventory(self):
        for process in range(7):
            rows=list(timing.sequence(process))
            self.assertEqual(len(rows),2400)
            self.assertEqual(len(set(rows)),2400)
            self.assertEqual(Counter(c for c,_,_ in rows),dict.fromkeys(range(50),48))
            for at in range(0,len(rows),8):
                first,second=rows[at:at+4],rows[at+4:at+8]
                self.assertEqual([r[2] for r in first],list(reversed([r[2] for r in second])))
                self.assertEqual({r[1] for r in first},{first[0][1]})
                self.assertEqual({r[1] for r in second},{first[0][1]+1})
                self.assertEqual({r[0] for r in first+second},{first[0][0]})
        self.assertNotEqual(list(timing.sequence(0)),list(timing.sequence(1)))

    def test_every_process_case_has_balanced_positions_and_adjacencies(self):
        forward=Counter()
        for index in range(7):
            rows=list(timing.sequence(index));checked=timing.check_schedule(rows)
            self.assertEqual(checked['windows'],2400)
            self.assertEqual(checked['case_positions'],[[[3]*4 for _ in range(4)] for _ in range(50)])
            self.assertEqual(checked['case_adjacencies'],[[[0 if a==b else 3 for b in range(4)] for a in range(4)] for _ in range(50)])
            for at in range(0,len(rows),8):forward[tuple(r[2] for r in rows[at:at+4])]+=1
        self.assertEqual(len(forward),24)
        self.assertEqual(sum(forward.values()),2100)
        self.assertEqual(timing.policy()['revision'],4)
        self.assertEqual(timing.STREAM_MAGIC,b'UTFHR220')

    def test_complete_mirrored_but_unbalanced_schedule_is_rejected(self):
        original=list(timing.sequence(0))
        # Swapping both mirrored roles preserves the complete inventory and
        # mirroring but destroys per-case position balance.
        for mutation in ['inventory','mirror','distinct','position']:
            rows=original.copy()
            if mutation=='inventory':rows.pop()
            elif mutation=='mirror':rows[0],rows[1]=rows[1],rows[0]
            else:
                case=rows[0][0];pair=rows[0][1]//2
                if mutation=='distinct':replacement=timing.role_orders(0,case)[(pair+1)%6]
                else:
                    replacement=list(timing.role_orders(0,case)[pair]);replacement[0],replacement[1]=replacement[1],replacement[0]
                for i,side in enumerate([*replacement,*replacement[::-1]]):rows[i]=(case,pair*2+i//4,side)
            with self.subTest(mutation=mutation),self.assertRaises(ValueError):timing.check_schedule(rows)
        for index in [-1,7]:
            with self.assertRaises(ValueError):list(timing.sequence(index))

    def test_weighted_process_bootstrap_and_constant_ratio(self):
        self.assertEqual(len(timing.weights()),1716)
        self.assertEqual(sum(weight for _,weight in timing.weights()),7**7)
        self.assertTrue(all(sum(p)==7 and len(p)==7 and weight>0 for p,weight in timing.weights()))
        for ratio in [0.5,1,2]:
            result=timing.bounds([math.log(ratio)]*7)
            for key in ['ratio','lower','upper']:self.assertAlmostEqual(result[key],ratio)
        for invalid in [[],[0]*6,[0]*6+[float('nan')]]:
            with self.assertRaises(ValueError):timing.bounds(invalid)

    def test_aggregate_membership_and_fixed_primary(self):
        # Fixed independent role ratios exercise all four comparison families.
        one={(i,s,k):timing.cases()[i]['calls']*([1,1,.75,.5][k])*1e-8
            for i in range(50) for s in range(12) for k in range(4)}
        result=timing.summarize([one]*7)
        self.assertEqual(timing.policy()['primary'],'candidate/rust')
        self.assertEqual(timing.policy()['family'],55)
        for comparison,ratio in [('b/a',1),('candidate/a',.75),('candidate/rust',1.5),('a/rust',2)]:
            self.assertEqual(len(result[comparison]['cases']),50)
            self.assertEqual(set(result[comparison]['aggregates']),{'all','success','failure','decode','encode'})
            for row in result[comparison]['cases']+list(result[comparison]['aggregates'].values()):
                for key in ['ratio','lower','upper']:self.assertAlmostEqual(row[key],ratio)

    def test_parser_rejects_semantic_damage_after_valid_native_shape(self):
        # A synthetic stream isolates parser checks; actual DLL runs are separate controls.
        with tempfile.TemporaryDirectory() as temporary:
            folder=Path(temporary);inputs=folder/'inputs';path=folder/'check-0.bin'
            begin=datetime.datetime(2026,12,28,tzinfo=datetime.timezone.utc)
            command=[str(inputs/'host.exe'),*[str(inputs/(s+'.dll')) for s in timing.SIDES],str(inputs/'inputs.bin'),'0','check',str(path)]
            launch=dict(index=0,command=command,exit_code=0,pid=123,started_utc=begin.isoformat(),
                completed_utc=(begin+datetime.timedelta(seconds=1)).isoformat(),elapsed_seconds=1)
            meta=dict(Carrier='Native',Mode='check',ProcessIndex=0,LoadOrder=timing.ORDERS[0],Warmups=0,Samples=12,PID=123,TID=1,
                ProcessCreationFileTime=int((begin.timestamp()+11644473600)*10000000),AffinityMask=4,PreviousAffinityMask=65535,RingSlots=64,
                ClrModuleHandles=[0,0,0],Frequency=1000000,StartQpc=1000,Host=command[0],HostBase=0x40000,LoopEntry=0x40300,
                Modules=[dict(Name=s,Base=(i+1)*0x10000,Path=str(inputs/(s+'.dll')),Exports=[(i+1)*0x10000+0x100,(i+1)*0x10000+0x200]) for i,s in enumerate(timing.SIDES)])
            raw=json.dumps(meta).encode();data=bytearray(timing.STREAM_MAGIC+struct.pack('<I',len(raw))+raw);offsets=[]
            for i,(case,sample,side) in enumerate(timing.sequence(0)):
                c=timing.cases()[case];offsets.append(len(data))
                data+=timing.ROW.pack(case,sample,side,128,1001+2*i,1002+2*i,0,0,2,2)
                data+=struct.pack('<I',1)+timing.RUN.pack(c['result'],c['written'],c['error'],0,128)
            data+=b'UTFBFEND'+struct.pack('<Iq',2400,6000)
            with patch.object(timing,'image',return_value=([(0x100,0x1000)],{'decode':0x100,'encode':0x200})):
                path.write_bytes(data);result=timing.parse_process(path,launch,inputs,0,True)
                self.assertEqual((result['total'],len(result['times'])),(307200,2400))
                at=offsets[0]
                changes=[(at,49),(at+4,1),(at+8,4),(at+12,4),(at+48,3),
                    (at+timing.ROW.size,0),(at+timing.ROW.size+4,17),
                    (at+timing.ROW.size+8,17),(at+timing.ROW.size+12,17),
                    (at+timing.ROW.size+16,8),(at+timing.ROW.size+20,4)]
                for position,value in changes:
                    with self.subTest(position=position):
                        bad=bytearray(data);struct.pack_into('<i',bad,position,value);path.write_bytes(bad)
                        with self.assertRaises((ValueError,struct.error)):timing.parse_process(path,launch,inputs,0,True)
                for bad in [data[:-1],data+b'x',b'UTFHR210'+data[8:]]:
                    path.write_bytes(bad)
                    with self.assertRaises((ValueError,struct.error)):timing.parse_process(path,launch,inputs,0,True)

    def test_inventory_rejects_changed_missing_and_extra_files(self):
        with tempfile.TemporaryDirectory() as temporary:
            folder=Path(temporary);entry=folder/'data';entry.write_bytes(b'complete')
            timing.save(folder/'manifest.json',timing.inventory(folder));timing.check_inventory(folder)
            entry.write_bytes(b'damaged')
            with self.assertRaises(ValueError):timing.check_inventory(folder)
            entry.unlink()
            with self.assertRaises(ValueError):timing.check_inventory(folder)
            entry.write_bytes(b'complete');(folder/'extra').write_bytes(b'x')
            with self.assertRaises(ValueError):timing.check_inventory(folder)

    def test_adoption_requires_calibration_and_every_predeclared_gate(self):
        families={name:dict(cases=[dict(name='case',upper=1.0)],aggregates={'all':dict(upper=.98),'decode':dict(upper=.95)}) for name in ['candidate/a','candidate/rust']}
        families['candidate/rust']['aggregates']['all']['upper']=1.10
        self.assertEqual(timing.adoption_failures(True,families),[])
        self.assertEqual(timing.adoption_failures(False,families),['A/A qualification'])
        for comparison,aggregate in [('candidate/a','all'),('candidate/a','decode'),('candidate/rust','all')]:
            value=families[comparison]['aggregates'][aggregate];original=value['upper'];value['upper']+=.0001
            self.assertEqual(timing.adoption_failures(True,families),[comparison+' '+aggregate]);value['upper']=original
        families['candidate/a']['cases'][0]['upper']=1.0501
        self.assertEqual(timing.adoption_failures(True,families),['candidate/a case'])

    def test_fixed_ring_budget_changes_no_input_or_capacity(self):
        import timing as streaming
        keys=['name','kind','source','output','error','capacity','stride','result','written','shortage']
        for old,new in zip(streaming.cases(),timing.cases()):
            self.assertEqual({key:old[key] for key in keys},{key:new[key] for key in keys})
            self.assertEqual(new['calls']%64,0)
        self.assertEqual(timing.policy()['ring_slots'],64)
        self.assertIn('NOT checked',timing.policy()['storage'])


if __name__=='__main__':unittest.main()
