"""Replay every caller-buffer record and verify native ABI, source and gate evidence."""
import argparse
import gzip
import hashlib
import json
from pathlib import Path
import re
import runpy
import struct
import xml.etree.ElementTree as ET

LABELS=('CSharp','sharpest-dev','rust-dev','sharpest-release','rust-release')


def require(condition,message):
    if not condition: raise ValueError(message)


def sha(data): return hashlib.sha256(data).hexdigest().upper()


def inputs():
    for text in ('','a\t0','a\t7\n','a\t-0\r\n','中\t-2147483648','😀\t2147483647\r\n',
        'a\t2147483648','a\t-2147483649','a\t+0007\nb\t-0002','a\t2147483647\nb\t1',
        'a\t-2147483648\nb\t-1','a\t2147483647\nb\t-2147483648\nc\t1','\n','\r\n','\t1','a',
        'a\t','a\t+','a\t1\r','a\t1\r\r\n','a\t1\n\n','a\t1\nb\t0x10','a\t1\nb\t 2',
        'a\0\t1','a\rb\t1','a\t1\t2','a\t1\nb\t2\r\n','a\t1\nb\t-1\nc\t0',
        'é\t1','\uFEFFa\t1','\0\t0','a\t１２'):
        yield text.encode('utf-8')
    for byte in range(256):
        yield bytes([byte,9,49]);yield bytes([65,9,byte])
    for invalid in (b'\xc0\x80',b'\xed\xa0\x80',b'\xf4\x90\x80\x80',b'\xe2\x82',b'\xff'):
        yield invalid+b'\t1'
    state=0x5EED4129

    def next_word():
        nonlocal state
        state=(1664525*state+1013904223)%2**32
        return state

    for index in range(2048):
        count=next_word()%9
        parts=[]
        for j in range(count):
            label=('temperature','中','😀','é')[next_word()%4]
            number=next_word();number=number if number<2**31 else number-2**32
            line=label+'\t'+str(number)
            if j<count-1 or index%2: line+='\n' if next_word()%2==0 else '\r\n'
            parts.append(line)
        data=''.join(parts).encode('utf-8')
        yield data
        if not data: yield b'\0'
        else:
            damaged=bytearray(data);at=next_word()%len(data);damaged[at]=next_word()>>24;yield bytes(damaged)
    for _ in range(1024):
        yield bytes(next_word()>>24 for _ in range(next_word()%65))
    yield '中\t'.encode('utf-8')+b'0'*65536+b'7\n'
    yield b'a'*65536+b'\t1\r\n'


def oracle(data):
    lines=data.split(b'\n')
    if not data: return 1,0,0,-1
    if data.endswith(b'\n'): lines.pop()
    total=count=start=0
    for index,line in enumerate(lines):
        wire_length=len(line)
        has_newline=index<len(lines)-1 or data.endswith(b'\n')
        if has_newline and line.endswith(b'\r'): line=line[:-1]
        pieces=line.split(b'\t')
        if len(pieces)!=2 or not pieces[0] or b'\0' in pieces[0] or b'\r' in pieces[0]: return 0,0,0,start
        try: pieces[0].decode('utf-8','strict')
        except UnicodeDecodeError: return 0,0,0,start
        token=pieces[1]
        if re.fullmatch(rb'[+-]?[0-9]+',token) is None: return 0,0,0,start
        negative=token.startswith(b'-')
        digits=(token[1:] if token[:1] in (b'+',b'-') else token).lstrip(b'0') or b'0'
        if len(digits)>10: return 0,0,0,start
        value=int(digits)*(-1 if negative else 1)
        if not -2**31<=value<2**31 or not -2**31<=total+value<2**31: return 0,0,0,start
        total+=value;count+=1;start+=wire_length+1
    return 1,total,count,-1


