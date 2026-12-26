"""Read-only, independent validation of csv-ordinal-tokens.py records and actual heap data."""
from pathlib import Path
import argparse, gzip, hashlib, json, struct, unicodedata


def require(ok,message):
    if not ok:raise ValueError(message)


def load(path):return json.loads(path.read_text(encoding='utf-8-sig'))


def expected(data,truth,falsehood,mode):
    white=all(c in [9,10,11,12,13,0x85] or unicodedata.category(chr(c)) in ['Zs','Zl','Zp'] for c in data)
    if white:return (0 if mode==0 else 1),0
    if data==truth:return (1 if mode==0 else 2),1
    if data==falsehood:return (1 if mode==0 else 2),0
    return 0,0


def verify(root,worktree=False):
    root=root.resolve()
    for name,digest in load(root/'manifest.json').items():
        path=(root/name).resolve();require(path.is_relative_to(root),'Manifest path scope')
        require(hashlib.sha256(path.read_bytes()).hexdigest().upper()==digest,'Fingerprint: '+name)
        if worktree and name.startswith('sources/'):
            require((Path(__file__).resolve().parents[1]/name[8:]).read_bytes()==path.read_bytes(),'Worktree input: '+name)
    commands=load(root/'commands.json')
    require(len(commands)==114 and all(c['ExitCode']==0 for c in commands),'Complete successful command collection')
    raw=gzip.decompress((root/'records/original.bin.gz').read_bytes());digest=hashlib.sha256(raw).hexdigest().upper()
    offset=count=accepted=nulls=0;coverage=bytearray(65536*13);corpus_start=None
    def units():
        nonlocal offset
        require(offset+4<=len(raw),'Record length prefix');length=struct.unpack_from('<i',raw,offset)[0];offset+=4
        require(0<=length<=65537 and offset+length*2<=len(raw),'Complete bounded UTF-16 input')
        data=struct.unpack_from('<'+str(length)+'H',raw,offset);offset+=length*2;return data
    while offset<len(raw):
        data,truth,falsehood=units(),units(),units()
        if corpus_start is None and (data,truth,falsehood)==((0,),(0,),(1,)):corpus_start=count
        if corpus_start is not None and count<corpus_start+65536*13:
            code,position=divmod(count-corpus_start,13);unit=(code,);other=((code+1)%65536,)
            if position<8:
                record=[(unit,unit,other),(unit,other,unit),(unit,unit,unit),(other,unit,unit),
                        (unit,(),unit),(unit,unit,()),((),unit,unit),(unit,(),())][position]
            else:
                index=position-8;token=list(map(ord,'Yes' if index<3 else 'No'));token[index if index<3 else index-3]=code
                record=(tuple(token),tuple(map(ord,'Yes')),tuple(map(ord,'No')))
            require((data,truth,falsehood)==record,'Complete code-unit and configured-token position order')
            coverage[code*13+position]=1
        for mode in range(2):
            require(offset+8<=len(raw),'Conversion record');actual=struct.unpack_from('<ii',raw,offset);offset+=8
            require(actual==expected(data,truth,falsehood,mode),f'Independent ordinal semantics at {count}, mode {mode}')
            accepted+=actual[0]!=0;nulls+=mode==1 and actual[0]==1
        count+=1
    require(offset==len(raw) and all(coverage),'Complete configured full-code-unit corpus')
    labels=['original','csharp','sharpest-dev','rust-dev','sharpest-release','rust-release']
    for label in labels:
        data=gzip.decompress((root/f'records/{label}.bin.gz').read_bytes())
        require(len(data)==len(raw) and hashlib.sha256(data).hexdigest().upper()==digest,'Full ordered input/output records: '+label)
        result=load(root/f'records/{label}.json');require(result['Runtime']=='10.0.10','Runtime')
        require(result['Report']==dict(Implementation=label,Inputs=count,Outputs=count*2,Accepted=accepted,Nulls=nulls,SHA256=digest),'Actual report')
    def heap(value,allocations,requested):
        require(value['Allocations']==value['Frees']==allocations and value['Reallocations']==0,'Actual allocator calls')
        require(value['TotalRequestedBytes']==value['PeakLiveRequestedBytes']==requested,'Actual request volume')
        require(value['RemainingBlocks']==value['RemainingRequestedBytes']==0 and value['PeakLiveBlocks']==allocations,'Balanced heap lifetimes')
        require(value['PeakLiveHeapBytes']>=requested,'Allocator extent')
    for label in labels[2:]:
        for mode in range(2):
            for length in [0,1,17,4096]:
                value=load(root/f'heap/{label}-{mode}-{length}.json')
                require((value['Export'],value['Count'],value['Seed'],value['Output'])==('buffer',length,mode,mode),'Caller-buffer identity')
                heap(value,int(length>0),length*2)
            for index in range(8):
                value=load(root/f'parse-heap/{label}-{mode}-{index}.json')
                status,output=expected(tuple(value['Data']),tuple(value['Truth']),tuple(value['Falsehood']),mode)
                require((value['Runtime'],value['Mode'],value['Expected'],value['Value'])==('10.0.10',mode,status,output),'Actual observed conversion')
                observed=value['Observed'];require((observed['Export'],observed['Count'],observed['Seed'],observed['Output'])==('convert',len(value['Data']),mode,status),'Observed function')
                control=value['Control'];require((control['Export'],control['Count'],control['Seed'])==('buffer',17,mode),'Positive control identity')
                heap(control,1,34);heap(observed,0,0)
    for profile in ['dev','release']:require(load(root/f'native/{profile}/rust-layout.json')==[32,8,0,16],'Rust actual borrowed configuration layout')
    layout=(root/'tools/layout.txt').read_text(encoding='utf-8-sig')
    require('struct TinyCsvParser.Native.OrdinalBoolConverter: size=32, align=8, Copy=True, default=False' in layout,'Sharpest actual borrowed configuration layout')
    return dict(InputsPerImplementation=count,OutputsPerImplementation=count*2,Implementations=6,TotalOutputs=count*12,
                AcceptedPerImplementation=accepted,NullsPerImplementation=nulls,OrderedRecordsSHA256=digest,
                IndependentUnicodeAndOrdinalOracle=True,CodeUnits=65536,CasesPerCodeUnit=13,CallerBufferObservations=32,
                BorrowedConversionObservations=64,PositiveControls=64,BorrowedAllocatorCalls=0,
                ConfigurationBytes=dict(Sharpest=32,Rust=32),PrimaryBaseline='Rust',TimingMeasured=False,ProcessMemoryMeasured=False,FullLanguageAcceptance=False)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',action='store_true');parser.add_argument('--output',type=Path,required=True)
    args=parser.parse_args();result=verify(args.directory,args.worktree);args.output.write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result))
