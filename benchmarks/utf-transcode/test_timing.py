"""Model checks; optionally reject corrupted copies of an actual timing directory."""
import gzip,importlib.util,json,math,shutil,struct,subprocess,sys,tempfile,unittest
from collections import Counter
from pathlib import Path
sys.dont_write_bytecode=True
spec=importlib.util.spec_from_file_location('transcode_timing',Path(__file__).with_name('timing.py'))
T=importlib.util.module_from_spec(spec);spec.loader.exec_module(T)


class TimingModelTests(unittest.TestCase):
    def test_exact_resampling_and_constant_ratios(self):
        weights=list(T.PE.REFERENCE.weights())
        self.assertEqual(1716,len(weights));self.assertEqual(7**7,sum(w for _,w in weights))
        for value in [1,2]:
            row=T.bounds([math.log(value)]*7)
            for name in ['ratio','lower','upper']:self.assertAlmostEqual(value,row[name])

    def test_all_mirrored_samples_in_each_process(self):
        for process in range(7):
            rows=list(T.sequence(process));self.assertEqual(624,len(rows))
            self.assertEqual(Counter((c,s,k) for c in range(26) for s in range(12) for k in range(2)),Counter(rows))
            for at in range(0,len(rows),4):
                a,b,c,d=rows[at:at+4]
                self.assertEqual((a[0],a[1]+1,a[2]),d)
                self.assertEqual((b[0],b[1]+1,b[2]),c)

    def test_complete_binary_case_reconstruction(self):
        blob=T.bundle();magic,count=struct.unpack_from('<ii',blob);self.assertEqual((0x00870001,26),(magic,count));at=8
        for row in T.cases():
            kind,error,n,m,calls=struct.unpack_from('<iiiii',blob,at);at+=20
            width=1 if kind==0 else 2;size=n*width;output_size=m*(3-width)
            source=blob[at:at+size];at+=size;output=blob[at:at+output_size];at+=output_size
            self.assertEqual((row['kind'],row['error'],row['calls']),(kind,error,calls))
            self.assertEqual(bytes.fromhex(row['source']),source);self.assertEqual(bytes.fromhex(row['output']),output)
            try:expected=source.decode('utf-8' if kind==0 else 'utf-16-le').encode('utf-16-le' if kind==0 else 'utf-8');offset=-1
            except UnicodeDecodeError as e:expected=b'';offset=e.start//width
            self.assertEqual((offset,expected),(error,output))
        self.assertEqual(len(blob),at)


def corruption_controls(folder):
    # Each control starts from the complete actual evidence; the source directory is never edited.
    def raw_change(path,offset,value):
        raw=bytearray(gzip.decompress(path.read_bytes()));size=struct.unpack_from('<I',raw,8)[0];row=12+size
        struct.pack_into('<i',raw,row+offset,value);path.write_bytes(gzip.compress(raw))
    def rewrite_json(path,value):path.write_text(json.dumps(value),encoding='utf-8')
    def changed_input(clone):
        path=clone/'inputs/inputs.bin';raw=bytearray(path.read_bytes());raw[-1]^=1;path.write_bytes(raw)
        plan=T.read(clone/'plan.json');plan['input_sha256']['inputs.bin']=T.sha(path);rewrite_json(clone/'plan.json',plan)
        launches=T.read(clone/'launches.json');launches['plan_sha256']=T.sha(clone/'plan.json');rewrite_json(clone/'launches.json',launches)
    controls=[
        ('status',lambda p:raw_change(p/'0.bin.gz',T.ROW.size+4,1),'Every timed complete-comparison status'),
        ('case-order',lambda p:raw_change(p/'0.bin.gz',0,99),'Exact sample order and count'),
        ('call-count',lambda p:raw_change(p/'0.bin.gz',12,0),'Exact sample order and count'),
        ('cpu',lambda p:raw_change(p/'0.bin.gz',48,3),'Sample clocks and pinned CPU'),
        ('rle-count',lambda p:raw_change(p/'0.bin.gz',T.ROW.size,0),'RLE run count'),
        ('trailing-record',lambda p:(p/'0.bin.gz').write_bytes(gzip.compress(gzip.decompress((p/'0.bin.gz').read_bytes())+b'x')),'Complete native result inventory'),
        ('input-after-refingerprint',changed_input,'Independent full input/output reconstruction'),
    ]
    rows=[]
    for name,change,message in controls:
        with tempfile.TemporaryDirectory(prefix='sharpest-utf-timing-') as temporary:
            clone=Path(temporary)/'copy';shutil.copytree(folder,clone);change(clone)
            try:T.verify(clone)
            except ValueError as error:
                if message not in str(error):raise ValueError((name,'Unexpected rejection',str(error))) from error
                rows.append(dict(name=name,rejected=True,error=str(error)))
            else:raise ValueError('Corruption accepted: '+name)
    return rows