def import_info(data):
    pe=struct.unpack_from('<I',data,0x3c)[0];optional=pe+24
    count=struct.unpack_from('<H',data,pe+6)[0];size=struct.unpack_from('<H',data,pe+20)[0]
    sections=[struct.unpack_from('<IIII',data,optional+size+i*40+8) for i in range(count)]

    def at(rva):
        for extent,base,raw_size,raw in sections:
            if base<=rva<base+max(extent,raw_size): return raw+rva-base
        raise ValueError('bad native RVA')

    def text(rva): return data[at(rva):].split(b'\0',1)[0].decode('ascii')
    directory=struct.unpack_from('<I',data,optional+120)[0]
    imports={}
    pos=at(directory)
    while any(data[pos:pos+20]):
        lookup,_,_,name,thunk=struct.unpack_from('<IIIII',data,pos)
        slot=at(lookup or thunk);symbols=[]
        while value:=struct.unpack_from('<Q',data,slot)[0]:
            require(value<2**63,'unexpected ordinal import')
            symbols.append(text(value+2));slot+=8
        imports[text(name)]=symbols;pos+=20
    return dict(Imports=imports,ClrDirectory=struct.unpack_from('<II',data,optional+224),Entry=struct.unpack_from('<I',data,optional+16)[0])


def verify(root,worktree=False,overlay=None):
    overlay=overlay or {}
    def raw(name): return overlay[name] if name in overlay else (root/name).read_bytes()
    def read(name): return json.loads(raw(name).decode('utf-8-sig'))
    origin=read('provenance.json')
    require(origin['PrimaryBaseline']=='Rust' and origin['FullAcceptance'] is False,'wrong acceptance')
    require(origin['TimingMeasured'] is False and origin['ProcessMemoryMeasured'] is False,'unmeasured performance claim')
    require(origin['Target']=='x86_64-pc-windows-msvc' and origin['CPU']=='x86-64','wrong target')
    require(origin['Profiles']=={'dev':0,'release':2} and origin['SharpestLLVM']=='20.1.2','wrong profiles')
    require('release: 1.98.1' in origin['RustVersion'] and 'LLVM version: 22.1.8' in origin['RustVersion'],'wrong Rust')
    require(origin['LTO'] is False and origin['PGO'] is False,'wrong optimization scope')
    for name,value in origin['SourceSHA256'].items():
        require(sha(raw('sources/'+name))==value,'changed source: '+name)
        if worktree: require(sha((Path.cwd()/name).read_bytes())==value,'worktree differs: '+name)
    for name,value in origin['CompilerSHA256'].items():
        require(sha(raw('compiler/'+Path(name).name))==value,'changed compiler')
    for name in ('host','example-host'):
        require(read(name+'/Host.runtimeconfig.json')['runtimeOptions']['framework']==
            {'name':'Microsoft.NETCore.App','version':'10.0.10'},'wrong host runtime')
    commands=origin['Commands']
    expected={'tools/rust.txt','tools/dotnet.txt','tools/host-build.txt','tools/example-host-build.txt','records/CSharp.json'}
    expected.update(f'tools/{kind}-{p}.txt' for p in ('dev','release') for kind in ('sharpest','rust','disasm'))
    expected.update(f'records/{label}.json' for label in LABELS[1:])
    expected.update(f'guard/{label}.json' for label in LABELS[1:])
    expected.update(f'file-runs/{label}-{name}.json' for label in LABELS[1:] for name in ('sample','empty','invalid','overflow'))
    require(len(commands)==len(expected) and {c['Log'] for c in commands}==expected,'incomplete commands')
    require(all(c['ExitCode']==c['ExpectedExitCode'] for c in commands),'failed collection command')
    for profile,level in (('dev',0),('release',2)):
        rust=next(c['Arguments'] for c in commands if c['Log']==f'tools/rust-{profile}.txt')
        require(f'opt-level={level}' in rust and 'target-cpu=x86-64' in rust and 'panic=abort' in rust,'wrong Rust command')
        sharp=next(c['Arguments'] for c in commands if c['Log']==f'tools/sharpest-{profile}.txt')
        require(sharp[sharp.index('--profile')+1]==profile and 'summarize=Sharpest.Records.Api.Summarize' in sharp,'wrong Sharpest export/profile')
        for impl in ('sharpest','rust'):
            label=f'{impl}-{profile}';command=next(c['Arguments'] for c in commands if c['Log']==f'records/{label}.json')
            require(command[-2]==label and command[-3].replace('\\','/').endswith(f'/native/{profile}/{impl}.dll') and
                command[-1].replace('\\','/').endswith(f'/records/{label}.gz'),'wrong probe DLL association')
    corpus=list(inputs());require(len(corpus)==5671,'wrong corpus count')
    packed=b''.join(struct.pack('<i',len(data))+data+struct.pack('<iiii',*oracle(data)) for data in corpus)
    accepted=sum(oracle(data)[0] for data in corpus)
    for label in LABELS:
        stream=gzip.decompress(raw(f'records/{label}.gz'));report=read(f'records/{label}.json')
        require(stream==packed,'input coverage/order/output mismatch: '+label)
        require(report==dict(Implementation=label,Inputs=len(corpus),Accepted=accepted,Rejected=len(corpus)-accepted,
            ResultsSHA256=sha(stream)),'wrong report: '+label)
    files={'sample':raw('sources/examples/int32-records/sample.tsv')}
    files.update((name,raw(f'files/{name}.tsv')) for name in ('empty','invalid','overflow'))
    for label in LABELS[1:]:
        for name,data in files.items():
            ok,total,count,error=oracle(data)
            require(read(f'file-runs/{label}-{name}.json')==dict(Success=bool(ok),Sum=total,Count=count,ErrorOffset=error),'wrong real file result')
            command=next(c for c in commands if c['Log']==f'file-runs/{label}-{name}.json')
            require(command['ExitCode']==(0 if ok else 1),'wrong file exit status')
        guards=read(f'guard/{label}.json')
        expected_guards=[]
        for length in (0,1,2,3,7,15,16,17,31,32,33,255,256,257,4095,4096):
            for side in (0,1):
                for invalid in (0,1):
                    data=bytearray(b'a'*length)
                    if length>=3: data[-2:]=b'\t1'
                    if length and invalid: data[-1]=255
                    ok,total,count,error=oracle(bytes(data))
                    expected_guards.append(dict(Length=length,Side=side,InvalidTail=invalid,InputSHA256=sha(data),
                        Output=dict(Success=bool(ok),Sum=total,Count=count,ErrorOffset=error)))
        require(guards==expected_guards,'wrong read-only/guard-page inputs or results')
        command=next(c for c in commands if c['Log']==f'guard/{label}.json')
        profile=label.split('-')[1];impl=label.split('-')[0]
        require(command['Arguments'][-2]=='guard' and command['Arguments'][-1].replace('\\','/').endswith(f'/native/{profile}/{impl}.dll'),
            'wrong guard-page actual DLL')
    pe=runpy.run_path(str(Path(__file__).with_name('verify-ref-local-codegen.py')))['pe_text']
    native={}
    for profile in ('dev','release'):
        metadata=read(f'native/{profile}/codegen/manifest.json')
        require(metadata['PrimaryBaseline']=='Rust' and [r['Implementation'] for r in metadata['Binaries']]==['sharpest','rust'],'wrong disassembly set')
        for row in metadata['Binaries']:
            path=f"native/{profile}/{row['Implementation']}.dll"
            require(sha(raw(path))==row['SHA256'],'changed actual disassembled DLL')
            _,native[profile+'/'+row['Implementation']]=pe(root/path,('summarize',))
        dll=raw(f'native/{profile}/sharpest.dll');info=import_info(dll)
        require(info==dict(Imports={'KERNEL32.dll':['ExitProcess']},ClrDirectory=(0,0),Entry=0),'unexpected Sharpest runtime imports/CLR/startup')
        ir=raw(f'native/{profile}/sharpest.codegen.ll').decode('utf-8-sig')
        require(not re.search(r'@(HeapAlloc|HeapReAlloc|HeapFree|malloc|calloc|realloc|free|sharpest_alloc)\b',ir),'unexpected parsing allocator')
        calls=set(re.findall(r'\bcall\b[^\n@]*@([^ (]+)\(',ir))
        require(all(name=='ExitProcess' or name.startswith('llvm.') or re.fullmatch(r's[0-9]+',name) for name in calls),'unexpected Sharpest helper call')
        wrapper=raw(f'native/{profile}/sharpest.ll').decode('utf-8-sig').split('define i32 @sharpest_export_summarize',1)[1]
        require('(ptr %a0_data, i32 %a0_length, i32 %a1)' in wrapper and 'noalias' not in wrapper and
            'icmp slt i32 %a0_length, 0' in wrapper and 'icmp eq ptr %a0_data, null' in wrapper and
            'label %invalid, label %valid' in wrapper,'missing descriptor/alias checks')
    parent,previous=pe(root/'regression/parent-sharpest.dll',('packed','zeros'))
    current,current_info=pe(root/'regression/sharpest.dll',('packed','zeros'))
    regression=read('regression/result.json')
    require(parent==current and previous==current_info==regression['Info'] and regression['IdenticalText'] is True,'old integer ABI changed')
    require(sha(raw('regression/parent-sharpest.dll'))==regression['ParentSHA256'] and
        sha(raw('regression/sharpest.dll'))==regression['CurrentSHA256'],'wrong regression DLLs')
    result=dict(PrimaryBaseline='Rust',FullAcceptance=False,InputsEach=len(corpus),AcceptedEach=accepted,
        RejectedEach=len(corpus)-accepted,Implementations=5,RecordOutputs=len(corpus)*5,ScalarOutputs=len(corpus)*20,
        FileRuns=16,ReadOnlyGuardCases=256,ResultsSHA256=sha(packed),Native=native,SharpestImports={'KERNEL32.dll':['ExitProcess']},
        OldIntegerAbiTextBytes=len(current),OldIntegerAbiUnchanged=True,TimingMeasured=False,ProcessMemoryMeasured=False)
    if (root/'verification/tested-inputs.json').is_file():
        frozen=read('verification/tested-inputs.json')
        require(len(frozen)==208 and frozen==read('verification/tested-inputs-after.json'),'full gate input set differs')
        for name,value in frozen.items():
            require(sha(raw('verification/inputs/'+name))==value,'changed tested input')
            if worktree: require(sha((Path.cwd()/name).read_bytes())==value,'tested worktree input differs: '+name)
        for name,value in origin['CompilerSHA256'].items(): require(frozen[name]==value,'primary/regression compiler differs')
        tests=ET.fromstring(raw('verification/full-release.trx')).findall('.//{*}UnitTestResult')
        require(len(tests)==6666 and all(t.get('outcome')=='Passed' for t in tests),'full regression incomplete')
        focused=[t for t in tests if 'ReadOnlyBufferExportTests.' in t.get('testName','') or 'Int32RecordTests.' in t.get('testName','')]
        require(len(focused)==88,'focused tests missing')
        prior=ET.fromstring(raw('verification/focused.trx')).findall('.//{*}UnitTestResult')
        require(len(prior)==88 and all(t.get('outcome')=='Passed' for t in prior) and
            {t.get('testName') for t in prior}=={t.get('testName') for t in focused},'focused and full regression differ')
        require(sum('Invalid_descriptor_aborts_before_unused_body' in t.get('testName','') for t in focused)==6,'descriptor abort coverage missing')
        require(sum('Scanning_foreign_bytes_stops_at_guard_page' in t.get('testName','') for t in focused)==2,'guard-page coverage missing')
        log=raw('verification/full-gate.log').decode('utf-8-sig')
        require(log.count('已生成 ')==28 and '验证通过：构建、回归套件与原生示例。' in log,'full native example gate incomplete')
        script=raw('verification/inputs/eng/verify.ps1').decode('utf-8-sig')
        examples=re.findall(r"'([^']+)'",re.search(r'foreach \(\$exampleName in @\((.*?)\)\)',script).group(1))+['strings','utf8','utf8-int32','int32-records']
        require(read('verification/examples.json')==examples and len(set(examples))==28 and
            {p.stem for p in (root/'verification/examples').glob('*.exe')}==set(examples),'wrong native example products')
        result.update(Tests=len(tests),FocusedTests=len(focused),NativeExamples=28,TestedInputs=len(frozen))
    return result


