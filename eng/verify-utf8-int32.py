"""Independently replay complete Int32 records, native heap evidence and optional full gate."""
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
LENGTHS=(-1,0,1,2,9,10,11,16,17,257,4096,65536)


def require(condition,message):
    if not condition:
        raise ValueError(message)


def digest(data):
    return hashlib.sha256(data).hexdigest().upper()


def inputs():
    yield b''
    for a in range(256):
        yield bytes([a])
    for a in range(256):
        for b in range(256):
            yield bytes([a,b])
    for text in ('2147483647','2147483648','-2147483648','-2147483649','+2147483647',
        '+2147483648','-0002147483648','000002147483647','000002147483648','9999999999999999',
        '1\0','1\0\0',' 1','1 ','\t1','1\r\n','1_0','0x10','1e2','1.0','++1','+-1','-+1','--1',
        '１２','١٢','−1','\uFEFF1'):
        yield text.encode('utf-8')
    for offset in range(-32,33):
        yield str(-2147483648+offset).encode('ascii')
        yield str(2147483647+offset).encode('ascii')
    state=0x51637A29

    def next_word():
        nonlocal state
        state=(1664525*state+1013904223)%2**32
        return state

    for _ in range(8192):
        number=next_word()
        if number>=2**31:
            number-=2**32
        text=str(number)
        yield text.encode('ascii')
        yield (('-00'+text[1:]) if number<0 else ('+00'+text)).encode('ascii')
    for _ in range(8192):
        yield bytes(next_word()>>24 for _ in range(next_word()%17))
    for index in range(8192):
        data=bytearray(48+next_word()%10 for _ in range(3+next_word()%14))
        if index%2:
            data[0]=43 if index%4==1 else 45
        yield bytes(data)


def parse(data):
    if re.fullmatch(rb'[+-]?[0-9]+',data) is None:
        return 0,0
    # Strip zeros before Python's arbitrary-precision conversion; independent of
    # the implementation's negative Int32 accumulation and the C# Int64 oracle.
    negative=data.startswith(b'-')
    digits=data[1:] if data[:1] in (b'+',b'-') else data
    digits=digits.lstrip(b'0') or b'0'
    if len(digits)>10:
        return 0,0
    value=int(digits)*(-1 if negative else 1)
    return (1,value) if -2**31<=value<2**31 else (0,0)


def long_output(length,kind):
    if length<0:
        return -2
    data=bytearray(b'0'*length)
    if data:
        if kind in (1,3): data[-1]=55
        if kind==2: data[-1]=120
        if kind==3: data[0]=45
    ok,value=parse(bytes(data))
    return value if ok else -1


