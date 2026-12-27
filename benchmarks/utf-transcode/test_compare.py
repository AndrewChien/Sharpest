"""Check fixed optimization models and, optionally, corrupt an actual timing copy."""
import gzip,importlib.util,json,math,shutil,struct,subprocess,sys,tempfile,unittest
from collections import Counter
from pathlib import Path
sys.dont_write_bytecode=True
spec=importlib.util.spec_from_file_location('utf_compare',Path(__file__).with_name('compare.py'));T=importlib.util.module_from_spec(spec);spec.loader.exec_module(T)


class ComparisonModelTests(unittest.TestCase):
    def test_old_cases_preserved_and_fast_failure_budget(self):
        rows=T.cases();self.assertEqual(42,len(rows));self.assertEqual(4,sum(c['group']=='target' for c in rows))
        for old,new in zip(T.BASE.cases(),rows):
            for name in ['name','kind','source','output','error']:self.assertEqual(old[name],new[name])
        for c in rows:
            if not c['source'] or c['error']==0:self.assertEqual(1048576,c['calls'])
            self.assertTrue(128<=c['calls']<=1048576)
    def test_each_three_side_mirror_and_complete_inventory(self):
        for index in range(7):
            rows=list(T.sequence(index));self.assertEqual(1512,len(rows))
            self.assertEqual(Counter((c,s,k) for c in range(42) for s in range(12) for k in range(3)),Counter(rows))
            for at in range(0,len(rows),6):
                for a,b in zip(rows[at:at+3],reversed(rows[at+3:at+6])):self.assertEqual((a[0],a[1]+1,a[2]),b)
    def test_independent_binary_oracle_and_constant_statistics(self):
        blob=T.bundle();self.assertEqual((0x00880001,42),struct.unpack_from('<ii',blob));at=8
        for c in T.cases():
            kind,error,n,m,calls=struct.unpack_from('<iiiii',blob,at);at+=20;width=1 if kind==0 else 2
            data=blob[at:at+n*width];at+=n*width;output=blob[at:at+m*(3-width)];at+=m*(3-width)
            self.assertEqual((c['kind'],c['error'],c['calls']),(kind,error,calls))
            try:expected=data.decode('utf-8' if kind==0 else 'utf-16-le').encode('utf-16-le' if kind==0 else 'utf-8');offset=-1
            except UnicodeDecodeError as e:expected=b'';offset=e.start//width
            self.assertEqual((offset,expected),(error,output))
        self.assertEqual(len(blob),at)
        for ratio in [1,2]:
            row=T.bounds([math.log(ratio)]*7)
            for n in ['ratio','lower','upper']:self.assertAlmostEqual(ratio,row[n])


def controls(folder):
    def raw(path,offset,value):
        b=bytearray(gzip.decompress(path.read_bytes()));size=struct.unpack_from('<I',b,8)[0];struct.pack_into('<i',b,12+size+offset,value);path.write_bytes(gzip.compress(b))
    def save(p,v):p.write_text(json.dumps(v),encoding='utf-8')
    def changed_input(p):
        f=p/'inputs/inputs.bin';b=bytearray(f.read_bytes());b[-1]^=1;f.write_bytes(b)
        plan=T.read(p/'plan.json');plan['input_sha256']['inputs.bin']=T.sha(f);save(p/'plan.json',plan)
        launches=T.read(p/'launches.json');launches['plan_sha256']=T.sha(p/'plan.json');save(p/'launches.json',launches)
    mutations=[('status',lambda p:raw(p/'0.bin.gz',T.ROW.size+4,1),'Every losslessly retained'),
        ('order',lambda p:raw(p/'0.bin.gz',0,999),'Exact sample order'),
        ('calls',lambda p:raw(p/'0.bin.gz',12,0),'Exact sample order'),
        ('cpu',lambda p:raw(p/'0.bin.gz',48,3),'Pinned sample clocks'),
        ('rle',lambda p:raw(p/'0.bin.gz',T.ROW.size,0),'RLE run count'),
        ('tail',lambda p:(p/'0.bin.gz').write_bytes(gzip.compress(gzip.decompress((p/'0.bin.gz').read_bytes())+b'x')),'Complete actual timing inventory'),
        ('input-after-refingerprint',changed_input,'All independent complete inputs')]
    rows=[]
    for name,change,message in mutations:
        with tempfile.TemporaryDirectory(prefix='sharpest-utf-compare-') as temporary:
            p=Path(temporary)/'copy';shutil.copytree(folder,p);change(p)
            try:T.verify_timing(p)
            except ValueError as e:
                if message not in str(e):raise ValueError((name,'Unexpected rejection',str(e))) from e
                rows.append(dict(name=name,rejected=True,error=str(e)))
            else:raise ValueError('Accepted corruption '+name)
    return rows