def resource_inputs():
    return struct.pack('<ii',0x00860001,26)+b''.join(struct.pack('<iiii',c['kind'],c['error'],len(bytes.fromhex(c['source']))//(1 if c['kind']==0 else 2),len(bytes.fromhex(c['output']))//(2 if c['kind']==0 else 1))+bytes.fromhex(c['source'])+bytes.fromhex(c['output']) for c in T.cases())


def verify_resources(timing,observations):
    plan=T.read(timing/'plan.json');rows=[]
    T.require((observations/'inputs.bin').read_bytes()==resource_inputs(),'Exact timed resource cases')
    for side in T.SIDES:
        report=T.read(observations/(side+'.json'));launch=T.read(observations/(side+'.launch.json'))
        T.require(launch['exit_code']==0 and launch['command'][0]=='dotnet','Actual resource observer invocation')
        T.require(report['LibrarySha256']==plan['input_sha256'][side+'.dll']==T.sha(timing/'inputs'/(side+'.dll')) and report['Runtime']=='10.0.10' and report['PrimaryBaseline']=='Rust','Actual timed DLL and heap observer runtime')
        T.STUDY.FILL.BASE.heap_check(report['Calibration'],0,1,17,17,{'17/0':1})
        T.require(report['Cases']==len(report['Rows'])==26 and (observations/(side+'.outputs.bin')).read_bytes()==bytes(104),'All timed-case heap comparisons')
        flags=set()
        for index,(c,row) in enumerate(zip(T.cases(),report['Rows'])):
            n=len(bytes.fromhex(c['source']))//(1 if c['kind']==0 else 2);m=len(bytes.fromhex(c['output']))//(2 if c['kind']==0 else 1);size=len(bytes.fromhex(c['output']));hist=row['Heap']['AllocationHistogram'];sizes={}
            T.require((row['Index'],row['Kind'],row['Length'],row['ExpectedLength'],row['Error'])==(index,c['kind'],n,m,c['error']),'Actual timed resource identity')
            for key,count in hist.items():
                amount,flag=map(int,key.split('/'));T.require(flag in [0,8],'Actual heap flags');flags.add(flag);sizes[amount]=sizes.get(amount,0)+count
            T.require(sizes==({size:1} if size else {}),'One exact timed output request, no invalid/empty request')
            T.STUDY.FILL.BASE.heap_check(row['Heap'],0,int(size>0),size,size,hist)
        rows.append(dict(side=side,cases=26,heap_observations=27,allocation_flags=sorted(flags)))
    return rows


def observe_resources(timing,study,observations):
    plan=T.read(timing/'plan.json')
    T.require(T.sha(study/'prepared.json')==plan['prepared_sha256'],'Actual previously checked observer preparation')
    for name,digest in T.read(study/'prepared.json').items():T.require(T.sha(study/name)==digest,'Actual prepared observer '+name)
    observations.mkdir(parents=True,exist_ok=False)
    (observations/'inputs.bin').write_bytes(resource_inputs())
    for side in T.SIDES:
        command=['dotnet',str(study/'host/Host.dll'),str(timing/'inputs'/(side+'.dll')),str(observations/'inputs.bin'),str(observations/(side+'.outputs.bin'))]
        result=subprocess.run(command,stdout=subprocess.PIPE,stderr=subprocess.PIPE)
        (observations/(side+'.json')).write_bytes(result.stdout);(observations/(side+'.err')).write_bytes(result.stderr)
        T.save(observations/(side+'.launch.json'),dict(command=command,exit_code=result.returncode))
        T.require(result.returncode==0,'Actual timed-case resource observer succeeded')
    return verify_resources(timing,observations)


if __name__=='__main__':
    if len(sys.argv) not in [1,2,4]:raise SystemExit('test_timing.py [<timing-directory> [<prepared-study> <new-heap-output>]]')
    suite=unittest.defaultTestLoader.loadTestsFromTestCase(TimingModelTests)
    result=unittest.TextTestRunner(verbosity=2).run(suite)
    if not result.wasSuccessful():raise SystemExit(1)
    report={}
    if len(sys.argv)>1:report['controls']=corruption_controls(Path(sys.argv[1]).resolve())
    if len(sys.argv)==4:report['resources']=observe_resources(*(Path(p).resolve() for p in sys.argv[1:]))
    if report:print(json.dumps(report,indent=2))