def verify(root,worktree=False,overlay=None):
    overlay=overlay or {}

    def raw(name):
        return overlay[name] if name in overlay else (root/name).read_bytes()

    def read(name):
        return json.loads(raw(name).decode('utf-8-sig'))

    origin=read('provenance.json')
    require(origin['PrimaryBaseline']=='Rust' and origin['FullAcceptance'] is False,'wrong acceptance')
    require(origin['TimingMeasured'] is False and origin['ProcessMemoryMeasured'] is False,'unsupported measurement claim')
    require(origin['Target']=='x86_64-pc-windows-msvc' and origin['CPU']=='x86-64','wrong native target')
    require(origin['SharpestLLVM']=='20.1.2' and origin['Profiles']=={'dev':0,'release':2},'wrong Sharpest profile')
    require('release: 1.98.1' in origin['RustVersion'] and 'LLVM version: 22.1.8' in origin['RustVersion'],'wrong Rust toolchain')
    require(origin['LTO'] is False and origin['PGO'] is False,'wrong optimization scope')
    for name,value in origin['SourceSHA256'].items():
        require(digest(raw('sources/'+name))==value,'changed source: '+name)
        if worktree:
            require(digest((Path.cwd()/name).read_bytes())==value,'changed worktree source: '+name)
    for name,value in origin['CompilerSHA256'].items():
        require(digest(raw('compiler/'+Path(name).name))==value,'changed compiler: '+name)
    commands=origin['Commands']
    expected_logs={'tools/rust.txt','tools/dotnet.txt','tools/rust-sysroot.txt',
        'tools/host-build.txt','tools/heap-host-build.txt','records/CSharp.json'}
    expected_logs.update(f'tools/{kind}-{profile}.txt' for profile in ('dev','release') for kind in ('sharpest','rust','disasm'))
    expected_logs.update(f'records/{label}.json' for label in LABELS[1:])
    expected_logs.update(f'heap/{label}-{n}-{k}.json' for label in LABELS[1:] for n in (-1,0,1,17,65536) for k in range(4))
    require(len(commands)==len(expected_logs) and {row['Log'] for row in commands}==expected_logs and
        all(row['ExitCode']==0 for row in commands),'incomplete collection commands')
    for profile,level in (('dev',0),('release',2)):
        rust=next(row['Arguments'] for row in commands if row['Log']==f'tools/rust-{profile}.txt')
        require('opt-level='+str(level) in rust and 'target-cpu=x86-64' in rust and 'panic=abort' in rust,'wrong Rust command')
        sharp=next(row['Arguments'] for row in commands if row['Log']==f'tools/sharpest-{profile}.txt')
        require(sharp[sharp.index('--profile')+1]==profile and
            'packed=Sharpest.Int32Parsing.Kernels.Packed' in sharp and
            'zeros=Sharpest.Int32Parsing.Kernels.Zeros' in sharp,'wrong Sharpest exports/profile')
        for implementation in ('sharpest','rust'):
            label=f'{implementation}-{profile}'
            command=next(row['Arguments'] for row in commands if row['Log']==f'records/{label}.json')
            require(command[-2]==label and command[-3].replace('\\','/').endswith(f'/native/{profile}/{implementation}.dll') and
                command[-1].replace('\\','/').endswith(f'/records/{label}.gz'),'wrong actual probe DLL/record association')
    runtime=read('heap-host/Host.runtimeconfig.json')['runtimeOptions']['framework']
    require(runtime=={'name':'Microsoft.NETCore.App','version':'10.0.10'},'wrong heap-host runtime requirement')
    vectors=list(inputs())
    require(len(vectors)==98719,'unexpected corpus size')
    expected=bytearray()
    accepted=0
    for data in vectors:
        ok,value=parse(data)
        accepted+=ok
        expected.extend(bytes([len(data)])+data.ljust(16,b'\0')+struct.pack('<ii',ok,value))
    expected_hash=digest(expected)
    for label in LABELS:
        report=read(f'records/{label}.json')
        stream=gzip.decompress(raw(f'records/{label}.gz'))
        require(report['Implementation']==label and report['PackedCases']==len(vectors),'wrong implementation/corpus count')
        require(len(stream)==25*len(vectors),'missing/extra fixed record')
        require(stream==expected,'input coverage/order or result differs: '+label)
        require(report['ResultsSHA256']==digest(stream)==expected_hash,'wrong result digest')
        require((report['Accepted'],report['Rejected'])==(accepted,len(vectors)-accepted),'wrong acceptance counts')
        require(report['Outputs']==[dict(Length=n,Kind=k,Actual=long_output(n,k)) for n in LENGTHS for k in range(4)],'wrong long outputs')
    heap_names={f'{label}-{n}-{k}.json' for label in LABELS[1:] for n in (-1,0,1,17,65536) for k in range(4)}
    require({p.name for p in (root/'heap').glob('*.json')}==heap_names,'missing/extra heap observations')
    for label in LABELS[1:]:
        for n in (-1,0,1,17,65536):
            for k in range(4):
                row=read(f'heap/{label}-{n}-{k}.json')
                count=int(n>0)
                require((row['PrimaryBaseline'],row['Export'],row['Count'],row['Seed'],row['Output'])==
                    ('Rust','zeros',n,k,long_output(n,k)),'wrong heap invocation/output')
                require((row['Allocations'],row['Frees'],row['Reallocations'],row['PeakLiveBlocks'])==
                    (count,count,0,count),'unexpected parser allocation or release')
                require((row['TotalRequestedBytes'],row['PeakLiveRequestedBytes'])==(max(n,0),max(n,0)),'wrong buffer bytes')
                require(row['PeakLiveHeapBytes']>=max(n,0),'invalid HeapSize extent')
                require(row['RemainingBlocks']==row['RemainingRequestedBytes']==row['TotalResizeRequestedBytes']==0,'residual heap/reallocation')
                flags=8 if label.startswith('sharpest') else 0
                require(row['AllocationHistogram']==({f'{n}/{flags}':1} if n>0 else {}),'wrong allocation flags/histogram')
    pe=runpy.run_path(str(Path(__file__).with_name('verify-ref-local-codegen.py')))['pe_text']
    native={}
    for profile in ('dev','release'):
        metadata=read(f'native/{profile}/codegen/manifest.json')
        require(metadata['PrimaryBaseline']=='Rust','wrong disassembly baseline')
        require([row['Implementation'] for row in metadata['Binaries']]==['sharpest','rust'],'wrong disassembly DLL set')
        for row in metadata['Binaries']:
            name=f"native/{profile}/{row['Implementation']}.dll"
            require(digest(raw(name))==row['SHA256'],'changed actual disassembled DLL')
            _,native[profile+'/'+row['Implementation']]=pe(root/name,('packed','zeros'))
    dev=raw('native/dev/sharpest.codegen.ll').decode('utf-8-sig')
    parser=re.search(r'^define internal i1 @s0\([^\n]*\n(.*?)^\}',dev,re.M|re.S)
    require(parser is not None,'missing standalone parser IR')
    calls=set(re.findall(r'\bcall\b[^\n@]*@([^ (]+)\(',parser.group(1)))
    require(calls<= {'ExitProcess','llvm.lifetime.start.p0','llvm.lifetime.end.p0'},'parser has unexpected runtime/heap call')
    result=dict(PrimaryBaseline='Rust',FullAcceptance=False,PackedCasesEach=len(vectors),AcceptedEach=accepted,
        RejectedEach=len(vectors)-accepted,Implementations=len(LABELS),PackedRecords=len(vectors)*len(LABELS),
        LongOutputs=len(LENGTHS)*4*len(LABELS),HeapObservations=len(heap_names),ResultsSHA256=expected_hash,
        Native=native,StandaloneParserCallTargets=sorted(calls),TimingMeasured=False,ProcessMemoryMeasured=False)
    gate=root/'verification/tested-inputs.json'
    if gate.is_file():
        frozen=read('verification/tested-inputs.json')
        require(len(frozen)==200,'unexpected full gate input set')
        require(frozen==read('verification/tested-inputs-after.json'),'gate inputs changed while testing')
        tested=read('verification/tested-inputs-before-tests.json')
        require(tested==read('verification/tested-inputs-after-tests.json'),'full regression inputs changed')
        changed={name for name in set(tested)|set(frozen) if tested.get(name)!=frozen.get(name)}
        require(changed=={'examples/utf8-int32/Program.sp'},'unexpected change after full regression')
        require(digest(raw('verification/original-example.sp'))==tested['examples/utf8-int32/Program.sp'],'missing original failed example')
        for name,value in frozen.items():
            require(digest(raw('verification/inputs/'+name))==value,'changed gate input: '+name)
            if worktree:
                require(digest((Path.cwd()/name).read_bytes())==value,'changed tested worktree input: '+name)
        for name,value in origin['CompilerSHA256'].items():
            require(frozen[name]==value,'primary/gate compiler differs')
        tests=ET.fromstring(raw('verification/full-release.trx')).findall('.//{*}UnitTestResult')
        require(len(tests)==6578 and all(t.get('outcome')=='Passed' for t in tests),'incomplete full regression')
        require(sum('Utf8Int32Tests.' in t.get('testName','') for t in tests)==87,'missing parser tests')
        focused=ET.fromstring(raw('verification/focused.trx')).findall('.//{*}UnitTestResult')
        require(len(focused)==87 and all(t.get('outcome')=='Passed' for t in focused) and
            {t.get('testName') for t in focused}<={t.get('testName') for t in tests},'focused/full test set differs')
        first=raw('verification/full-gate-first.log').decode('utf-8-sig')
        require(first.count('已生成 ')==26 and 'error SHP1002:' in first and 'Utf8Parser.TryParseInt32' in first,'missing first example failure')
        log=raw('verification/final-examples.log').decode('utf-8-sig')
        require(log.count('已生成 ')==27 and '原生示例复验通过：27 个；编译器与测试源码未改。' in log,'incomplete native example gate')
        script=raw('verification/inputs/eng/verify.ps1').decode('utf-8-sig')
        phase=script[script.index('    foreach ($exampleName'):script.index("    Write-Output '验证通过")]
        expected_phase="$ErrorActionPreference='Stop'\n"+phase+"    Write-Output '原生示例复验通过：27 个；编译器与测试源码未改。'\n"
        require(raw('verification/rerun-examples.ps1').decode('utf-8').replace('\r\n','\n')==expected_phase.replace('\r\n','\n'),
            'example rerun differs from full gate example phase')
        examples=re.findall(r"'([^']+)'",re.search(r'foreach \(\$exampleName in @\((.*?)\)\)',script).group(1))+['strings','utf8','utf8-int32']
        require(read('verification/examples.json')==examples and len(set(examples))==27,'wrong example manifest')
        require({p.stem for p in (root/'verification/examples').glob('*.exe')}==set(examples),'missing native example products')
        result.update(Tests=len(tests),NativeExamples=27,TestedInputs=len(frozen),
            StableInputsAfterFullTests=199,RepairedExample='examples/utf8-int32/Program.sp',FullSingleInvocationGate=False)
    return result


