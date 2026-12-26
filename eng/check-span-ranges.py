"""Independently verify empty/range outputs, actual Rust DLLs, heap requests and optional frozen gate."""
from pathlib import Path
from collections import Counter
import argparse,gzip,hashlib,itertools,json,struct,xml.etree.ElementTree as ET

def require(ok,message):
    if not ok:raise ValueError(message)

def sha(data):return hashlib.sha256(data).hexdigest().upper()
def read(root,name):return json.loads((root/name).read_text(encoding='utf-8-sig'))
def signed(n):return (n+2**31)%2**32-2**31

def inputs():
    yield from itertools.product((-1,0,1,2,7,17,257),(-2**31,-1,0,1,2,7,8,2**31-1),(-2**31,-65536,-1,0,1,7,65535,65536,2**31-1))
    for code in range(2**16):yield 3,code%8,code-32768
    state=0x1500060
    for _ in range(2**12):
        values=[]
        for i in range(3):
            state=(1664525*state+1013904223)%2**32;values.append(signed(state))
        yield values[0]%65,values[1],values[2]

def oracle(length,rounds,seed):
    last=(seed+17*(length-1))%65536
    retained=-1 if length<0 else signed(2*((seed%65536)+last+length)*(rounds%8)) if length else 0
    count=max(0,length);start=(rounds%(2**31))%(count+1);tail=(seed%(2**31))%(count-start+1)
    size=count-start-tail
    window=0 if size==0 else (seed+17*start)%65536+(seed+17*(count-tail-1))%65536+size
    return retained,signed(length+rounds+seed),window

class PE:
    def __init__(self,path):
        self.data=data=path.read_bytes();pe=struct.unpack_from('<I',data,0x3c)[0];self.optional=pe+24
        require(struct.unpack_from('<H',data,self.optional)[0]==0x20b,'PE32+')
        count=struct.unpack_from('<H',data,pe+6)[0];size=struct.unpack_from('<H',data,pe+20)[0]
        self.sections={}
        for i in range(count):
            at=self.optional+size+40*i
            virtual,rva,raw,offset=struct.unpack_from('<4I',data,at+8)
            self.sections[data[at:at+8].rstrip(b'\0').decode()]=(rva,max(virtual,raw),offset,raw)
        self.exports={}
        export_rva=struct.unpack_from('<I',data,self.optional+112)[0]
        if export_rva==0:return
        directory=self.offset(export_rva)
        total,functions,names,ordinals=struct.unpack_from('<4I',data,directory+24)
        for i in range(total):
            at=self.offset(struct.unpack_from('<I',data,self.offset(names)+4*i)[0]);end=data.index(0,at)
            ordinal=struct.unpack_from('<H',data,self.offset(ordinals)+2*i)[0]
            self.exports[data[at:end].decode('ascii')]=struct.unpack_from('<I',data,self.offset(functions)+4*ordinal)[0]
    def offset(self,rva):
        for start,size,offset,_ in self.sections.values():
            if start<=rva<start+size:return offset+rva-start
        raise ValueError('Missing RVA')
    def code(self,name):
        rva=self.exports[name]
        if name=='empty':size=7
        else:
            address,size=struct.unpack_from('<2I',self.data,self.optional+112+3*8)
            ranges=[struct.unpack_from('<3I',self.data,self.offset(address)+i) for i in range(0,size,12)]
            begin,end,_=next(row for row in ranges if row[0]==rva);size=end-begin
        return self.data[self.offset(rva):self.offset(rva)+size]
    def text_hash(self):
        _,_,offset,size=self.sections['.text'];return sha(self.data[offset:offset+size])