def resource_inputs():
    return struct.pack('<ii',0x00860001,42)+b''.join(struct.pack('<iiii',c['kind'],c['error'],len(bytes.fromhex(c['source']))//(1 if c['kind']==0 else 2),len(bytes.fromhex(c['output']))//(2 if c['kind']==0 else 1))+bytes.fromhex(c['source'])+bytes.fromhex(c['output']) for c in T.cases())


def resource_libraries(calibration,before,after):
    plan=T.read(calibration/'calibration-plan.json');libraries={}
    for side,study in [('before',before),('after',after)]:
        T.BASE.STUDY.verify(study,study/'source')
        for name in ['Kernels.sp','reference.rs','Utf8.sp','UtfTranscoder.sp']:
            T.require(T.sha(study/'source'/name)==plan['frozen_sha256'][side+'/'+name],'Actual frozen resource source '+side+'/'+name)
        T.require(T.sha(study/'sharpest-o2.dll')==plan['frozen_sha256'][side+'.dll'],'Actual frozen resource DLL '+side)
        for level in [0,2]:libraries[f'{side}-o{level}']=study/f'sharpest-o{level}.dll'
    for level in [0,2]:libraries[f'rust-o{level}']=before/f'rust_o{level}.dll'
    T.require(T.sha(libraries['rust-o2'])==plan['frozen_sha256']['rust.dll'],'Actual frozen Rust resource DLL')
    return libraries


def verify_resources(calibration,before,after,observations):
    libraries=resource_libraries(calibration,before,after);plan=T.read(observations/'plan.json');rows=[]
    T.require(plan==dict(calibration_sha256=T.sha(calibration/'calibration-plan.json'),prepared_sha256=[T.sha(p/'prepared.json') for p in [before,after]],dll_sha256={s:T.sha(p) for s,p in libraries.items()},host_sha256={p.relative_to(before/'host').as_posix():T.sha(p) for p in (before/'host').rglob('*') if p.is_file()}),'Actual complete resource preparation')
    for name,digest in plan['host_sha256'].items():T.require(T.sha(observations/'host'/name)==digest,'Actual resource observer '+name)
    T.require((observations/'inputs.bin').read_bytes()==resource_inputs(),'Exact forty-two timed resource cases')
    for side,library in libraries.items():
        report=T.read(observations/(side+'.json'));launch=T.read(observations/(side+'.launch.json'))
        T.require(launch['exit_code']==0 and launch['command'][0]=='dotnet','Actual resource observer invocation')
        T.require(report['LibrarySha256']==plan['dll_sha256'][side]==T.sha(observations/(side+'.dll')) and report['Runtime']=='10.0.10' and report['PrimaryBaseline']=='Rust','Actual resource DLL and runtime')
        T.BASE.STUDY.FILL.BASE.heap_check(report['Calibration'],0,1,17,17,{'17/0':1})
        T.require(report['Cases']==len(report['Rows'])==42 and (observations/(side+'.outputs.bin')).read_bytes()==bytes(168),'All complete timed-case heap comparisons')
        flags=set()
        for index,(c,row) in enumerate(zip(T.cases(),report['Rows'])):
            n=len(bytes.fromhex(c['source']))//(1 if c['kind']==0 else 2);m=len(bytes.fromhex(c['output']))//(2 if c['kind']==0 else 1);size=len(bytes.fromhex(c['output']));hist=row['Heap']['AllocationHistogram'];sizes={}
            T.require((row['Index'],row['Kind'],row['Length'],row['ExpectedLength'],row['Error'])==(index,c['kind'],n,m,c['error']),'Actual timed resource identity')
            for key,count in hist.items():
                amount,flag=map(int,key.split('/'));T.require(flag in [0,8],'Actual allocation flags');flags.add(flag);sizes[amount]=sizes.get(amount,0)+count
            T.require(sizes==({size:1} if size else {}),'One exact timed output request; empty/invalid allocate nothing')
            T.BASE.STUDY.FILL.BASE.heap_check(row['Heap'],0,int(size>0),size,size,hist)
        rows.append(dict(side=side,cases=42,heap_observations=43,allocation_flags=sorted(flags)))
    return rows


def observe_resources(calibration,before,after,observations):
    libraries=resource_libraries(calibration,before,after);observations.mkdir(parents=True,exist_ok=False)
    shutil.copytree(before/'host',observations/'host');(observations/'inputs.bin').write_bytes(resource_inputs())
    T.save(observations/'plan.json',dict(calibration_sha256=T.sha(calibration/'calibration-plan.json'),prepared_sha256=[T.sha(p/'prepared.json') for p in [before,after]],dll_sha256={s:T.sha(p) for s,p in libraries.items()},host_sha256={p.relative_to(before/'host').as_posix():T.sha(p) for p in (before/'host').rglob('*') if p.is_file()}))
    for side,library in libraries.items():
        shutil.copy2(library,observations/(side+'.dll'))
        command=['dotnet',str(observations/'host/Host.dll'),str(observations/(side+'.dll')),str(observations/'inputs.bin'),str(observations/(side+'.outputs.bin'))]
        result=subprocess.run(command,stdout=subprocess.PIPE,stderr=subprocess.PIPE)
        (observations/(side+'.json')).write_bytes(result.stdout);(observations/(side+'.err')).write_bytes(result.stderr)
        T.save(observations/(side+'.launch.json'),dict(command=command,exit_code=result.returncode))
        T.require(result.returncode==0,'Timed-case resource observer succeeded')
    return verify_resources(calibration,before,after,observations)


if __name__=='__main__':
    resource_action=len(sys.argv)==6 and sys.argv[1] in ['observe-resources','verify-resources']
    if len(sys.argv)>2 and not resource_action:raise SystemExit('test_compare.py [<actual-timing-directory>] | observe-resources/verify-resources <calibration> <before-study> <candidate-study> <resource-directory>')
    result=unittest.TextTestRunner(verbosity=2).run(unittest.defaultTestLoader.loadTestsFromTestCase(ComparisonModelTests))
    if not result.wasSuccessful():raise SystemExit(1)
    if resource_action:
        action=observe_resources if sys.argv[1]=='observe-resources' else verify_resources
        print(json.dumps(dict(resources=action(*(Path(p).resolve() for p in sys.argv[2:]))),indent=2))
    elif len(sys.argv)==2:print(json.dumps(dict(controls=controls(Path(sys.argv[1]).resolve())),indent=2))