def damage_checks(root):
    def encoded(value): return json.dumps(value).encode('utf-8')
    def read(name): return json.loads((root/name).read_text(encoding='utf-8-sig'))
    cases=[]
    for key,value in (('PrimaryBaseline','NET'),('FullAcceptance',True),('TimingMeasured',True),
                      ('Profiles',{'dev':2,'release':2}),('RustVersion',['release: 1.98.0']),('CPU','native')):
        changed=read('provenance.json');changed[key]=value
        cases.append((key,{'provenance.json':encoded(changed)}))
    label='sharpest-release'
    records=gzip.decompress((root/f'records/{label}.gz').read_bytes())
    for title,changed in (('missing-vector',records[:-25]),('duplicate-vector',records[:25]+records[:-25]),
        ('wrong-output-with-new-digest',records[:21]+struct.pack('<i',1)+records[25:]),
        ('equal-sum-errors-with-new-digest',records[:21]+struct.pack('<i',1)+records[25:46]+struct.pack('<i',-1)+records[50:]),
        ('wrong-padding-with-new-digest',records[:1]+b'1'+records[2:])):
        report=read(f'records/{label}.json');report['ResultsSHA256']=digest(changed)
        cases.append((title,{f'records/{label}.gz':gzip.compress(changed),f'records/{label}.json':encoded(report)}))
    report=read(f'records/{label}.json');report['Outputs'][-1]['Actual']=0
    cases.append(('wrong-long-output',{f'records/{label}.json':encoded(report)}))
    heap='heap/sharpest-release-65536-3.json'
    for key,value in (('Allocations',2),('Output',0),('RemainingRequestedBytes',1),('AllocationHistogram',{'65536/0':1})):
        row=read(heap);row[key]=value
        cases.append((key,{heap:encoded(row)}))
    cases.extend([('changed-source',{'sources/lib/Sharpest.Text/Utf8Parser.sp':b'changed'}),
                  ('changed-native',{'native/release/rust.dll':b'changed'})])
    origin=read('provenance.json')
    command=next(row for row in origin['Commands'] if row['Log']=='tools/sharpest-release.txt')
    command['Arguments']=[value.replace('zeros=','wrong=') for value in command['Arguments']]
    cases.append(('wrong-export',{'provenance.json':encoded(origin)}))
    rejected=[]
    for name,overlay in cases:
        try:
            verify(root,overlay=overlay)
        except ValueError:
            rejected.append(name)
        else:
            raise ValueError('damaged evidence accepted: '+name)
    return rejected


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',action='store_true')
    parser.add_argument('--damage-checks',action='store_true')
    args=parser.parse_args()
    archive=args.directory/'archive.json'
    if archive.is_file():
        manifest=json.loads(archive.read_text(encoding='utf-8-sig'))
        files={p.relative_to(args.directory).as_posix() for p in args.directory.rglob('*') if p.is_file()}-{'archive.json'}
        require(set(manifest)==files,'incomplete archive')
        for name,value in manifest.items():
            require(digest((args.directory/name).read_bytes())==value,'archive file changed: '+name)
    result=verify(args.directory,args.worktree)
    if args.damage_checks:
        result['RejectedDamagedCases']=damage_checks(args.directory)
    print(json.dumps(result,indent=2))