def damage_checks(root):
    def read(name): return json.loads((root/name).read_text(encoding='utf-8-sig'))
    def encoded(value): return json.dumps(value).encode('utf-8')
    cases=[]
    for key,value in (('PrimaryBaseline','NET'),('FullAcceptance',True),('TimingMeasured',True),
        ('CPU','native'),('Profiles',{'dev':2,'release':2}),('RustVersion',['release: 1.98.0'])):
        origin=read('provenance.json');origin[key]=value;cases.append((key,{'provenance.json':encoded(origin)}))
    label='sharpest-release';stream=gzip.decompress((root/f'records/{label}.gz').read_bytes())
    for name,changed in (('missing-record',stream[:-20]),('duplicate-record',stream[:20]+stream),
        ('wrong-sum-with-new-digest',stream[:8]+struct.pack('<i',1)+stream[12:]),
        ('equal-sum-errors-with-new-digest',stream[:8]+struct.pack('<i',1)+stream[12:31]+struct.pack('<i',-1)+stream[35:]),
        ('wrong-length',struct.pack('<i',1)+stream[4:])):
        report=read(f'records/{label}.json');report['ResultsSHA256']=sha(changed)
        cases.append((name,{f'records/{label}.gz':gzip.compress(changed),f'records/{label}.json':encoded(report)}))
    file='file-runs/sharpest-release-invalid.json';row=read(file);row['ErrorOffset']=0
    cases.append(('wrong-error-line',{file:encoded(row)}))
    guard='guard/sharpest-release.json';rows=read(guard)
    cases.append(('missing-guard-case',{guard:encoded(rows[:-1])}))
    rows=read(guard);rows[-1]['Output']['ErrorOffset']=3
    cases.append(('wrong-guard-result',{guard:encoded(rows)}))
    rows=read(guard);rows[0]['Side']=1
    cases.append(('duplicate-guard-side',{guard:encoded(rows)}))
    for title,path in (('changed-source','sources/lib/Sharpest.Text/Int32Records.sp'),
        ('changed-native','native/release/sharpest.dll'),('changed-compiler','compiler/Sharpest.Compiler.dll')):
        cases.append((title,{path:b'changed'}))
    origin=read('provenance.json');command=next(c for c in origin['Commands'] if c['Log']=='tools/sharpest-release.txt')
    command['Arguments']=[x.replace('summarize=','wrong=') for x in command['Arguments']]
    cases.append(('wrong-export',{'provenance.json':encoded(origin)}))
    rejected=[]
    for name,overlay in cases:
        try: verify(root,overlay=overlay)
        except ValueError: rejected.append(name)
        else: raise ValueError('damaged evidence accepted: '+name)
    return rejected


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',action='store_true');parser.add_argument('--damage-checks',action='store_true')
    args=parser.parse_args();root=args.directory
    if (root/'archive.json').is_file():
        manifest=json.loads((root/'archive.json').read_text(encoding='utf-8-sig'))
        require(set(manifest)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},'incomplete archive')
        for name,value in manifest.items(): require(sha((root/name).read_bytes())==value,'archive file changed: '+name)
    result=verify(root,args.worktree)
    if args.damage_checks: result['RejectedDamagedCases']=damage_checks(root)
    print(json.dumps(result,indent=2))
