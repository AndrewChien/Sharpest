"""Independently verify frozen constructor records, heaps and optional full gate."""
from pathlib import Path
import argparse,gzip,hashlib,itertools,json,struct,xml.etree.ElementTree as ET
from collections import Counter

def require(ok,message):
    if not ok:raise ValueError(message)
def sha(data):return hashlib.sha256(data).hexdigest().upper()
def read(root,name):return json.loads((root/name).read_text(encoding='utf-8-sig'))
def signed(n):return (n+2**31)%2**32-2**31

def expected_rows():
    edge=(-2**31,-2**31+1,-65536,-1,0,1,7,65535,65536,2**31-2,2**31-1)
    for i,triplet in enumerate(itertools.product(edge,repeat=3)):yield (*triplet,i%5-2)
    for c in range(2**16):yield c-2**15,c%8,-c-1,c%3-1
    state=0x1480058
    for _ in range(2**14):
        row=[]
        for i in range(4):
            state=(state*1664525+1013904223)%(2**32)
            row.append(signed(state))
        yield (*row[:3],row[3]%7-3)

def oracle(a,b,c,kind):
    evolved=a
    for i in range(b%8):evolved=signed(33*evolved+i)
    return signed(a+b+c),7 if kind==0 else 0,evolved

def text_hash(path):
    data=path.read_bytes();pe=struct.unpack_from('<I',data,0x3c)[0]
    sections=struct.unpack_from('<H',data,pe+6)[0];optional=struct.unpack_from('<H',data,pe+20)[0]
    for i in range(sections):
        at=pe+24+optional+40*i
        if data[at:at+8].rstrip(b'\0')==b'.text':
            size=struct.unpack_from('<I',data,at+16)[0];offset=struct.unpack_from('<I',data,at+20)[0]
            return sha(data[offset:offset+size])
    raise ValueError('Missing .text: '+str(path))

