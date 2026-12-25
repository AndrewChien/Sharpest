"""Read-only replay of full UTF-16 Integer conversion records, native images and gate."""
from pathlib import Path
from collections import Counter
import argparse,copy,gzip,hashlib,json,re,struct,sys,xml.etree.ElementTree as ET
sys.dont_write_bytecode=True
PARENT_SHA='5AFD39C2AC18D44A3B935B89A6A6ABD08724E3F3AE395D668C60DEAE8322110E'

def require(ok,message):
    if not ok:raise ValueError(message)

def sha(data):return hashlib.sha256(data).hexdigest().upper()
def raw(root,name):
    p=root/name
    return p.read_bytes() if p.exists() else gzip.decompress(p.with_suffix(p.suffix+'.gz').read_bytes())
def read(root,name):return json.loads(raw(root,name).decode('utf-8-sig'))

def inputs():
    yield from ['','0','-0','+0','7','-7','+7','000000000000000007','-000000000000000007',
        '2147483647','2147483648','-2147483648','-2147483649','+2147483647','+2147483648',
        '0002147483647','-0002147483648','99999999999999999999','-99999999999999999999','+','-','++1','--1','+-1','-+1',
        ' 1','1 ','\t\n\v\f\r +1\t\n\v\f\r ',' \t',' + 1','- 1','1 2','1\0','1\0\0','1 \0','1\0 ','1\0 \0',
        '\x001','\0','\0\0',' \0','1_0','1.0','1e2','0x10','１２','١٢','−1','\ufeff1','\u00a01','1\u00a0',
        '\u00851','1\u0085','\u20001','1\u2000','\ud800','\udfff','1\ud800','\udfff1','😀','2147483647\0','-2147483648\r\n\0']
    for code in range(65536):
        c=chr(code)
        yield from [c,c+'1','1'+c,'1'+c+'\0','-'+c+'1','1\0'+c]
    alphabet=['0','1','9','+','-',' ','\t','\n','\r','\v','\f','\0','x','\u00a0','\u2000','\ud800','\udfff']
    for a in alphabet:
        for b in alphabet:
            for c in alphabet:yield a+b+c
    for offset in range(-64,65):yield from [str(-2147483648+offset),str(2147483647+offset)]
    state=0x1470057
    def next_():
        nonlocal state
        state=(state*1664525+1013904223)&0xffffffff;return state
    for _ in range(8192):
        bits=next_();number=bits if bits<0x80000000 else bits-0x100000000;value=str(number)
        yield value
        yield ' \t'+('-000'+value[1:] if number<0 else '+000'+value)+'\r\n\0\0'
        yield ''.join(chr(next_()>>16) for _ in range(next_()%25))
        yield ''.join(chr(48+next_()%10) for _ in range(1+next_()%32))
    for length in [17,255,256,257,4096,65536]:
        zeros='0'*length
        yield from [zeros,'-'+zeros+'2147483648',zeros+'2147483648',' \t+'+zeros+'7\n\0\0',zeros+'\ud800']

def oracle(text):
    match=re.fullmatch(r'[ \t\n\v\f\r]*([+-]?[0-9]+)[ \t\n\v\f\r]*\x00*',text)
    if not match:return (0,0)
    token=match[1];negative=token[0]=='-';digits=token.lstrip('+-').lstrip('0') or '0'
    if len(digits)>10:return (0,0)
    value=int(digits)*(-1 if negative else 1)
    return (1,value) if -2147483648<=value<=2147483647 else (0,0)

def pe(data):
    h=struct.unpack_from('<I',data,60)[0];require(data[h:h+4]==b'PE\0\0','Not PE')
    opt=h+24;require(struct.unpack_from('<H',data,opt)[0]==0x20b,'Not PE32+')
    start=opt+struct.unpack_from('<H',data,h+20)[0];sections=[]
    for i in range(struct.unpack_from('<H',data,h+6)[0]):
        at=start+40*i;size,rva,rs,offset=struct.unpack_from('<IIII',data,at+8)
        sections.append((data[at:at+8].rstrip(b'\0'),size,rva,rs,offset,struct.unpack_from('<I',data,at+36)[0]))
    def position(rva):
        for _,_,base,rs,offset,_ in sections:
            if base<=rva<base+rs:return offset+rva-base
        raise ValueError('RVA outside image')
    table=position(struct.unpack_from('<I',data,opt+112)[0]);count=struct.unpack_from('<I',data,table+24)[0]
    ft,nt,ot=struct.unpack_from('<III',data,table+28);exports={}
    unwind_rva,unwind_size=struct.unpack_from('<II',data,opt+112+24);unwind={}
    for i in range(0,unwind_size,12):
        begin,end,_=struct.unpack_from('<III',data,position(unwind_rva+i));unwind[begin]=end-begin
    for i in range(count):
        p=position(struct.unpack_from('<I',data,position(nt+4*i))[0]);name=data[p:data.index(0,p)].decode()
        ordinal=struct.unpack_from('<H',data,position(ot+2*i))[0];rva=struct.unpack_from('<I',data,position(ft+4*ordinal))[0]
        require(any(base<=rva<base+size and flags&0x20000000 for _,size,base,_,_,flags in sections),'Export outside executable image')
        exports[name]=dict(RVA=rva,UnwindBytes=unwind.get(rva))
    text=next(data[offset:offset+size] for name,size,_,_,offset,_ in sections if name==b'.text')
    return dict(Exports=exports,TextBytes=len(text),TextSHA256=sha(text))

