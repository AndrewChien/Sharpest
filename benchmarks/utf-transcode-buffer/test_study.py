"""Independent input checks and rejection of six semantic corruptions in actual evidence copies."""
import importlib.util,json,shutil,struct,sys,tempfile,unittest
from pathlib import Path
sys.dont_write_bytecode=True
spec=importlib.util.spec_from_file_location('utf_buffer_study',Path(__file__).with_name('study.py'));T=importlib.util.module_from_spec(spec);spec.loader.exec_module(T)


class InputTests(unittest.TestCase):
    def test_strict_oracle_and_each_capacity_boundary(self):
        groups={}
        for c in T.cases():
            try:output=c['source'].decode('utf-8' if c['kind']==0 else 'utf-16-le').encode('utf-16-le' if c['kind']==0 else 'utf-8');error=-1
            except UnicodeDecodeError as e:output=b'';error=e.start//(1 if c['kind']==0 else 2)
            self.assertEqual((output,error),(c['output'],c['error']))
            key=(c['kind'],c['source']);groups.setdefault(key,set()).add(c['capacity'])
            if error>=0:self.assertIn(0,groups[key])
        for c in T.BASE.cases():
            count=len(c['output'])//(2 if c['kind']==0 else 1)
            self.assertEqual({0,max(0,count-1),count,count+3},groups[c['kind'],c['source']])
    def test_complete_binary_reconstruction(self):
        blob=T.bundle();magic,count=struct.unpack_from('<ii',blob);self.assertEqual((0x00870002,len(T.cases())),(magic,count));at=8
        for c in T.cases():
            kind,error,n,m,capacity=struct.unpack_from('<iiiii',blob,at);at+=20;width=1 if kind==0 else 2
            source=blob[at:at+n*width];at+=n*width;output=blob[at:at+m*(3-width)];at+=m*(3-width)
            self.assertEqual((kind,error,capacity,source,output),(c['kind'],c['error'],c['capacity'],c['source'],c['output']))
        self.assertEqual(len(blob),at)


def controls(folder):
    def update(path,change):
        value=T.read(path);change(value);path.write_text(json.dumps(value),encoding='utf-8')
    def json_row(copy,change):update(copy/'sharpest-o2.json',lambda v:change(v['Rows'][0]))
    def status(copy):
        p=copy/'sharpest-o2.outputs.bin';b=bytearray(p.read_bytes());b[0]=1;p.write_bytes(b)
    def input_bytes(copy):
        p=copy/'inputs.bin';b=bytearray(p.read_bytes());b[-1]^=1;p.write_bytes(b)
    def refingerprint(copy):
        plan=T.read(copy/'prepared.json');copy.joinpath('prepared.json').write_text(json.dumps({n:T.sha(copy/n) for n in plan}),encoding='utf-8')
    changes=[('complete-status',status,'All full-output and sentinel comparison statuses'),
        ('capacity-identity',lambda p:json_row(p,lambda row:row.update(Capacity=row['Capacity']+1)),'Complete observed case and API identity'),
        ('phantom-into-allocation',lambda p:json_row(p,lambda row:row['Heap'].update(AllocationHistogram={'1/8':1})),'Into allocates nothing'),
        ('missing-release',lambda p:json_row(p,lambda row:row['Heap'].update(Frees=1)),'Allocation/free count'),
        ('independent-input',input_bytes,'Complete independent strict inputs'),
        ('record-inventory',lambda p:update(p/'sharpest-o2.json',lambda v:v['Rows'].pop()),'All full-output and sentinel comparison statuses')]
    rows=[]
    for name,change,message in changes:
        with tempfile.TemporaryDirectory(prefix='sharpest-utf-buffer-') as name_root:
            copy=Path(name_root)/'copy';shutil.copytree(folder,copy);change(copy);refingerprint(copy)
            try:T.verify(copy)
            except ValueError as e:
                if message not in str(e):raise ValueError((name,'Unexpected rejection',str(e))) from e
                rows.append(dict(name=name,rejected=True,error=str(e)))
            else:raise ValueError('Accepted semantic corruption '+name)
    return rows


if __name__=='__main__':
    if len(sys.argv)>2:raise SystemExit('test_study.py [<actual-prepared-directory>]')
    result=unittest.TextTestRunner(verbosity=2).run(unittest.defaultTestLoader.loadTestsFromTestCase(InputTests))
    if not result.wasSuccessful():raise SystemExit(1)
    if len(sys.argv)==2:print(json.dumps(dict(controls=controls(Path(sys.argv[1]).resolve())),indent=2))