def verify(root,gate=False,sealed=False):
    scope=read(root,'scope.json')
    require(scope['PrimaryBaseline']=='Rust' and scope['FullAcceptance'] is False,'Scope')
    require(scope['TimingMeasured'] is False and scope['ProcessMemoryMeasured'] is False,'Unmeasured scope')
    require(scope['Target']=='x86_64-pc-windows-msvc' and scope['CPU']=='x86-64','Target')
    require(scope['Profiles']==dict(dev=0,release=2) and scope['LTO'] is False and scope['PGO'] is False,'Build modes')
    commands=read(root,'commands.json')
    require(commands and all(c['ExitCode']==0 and (root/c['Log']).is_file() for c in commands),'Collection commands')
    rows=list(expected_rows());data=(root/'inputs.bin').read_bytes()
    require(data==b''.join(struct.pack('<4i',*row) for row in rows),'Complete input order')
    expected=b''.join(struct.pack('<3i',*oracle(*row)) for row in rows)
    for label in ['csharp','sharpest-dev','sharpest-release','rust-dev','rust-release']:
        result=(root/f'records-{label}.bin').read_bytes();report=read(root,f'records-{label}.json')
        require(result==expected,'Complete output values: '+label)
        require(report==dict(Runtime='10.0.10',Records=len(rows),SHA256=sha(result)),'Record report: '+label)
    for profile in ['dev','release']:
        image=read(root,f'native/{profile}/codegen/manifest.json')
        require(image['PrimaryBaseline']=='Rust' and len(image['Binaries'])==2,'Actual DLL evidence')
        for binary in image['Binaries']:
            side=binary['Implementation'];dll=root/f'native/{profile}/{side}.dll'
            require(binary['SHA256']==sha(dll.read_bytes()),'Actual DLL fingerprint')
            for suffix in ['disasm.txt','pe.txt']:
                require((root/f'native/{profile}/codegen/{side}.{suffix}').stat().st_size>100,'Actual DLL dump')
        for side in ['sharpest','rust']:
            for export in ['retained','buffer']:
                for count in [-1,0,1,17,257]:
                    result=read(root,f'heap/{side}-{profile}-{export}-{count}.json')
                    require(result['Runtime']=='10.0.10','Heap host runtime')
                    result=result['Report'];seed=-2147483648
                    output=signed(count+7+seed) if export=='retained' else -1 if count<0 else signed(count*seed+count*(count-1)//2)
                    blocks=int(export=='buffer' and count>0);size=4*max(count,0) if blocks else 0
                    histogram={} if not blocks else {str(size)+'/'+('8' if side=='sharpest' else '0'):1}
                    want=dict(PrimaryBaseline='Rust',Output=output,Allocations=blocks,Frees=blocks,Reallocations=0,
                        TotalRequestedBytes=size,TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=size,PeakLiveBlocks=blocks,
                        RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram=histogram)
                    want.update(dict(Depth=count,Rounds=7,Seed=seed) if export=='retained' else dict(Export=export,Count=count,Seed=seed))
                    require(set(result)==set(want)|{'PeakLiveHeapBytes'},'Heap report fields')
                    require(all(result[key]==value for key,value in want.items()),'Heap values: '+str((side,profile,export,count)))
                    require(result['PeakLiveHeapBytes']>=size and (blocks or result['PeakLiveHeapBytes']==0),'Heap extent')
    if gate:
        before=read(root,'gate/inputs-before.json');after=read(root,'gate/inputs-after.json')
        require(before==after and len(before)>700,'Gate input drift')
        for name,value in before.items():
            folder='assemblies' if '/bin/' in name else 'sources'
            require(sha((root/folder/name).read_bytes())==value,'Gate snapshot: '+name)
        trx=ET.fromstring(gzip.decompress((root/'gate/full.trx.gz').read_bytes()))
        counters=trx.find('.//{*}Counters').attrib
        require(int(counters['total'])==10006 and counters['passed']=='10006' and counters['failed']=='0' and counters['notExecuted']=='0','Full gate counters')
        parent=ET.fromstring(gzip.decompress((root/'parent-full.trx.gz').read_bytes()))
        def cases(tree):return Counter(t.attrib['testId'] for t in tree.findall('.//{*}UnitTestResult'))
        retired={
            '06b38e6b-f1fe-c565-7d31-b0908f426395':'Sharpest.Compiler.Tests.StructTests.Invalid_declarations_are_rejected(declarations: "struct S { public S(int x) {} }", code: "SHP0002")',
            '22a8249e-ab6c-686b-dc13-7dc7338c660c':'Sharpest.Compiler.Tests.InstanceGetterTests.Invalid_declarations_are_checked_even_when_unused(declaration: "struct R{public int Bad{get;}}")'}
        require(sum(cases(parent).values())==9808 and sum(cases(trx).values())==10006 and
            cases(parent)-cases(trx)==Counter({key:1 for key in retired}),'Previous executions retained except the two obsolete syntax rejections')
        for case in parent.findall('.//{*}UnitTestResult'):
            if case.attrib['testId'] in retired:require(case.attrib['testName']==retired[case.attrib['testId']],'Retired test identity')
        require(len(list((root/'gate/examples').glob('*.exe')))==41,'All native examples')
        for previous in (root/'gate/parent-examples').glob('*.exe'):
            require(text_hash(previous)==text_hash(root/'gate/examples'/previous.name),'Existing example code: '+previous.name)
        require(len(list((root/'gate/parent-examples').glob('*.exe')))==40,'Previous native examples')
    if sealed:
        manifest=read(root,'archive.json');files={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file() and p.name!='archive.json'}
        require(set(manifest['Files'])==files,'Archive file set')
        for name,value in manifest['Files'].items():require(sha((root/name).read_bytes())==value,'Archive bytes: '+name)
    print(json.dumps(dict(RecordsPerSide=len(rows),ResultsSHA256=sha(expected),ComparedSides=5,HeapObservations=40,FullGate=gate,Sealed=sealed)))

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--gate',action='store_true');parser.add_argument('--sealed',action='store_true')
    args=parser.parse_args();verify(args.directory,args.gate,args.sealed)