def validate_records(root,name,rerun=None):
    data=gzip.decompress(raw(root,'records/'+name+'.bin.gz'));at=count=accepted=0
    for text in inputs():
        encoded=text.encode('utf-16-le','surrogatepass');length=len(encoded)//2
        require(at+length*2+12<=len(data),'Truncated result record')
        n=struct.unpack_from('<i',data,at)[0];at+=4
        require(n==length and data[at:at+n*2]==encoded,'Input coverage/order differs');at+=n*2
        actual=struct.unpack_from('<ii',data,at);at+=8;expected=oracle(text)
        require(actual==expected,'Result differs from independent integer oracle')
        if rerun is not None:
            import ctypes
            units=(ctypes.c_uint16*length).from_buffer_copy(encoded);value=ctypes.c_int(123)
            require((rerun(units,length,ctypes.byref(value)),value.value)==expected,'Archived native replay differs')
        count+=1;accepted+=expected[0]
    require(at==len(data),'Unexpected extra records')
    report=read(root,'records/'+name+'.json')
    require(report['Runtime']=='10.0.10' and report['Report']==dict(Implementation=name,Inputs=count,Accepted=accepted,Rejected=count-accepted,ResultsSHA256=sha(data)),'Saved report differs')
    return dict(Inputs=count,Accepted=accepted,Rejected=count-accepted,ResultsSHA256=sha(data))

def heap(row,allocations,size,hist):
    require(row['Allocations']==row['Frees']==allocations and row['Reallocations']==0,'Heap calls differ')
    require(row['TotalRequestedBytes']==row['PeakLiveRequestedBytes']==size and row['TotalResizeRequestedBytes']==0,'Heap requests differ')
    require(row['RemainingBlocks']==row['RemainingRequestedBytes']==0 and row['PeakLiveBlocks']==allocations and row['AllocationHistogram']==hist,'Heap balance/histogram differs')
    require(row['PeakLiveHeapBytes']>=size,'Heap extent smaller than requested')

