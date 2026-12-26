"""Verify complete CsvRow code units against an independent model, Rust heap evidence and frozen gate."""
from pathlib import Path
from collections import Counter
import argparse,gzip,hashlib,itertools,json,runpy,struct,xml.etree.ElementTree as ET

def require(ok,message):
    if not ok:raise ValueError(message)
def sha(data):return hashlib.sha256(data).hexdigest().upper()
def read(root,name):return json.loads((root/name).read_text(encoding='utf-8-sig'))
PE=runpy.run_path(str(Path(__file__).with_name('check-span-ranges.py')))['PE']

def inputs():
    samples=[[],[97],[34,34],[97,98,99],[34,97,34],[34,97,34,34,98,34],
        [34,97,92,34,98,34],[34,97,92,92,98,34],[34,0,20013,0xd800,0xdfff,13,10,34]]
    for raw,flags,escape,index in itertools.product(samples,range(4),(34,92,0xdfff),(0,1,2147483647)):
        if flags in (2,3) and len(raw)<2:continue
        yield raw,flags,34,escape,index
    for code in range(2**16):
        for escape in (34,92):yield [34,code,escape,34,escape,escape,34],3,34,escape,0
    state=0x1510061
    def next_():
        nonlocal state
        state=(1664525*state+1013904223)%2**32;return state
    for i in range(3*1024):
        size=next_()%65;flags=next_()%4
        if flags in (2,3):size=max(size,2)
        quote=next_()%65536;escape=next_()%65536
        yield [next_()%65536 for _ in range(size)],flags,quote,escape,(0,1,2147483647)[i%3]
    for length in (510,511,512,513,1024):yield [34]+[97]*length+[34,34,122,34],3,34,34,0

def decoded(raw,quote,escape):
    content=iter(raw[1:-1]);out=[]
    # Pending one-code-unit lookahead preserves unmatched escapes verbatim.
    pending=next(content,None)
    while pending is not None:
        value=pending;pending=next(content,None)
        if value==escape and pending in (quote,escape):
            value=pending;pending=next(content,None)
        out.append(value)
    return out

def values(raw,flags,quote,escape,index):
    if index>=1:return [],[]
    span=decoded(raw,quote,escape) if flags&2 else raw[1:-1] if flags&1 and len(raw)>=2 else raw
    text=raw if not flags&1 else decoded(raw,quote,escape) if flags&2 else raw[1:-1] if len(raw)>=2 else []
    return span,text