def verify(root,gate=False,sealed=False):
    scope=read(root,'scope.json')
    require(scope['PrimaryBaseline']=='Rust' and scope['FullAcceptance'] is False,'Scope')
    require(scope['TimingMeasured'] is False and scope['ProcessMemoryMeasured'] is False,'Unmeasured scope')
    require(scope['Target']=='x86_64-pc-windows-msvc' and scope['CPU']=='x86-64','Target')
    require(scope['Profiles']==dict(dev=0,release=2) and scope['LTO'] is False and scope['PGO'] is False,'Build modes')
    commands=read(root,'commands.json')
    expected_logs={'tools/dotnet.txt','tools/rust.txt','tools/host-build.log','records-csharp.json'}
    for profile in ['dev','release']:
        expected_logs.update(f'native/{profile}/{name}.log' for name in ['build','rust','inspect'])
        for side in ['sharpest','rust']:
            expected_logs.add(f'records-{side}-{profile}.json')
            expected_logs.update(f'heap/{side}-{profile}-{count}.json' for count in [-1,0,1,17,257])
    require(len(commands)==len(expected_logs) and {c['Log'] for c in commands}==expected_logs,'Complete command list')
    require(all(c['ExitCode']==0 and (root/c['Log']).is_file() for c in commands),'Collection commands')
    rows=list(inputs());expected=b''.join(struct.pack('<3i',*oracle(*row)) for row in rows)
    require((root/'inputs.bin').read_bytes()==b''.join(struct.pack('<3i',*row) for row in rows),'Complete input order')
    for label in ['csharp','sharpest-dev','sharpest-release','rust-dev','rust-release']:
        result=(root/f'records-{label}.bin').read_bytes()
        require(result==expected,'Complete output values: '+label)
        require(read(root,f'records-{label}.json')==dict(Runtime='10.0.10',Records=len(rows),
            OriginalComparisons=len(rows) if label=='csharp' else 0,SHA256=sha(result)),'Record report: '+label)
    code={}
    for profile in ['dev','release']:
        image=read(root,f'native/{profile}/codegen/manifest.json')
        require(image['PrimaryBaseline']=='Rust' and {b['Implementation'] for b in image['Binaries']}=={'sharpest','rust'},'Actual DLL evidence')
        for binary in image['Binaries']:
            side=binary['Implementation'];dll=root/f'native/{profile}/{side}.dll'
            require(binary['SHA256']==sha(dll.read_bytes()),'Actual DLL fingerprint')
            for suffix in ['disasm.txt','pe.txt']:require((root/f'native/{profile}/codegen/{side}.{suffix}').stat().st_size>100,'Actual DLL dump')
            if profile=='release':
                pe=PE(dll);code[side]={name:dict(Bytes=len(pe.code(name)),SHA256=sha(pe.code(name))) for name in ['empty','window','retained']}
                require(pe.code('empty').hex()=='8d04114401c0c3','Actual empty machine code')
        for side in ['sharpest','rust']:
            for count in [-1,0,1,17,257]:
                value=read(root,f'heap/{side}-{profile}-{count}.json');require(value['Runtime']=='10.0.10','Heap host runtime')
                report=value['Report'];blocks=2 if count>=0 else 0;size=2*(count+2)+24 if blocks else 0
                histogram={f'{2*(count+2)}/'+('8' if side=='sharpest' else '0'):1,
                           '24/'+('8' if side=='sharpest' else '0'):1} if blocks else {}
                expected_heap=dict(PrimaryBaseline='Rust',Depth=count,Rounds=3,Seed=-2147483648,Output=oracle(count,3,-2147483648)[0],
                    Allocations=blocks,Frees=blocks,Reallocations=0,TotalRequestedBytes=size,TotalResizeRequestedBytes=0,
                    PeakLiveRequestedBytes=size,PeakLiveBlocks=blocks,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram=histogram)
                require(set(report)==set(expected_heap)|{'PeakLiveHeapBytes'},'Heap report fields')
                require(all(report[k]==v for k,v in expected_heap.items()),'Heap values: '+str((side,profile,count)))
                require(report['PeakLiveHeapBytes']>=size and (blocks or report['PeakLiveHeapBytes']==0),'Heap extent')
    if gate:
        before=read(root,'gate/inputs-before.json');after=read(root,'gate/inputs-after.json')
        require(before==after and len(before)>700,'Gate input drift')
        for name,value in before.items():
            folder='assemblies' if '/bin/' in name else 'sources'
            require(sha((root/folder/name).read_bytes())==value,'Gate snapshot: '+name)
        trx=ET.fromstring(gzip.decompress((root/'gate/full.trx.gz').read_bytes()))
        parent=ET.fromstring(gzip.decompress((root/'parent-full.trx.gz').read_bytes()))
        counters=trx.find('.//{*}Counters').attrib
        require(counters['total']=='10360' and counters['passed']=='10360' and counters['failed']=='0' and counters['notExecuted']=='0','Full gate counters')
        def cases(tree):return Counter((t.attrib['testId'],t.attrib['testName'],t.attrib['outcome']) for t in tree.findall('.//{*}UnitTestResult'))
        previous,current=cases(parent),cases(trx)
        require(sum(previous.values())==10156 and sum(current.values())==10360 and not previous-current,'Every previous execution retained')
        examples=list((root/'gate/examples').glob('*.exe'));old=list((root/'gate/parent-examples').glob('*.exe'))
        require(len(examples)==43 and len(old)==42,'All native examples')
        for path in old:require(PE(path).text_hash()==PE(root/'gate/examples'/path.name).text_hash(),'Previous example code: '+path.name)
    if sealed:
        archive=read(root,'archive.json');files={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file() and p.relative_to(root).as_posix()!='archive.json'}
        require(set(archive['Files'])==files,'Archive file set')
        for name,value in archive['Files'].items():require(sha((root/name).read_bytes())==value,'Archive bytes: '+name)
    report=dict(RecordsPerSide=len(rows),ResultsSHA256=sha(expected),ComparedSides=5,OriginalCsvRowComparisons=len(rows),
        HeapObservations=20,ActualCode=code,FullGate=gate,Sealed=sealed)
    print(json.dumps(report))
    return report

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--gate',action='store_true');parser.add_argument('--sealed',action='store_true')
    args=parser.parse_args();verify(args.directory,args.gate,args.sealed)