def verify(root,worktree=False,rerun=False,gate=True):
    scope=read(root,'scope.json')
    require(scope['PrimaryBaseline']=='Rust' and scope['TimingMeasured'] is False and scope['ProcessMemoryMeasured'] is False and scope['FullAcceptance'] is False,'Scope differs')
    require(scope['CPU']=='x86-64' and scope['Profiles']==dict(dev=0,release=2) and scope['LTO'] is False and scope['PGO'] is False,'Codegen policy differs')
    reports={};code={};native_replayed=0
    reports['original']=validate_records(root,'original');reports['csharp']=validate_records(root,'csharp')
    for profile in ['dev','release']:
        for side in ['sharpest','rust']:
            label=side+'-'+profile;image=raw(root,f'native/{profile}/{side}.dll');code[label]=pe(image)
            require(set(code[label]['Exports'])=={'parse_utf16','buffer'},'Native export set differs')
            fn=None
            if rerun:
                import ctypes
                dll=ctypes.CDLL(str((root/f'native/{profile}/{side}.dll').resolve()));fn=dll.parse_utf16
                fn.argtypes=[ctypes.c_void_p,ctypes.c_int,ctypes.POINTER(ctypes.c_int)];fn.restype=ctypes.c_int
            reports[label]=validate_records(root,label,fn)
            if rerun:native_replayed+=reports[label]['Inputs']
            for length in [-1,0,1,17,65536]:
                for kind in range(4):
                    row=read(root,f'heap/{label}-{length}-{kind}.json')
                    output=-2 if length<0 else -1 if length==0 or kind==2 or kind==3 and length==1 else 7 if kind==1 else 0
                    size=max(length,0)*2;allocations=int(size>0);flag=8 if side=='sharpest' else 0
                    require((row['Export'],row['Count'],row['Seed'],row['Output'])==('buffer',length,kind,output),'Caller-buffer output/config differs')
                    heap(row,allocations,size,{f'{size}/{flag}':1} if size else {})
            for index,text in enumerate(['','123','-2147483648','2147483648',' \t+007\r\n\0','1\0 ','\ud800','0'*4096]):
                row=read(root,f'parse-heap/{label}-{index}.json');expected=oracle(text)
                require(row['Runtime']=='10.0.10' and row['Input']==list(map(ord,text)) and (int(row['Expected']),row['Value'])==expected,'Observed parse oracle/config differs')
                heap(row['Control'],1,17,{'17/0':1});heap(row['Observed'],0,0,{})
                require(row['Control']['Export']=='iat-control' and row['Observed']['Export']=='parse_utf16' and row['Observed']['Output']==expected[0],'Heap control/parse output differs')
    require(all(row==reports['original'] for row in reports.values()),'Implementations differ')
    result=dict(Verified=True,Reports=reports,NativeCode=code,BufferHeapObservations=80,CalibratedParserObservations=32,
                NativeReplayed=native_replayed,TimingMeasured=False,NewProcessMemory=False,FullAcceptance=False)
    if gate:
        parent=read(root,'parent-archive.json');require(sha(raw(root,'parent-archive.json'))==PARENT_SHA,'Parent binding differs')
        before=read(root,'gate/inputs-before.json');require(before==read(root,'gate/inputs-after.json'),'Gate input drift')
        for name,value in before.items():
            prefix='assemblies/' if '/bin/' in name else 'sources/'
            require(sha(raw(root,prefix+name))==value,'Gate snapshot differs: '+name)
            if worktree and prefix=='sources/':require(sha(Path(name).read_bytes())==value,'Worktree input differs: '+name)
        def tests(name):
            tree=ET.fromstring(gzip.decompress(raw(root,name)));counts=tree.find('.//{*}Counters').attrib
            require(counts['failed']==counts['notExecuted']=='0' and counts['total']==counts['passed'],'Incomplete gate')
            return int(counts['total']),Counter(e.attrib['testName'] for e in tree.findall('.//{*}UnitTestResult'))
        total,current=tests('gate/full.trx.gz');old,prior=tests('parent-full.trx.gz')
        require(total==9808 and old==9679 and not prior-current and sum((current-prior).values())==129,'Test retention differs')
        require(sha(raw(root,'parent-full.trx.gz'))==parent['Files']['gate/full.trx.gz'],'Parent test evidence differs')
        paths=list((root/'gate/examples').glob('*.exe'));require(len(paths)==40,'Native examples missing')
        for path in paths:
            if path.stem!='csv-int32':
                # The prior archive stores complete examples, not just code hashes.
                oldbytes=parent['Files']['gate/examples/'+path.name]
                require(sha(raw(root,'gate/parent-examples/'+path.name))==oldbytes,'Parent example binding differs')
                require(text_section(path.read_bytes())==text_section(raw(root,'gate/parent-examples/'+path.name)), 'Existing example code changed')
        sources=read(root,'sources/third_party/tinycsvparser/upstream.json')
        for name,row in sources['Files'].items():require(sha(raw(root,'sources/third_party/tinycsvparser/'+name))==row['SHA256'],'Upstream source differs')
        result.update(Tests=total,RetainedPrior=old,AddedTests=129,NativeExamples=40,UnchangedPriorExampleCode=39,GateInputs=len(before))
    return result

def text_section(data):
    h=struct.unpack_from('<I',data,60)[0];start=h+24+struct.unpack_from('<H',data,h+20)[0]
    for i in range(struct.unpack_from('<H',data,h+6)[0]):
        at=start+40*i
        if data[at:at+8].rstrip(b'\0')==b'.text':
            size=struct.unpack_from('<I',data,at+8)[0];offset=struct.unpack_from('<I',data,at+20)[0];return data[offset:offset+size]
    raise ValueError('No text section')

def check(root,worktree=False,rerun=False):
    manifest=read(root,'archive.json');files={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file() and p!=root/'archive.json'}
    require(manifest['Round']==147 and manifest['Frozen'] is True and files==set(manifest['Files']),'Archive file set differs')
    for name,value in manifest['Files'].items():require((root/name).resolve().is_relative_to(root.resolve()) and sha(raw(root,name))==value,'Frozen bytes differ: '+name)
    require(sum((root/name).stat().st_size for name in files)==manifest['CoveredBytes'],'Archive size differs')
    result=verify(root,worktree,rerun);expected=copy.deepcopy(result);expected['NativeReplayed']=0
    require(expected==read(root,'analysis.json'),'Saved analysis differs')
    return result

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path);p.add_argument('--worktree',action='store_true');p.add_argument('--rerun-native',action='store_true');p.add_argument('--output',type=Path)
    args=p.parse_args();result=check(args.directory,args.worktree,args.rerun_native);text=json.dumps(result,indent=2)+'\n'
    if args.output:args.output.write_text(text,encoding='utf-8')
    print('Evidence verified' if args.output else text)