def verify(root,gate=False,sealed=False):
    scope=read(root,'scope.json')
    require(scope['PrimaryBaseline']=='Rust' and scope['FullAcceptance'] is False,'Scope')
    require(scope['TimingMeasured'] is False and scope['ProcessMemoryMeasured'] is False,'Unmeasured scope')
    require(scope['Target']=='x86_64-pc-windows-msvc' and scope['CPU']=='x86-64','Target')
    require(scope['Profiles']==dict(dev=0,release=2) and scope['LTO'] is False and scope['PGO'] is False,'Profiles')
    rows=list(inputs());expected_inputs=bytearray();expected_output=bytearray();calls=0
    for raw,flags,quote,escape,index in rows:
        expected_inputs.extend(struct.pack('<5i',len(raw),flags,quote,escape,index)+struct.pack('<'+'H'*len(raw),*raw))
        for result in values(raw,flags,quote,escape,index):
            expected_output.extend(struct.pack('<i',len(result))+struct.pack('<'+'H'*len(result),*result));calls+=1+len(result)
    require(gzip.decompress((root/'inputs.bin.gz').read_bytes())==expected_inputs,'Complete ordered inputs')
    labels=['csharp','sharpest-dev','sharpest-release','rust-dev','rust-release']
    for label in labels:
        require(gzip.decompress((root/f'records-{label}.bin.gz').read_bytes())==expected_output,'Every output code unit: '+label)
        require(read(root,f'records-{label}.json')==dict(Runtime='10.0.10',Records=len(rows),
            OriginalComparisons=2*len(rows) if label=='csharp' else 0,SHA256=sha(expected_output)),'Output metadata: '+label)
    logs={'tools/dotnet.txt','tools/rust.txt','tools/host-build.log','records-csharp.json'}
    code={}
    for profile in ['dev','release']:
        logs.update(f'native/{profile}/{name}.log' for name in ['build','rust','inspect'])
        image=read(root,f'native/{profile}/codegen/manifest.json')
        require(image['PrimaryBaseline']=='Rust' and len(image['Binaries'])==2 and {b['Implementation'] for b in image['Binaries']}=={'sharpest','rust'},'Code evidence')
        for binary in image['Binaries']:
            side=binary['Implementation'];dll=root/f'native/{profile}/{side}.dll'
            require(binary['SHA256']==sha(dll.read_bytes()),'Actual DLL fingerprint')
            for suffix in ['disasm.txt','pe.txt']:require((root/f'native/{profile}/codegen/{side}.{suffix}').stat().st_size>100,'Actual DLL dump')
            if profile=='release':
                pe=PE(dll);code[side]={name:dict(Bytes=len(pe.code(name)),SHA256=sha(pe.code(name))) for name in ['probe','retained']}
        for side in ['sharpest','rust']:
            logs.add(f'records-{side}-{profile}.json')
            for count,mode in itertools.product([-1,0,1,17,257],[0,1]):
                name=f'heap/{side}-{profile}-{count}-{mode}.json';logs.add(name)
                observed=read(root,name);require(observed['Runtime']=='10.0.10','Heap runtime');report=observed['Report']
                blocks=3 if count>=0 else 0;size=4*count+22 if blocks else 0
                histogram=dict(Counter([f'{2*(count+4)}/8','12/'+('8' if side=='sharpest' else '0'),f'{2*(count+1)}/8'])) if blocks else {}
                output=-1 if count<0 else count+1+34+sum((7+17*i)%65536 for i in range(count))
                expected=dict(PrimaryBaseline='Rust',Depth=count,Rounds=mode,Seed=7,Output=output,Allocations=blocks,Frees=blocks,
                    Reallocations=0,TotalRequestedBytes=size,TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=size,
                    PeakLiveBlocks=blocks,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram=histogram)
                require(set(report)==set(expected)|{'PeakLiveHeapBytes'} and all(report[k]==v for k,v in expected.items()),'Heap values: '+name)
                require(report['PeakLiveHeapBytes']>=size and (blocks or report['PeakLiveHeapBytes']==0),'Heap extent')
    commands=read(root,'commands.json')
    require(len(commands)==len(logs) and {v['Log'] for v in commands}==logs,'Complete commands')
    require(all(v['ExitCode']==0 and (root/v['Log']).is_file() for v in commands),'Successful logged commands')
    gate_info=None
    if gate:
        before=read(root,'gate/inputs-before.json');after=read(root,'gate/inputs-after.json')
        require(before==after and len(before)>700,'Gate input drift')
        for name,value in before.items():
            folder='assemblies' if '/bin/' in name else 'sources'
            require(sha((root/folder/name).read_bytes())==value,'Gate snapshot: '+name)
        current=ET.fromstring(gzip.decompress((root/'gate/full.trx.gz').read_bytes()))
        parent=ET.fromstring(gzip.decompress((root/'parent-full.trx.gz').read_bytes()))
        counts=current.find('.//{*}Counters').attrib
        require(counts['total']=='10573' and counts['passed']=='10573' and counts['failed']=='0' and counts['notExecuted']=='0','Full gate counters')
        def cases(tree):return Counter((t.attrib['testId'],t.attrib['testName'],t.attrib['outcome']) for t in tree.findall('.//{*}UnitTestResult'))
        old,new=cases(parent),cases(current)
        require(sum(old.values())==10360 and sum(new.values())==10573 and not old-new,'Every parent execution retained')
        examples=list((root/'gate/examples').glob('*.exe'));previous=list((root/'gate/parent-examples').glob('*.exe'))
        require(len(examples)==44 and len(previous)==43,'Native examples')
        for path in previous:require(PE(path).text_hash()==PE(root/'gate/examples'/path.name).text_hash(),'Previous example code: '+path.name)
        gate_info=dict(Tests=10573,Added=213,Examples=44,Inputs=len(before),PreviousExampleCodeUnchanged=43)
    if sealed:
        archive=read(root,'archive.json');files={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file() and p.relative_to(root).as_posix()!='archive.json'}
        require(archive['Frozen'] is True and set(archive['Files'])==files,'Archive file set')
        for name,value in archive['Files'].items():require(sha((root/name).read_bytes())==value,'Archive bytes: '+name)
    result=dict(RecordsPerSide=len(rows),OriginalComparisons=2*len(rows),SelectorsPerNativeSide=calls,ResultsSHA256=sha(expected_output),
        HeapObservations=40,ActualCode=code,Gate=gate_info,Sealed=sealed)
    print(json.dumps(result));return result

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--gate',action='store_true');parser.add_argument('--sealed',action='store_true')
    args=parser.parse_args();verify(args.directory,args.gate,args.sealed)
