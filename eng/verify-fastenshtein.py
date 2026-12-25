"""Replay UTF-16 migration evidence with an independent full-matrix DP oracle."""
import argparse
from collections import Counter
from functools import cache
import gzip
import hashlib
import json
from pathlib import Path
import runpy
import struct
import xml.etree.ElementTree as ET

PE=runpy.run_path(str(Path(__file__).with_name('verify-ref-local-codegen.py')))['pe_text']
LABELS=['CSharp','sharpest-dev','rust-dev','sharpest-release','rust-release']
COMMIT='4083e7423c058e28ab1a517729524761807e1e44'
UPSTREAM={
    'StaticLevenshtein.cs':'5A5D32BF4819BDA71D2320918704907F1F2B85A75967CA806F4170110EB90C4D',
    'Levenshtein.cs':'38CFC2E4F706DD0E803C1DA5A39D51111E44FAF893702BAD216500499232E4FA',
    'LICENSE':'9407E1BCBA59DBBFAA9466F68ABDED00AC0EF18AA1327442BD933B690CEDDA1B',
    'upstream-README.md':'A3E17D5FA907684464C3F509E876C06126DA27AAEC32A3EFFD9B4FDE23BB695F'}


def require(value,message):
    if not value:
        raise ValueError(message)


def sha(data):
    return hashlib.sha256(data).hexdigest().upper()


def units(value):
    data=value.encode('utf-16-le',errors='surrogatepass')
    return list(struct.unpack('<'+'H'*(len(data)//2),data))


def inputs():
    edges=['','a','kitten','sitting','中文','中问','😀','😁','e\u0301','é','\0','\ud800','\udfff','\uffff']
    for a in edges:
        for b in edges:
            yield units(a),units(b)
    for value in range(65536):
        for fixed in (0,65,0xd800,0xffff):
            yield [value],[fixed]
    state=0x5a17
    def next_value():
        nonlocal state
        state=(1664525*state+1013904223)&0xffffffff
        return state
    for _ in range(512):
        n,m=next_value()%65,next_value()%65
        yield [(next_value()>>8)&65535 for _ in range(n)],[(next_value()>>8)&65535 for _ in range(m)]
    for length in (127,256,513):
        a=[i*257&65535 for i in range(length)]
        b=a.copy()
        b[length//2]=65535
        yield a,b
        yield b,a
        yield a,[]
        yield [],a


def oracle(a,b):
    # Keep the entire matrix. No one-row state or upstream evaluation ordering.
    table=[[0]*(len(b)+1) for _ in range(len(a)+1)]
    for i in range(len(a)+1):
        table[i][0]=i
    for j in range(len(b)+1):
        table[0][j]=j
    for i,x in enumerate(a,1):
        for j,y in enumerate(b,1):
            table[i][j]=min(table[i-1][j]+1,table[i][j-1]+1,table[i-1][j-1]+(x!=y))
    return table[-1][-1]


@cache
def expected_records():
    result=bytearray()
    count=0
    for a,b in inputs():
        result+=struct.pack('<i'+'H'*len(a),len(a),*a)
        result+=struct.pack('<i'+'H'*len(b),len(b),*b)
        result+=struct.pack('<i',oracle(a,b))
        count+=1
    require(count==262864,'wrong independently generated corpus')
    return bytes(result)


def verify(root,worktree=False,overlay=None):
    overlay=overlay or {}
    def raw(name):
        return overlay[name] if name in overlay else (root/name).read_bytes()
    def read(name):
        return json.loads(raw(name).decode('utf-8-sig'))
    origin=read('provenance.json')
    require((origin['PrimaryBaseline'],origin['FullAcceptance'],origin['TimingMeasured'],origin['ProcessMemoryMeasured'],
        origin['FreshFullCompilerRegression'])==('Rust',False,False,False,True),'wrong evidence scope')
    require(origin['Profiles']=={'dev':0,'release':2} and origin['Target']=='x86_64-pc-windows-msvc' and
        origin['CPU']=='x86-64' and origin['SharpestLLVM']=='20.1.2' and origin['LTO'] is False and origin['PGO'] is False and
        'release: 1.98.1' in origin['RustVersion'] and 'LLVM version: 22.1.8' in origin['RustVersion'],'wrong codegen policy')
    source_names={p.relative_to(root/'sources').as_posix() for p in (root/'sources').rglob('*') if p.is_file()}
    require(set(origin['SourceSHA256'])==source_names and {'modules/Fastenshtein/StaticLevenshtein.sp',
        'src/Sharpest.Compiler/Frontend.cs','benchmarks/fastenshtein/Probe.cs','eng/verify-fastenshtein.py',
        'tests/Sharpest.Compiler.Tests/CharTests.cs'}<=source_names,'incomplete sources')
    for name,value in origin['SourceSHA256'].items():
        require(sha(raw('sources/'+name))==value,'changed source: '+name)
        if worktree and not name.endswith('.md'):
            require(sha(Path(name).read_bytes())==value,'worktree differs: '+name)
    upstream=read('sources/third_party/fastenshtein/upstream.json')
    require(upstream['Commit']==origin['UpstreamCommit']==COMMIT and upstream['Files']==UPSTREAM,'wrong upstream pin')
    for name,value in UPSTREAM.items():
        require(sha(raw('sources/third_party/fastenshtein/'+name))==value,'changed upstream bytes: '+name)
    original=raw('sources/third_party/fastenshtein/StaticLevenshtein.cs').decode('utf-8-sig').replace('\r\n','\n')
    port=raw('sources/modules/Fastenshtein/StaticLevenshtein.sp').decode('utf-8-sig').replace('\r\n','\n')
    expected='using System;\n\n'+original.replace('public partial class Levenshtein','public static class Levenshtein').replace(
        'Distance(string value1, string value2)','Distance(ReadOnlySpan<char> value1, ReadOnlySpan<char> value2)')
    require(port==expected,'port changed beyond declared header edits')
    images={p.relative_to(root).as_posix() for folder in ('compiler','host','example-host','native','regression')
        for p in (root/folder).rglob('*') if p.is_file()}
    require(set(origin['ImageSHA256'])==images,'incomplete image fingerprints')
    for name,value in origin['ImageSHA256'].items():
        require(sha(raw(name))==value,'changed image: '+name)
    for name,value in origin['CompilerSHA256'].items():
        require(sha(raw('compiler/'+name))==value,'changed compiler assembly')
    for host in ('host','example-host'):
        require(read(host+'/Host.runtimeconfig.json')['runtimeOptions']['framework']=={
            'name':'Microsoft.NETCore.App','version':'10.0.10'},'wrong runtime')
    commands=origin['Commands']
    require(commands==read('commands.json') and all(c['ExitCode']==c['ExpectedExitCode'] for c in commands),'failed/changed commands')
    logs={c['Log'] for c in commands}
    require(len(logs)==len(commands),'duplicate command log')
    packed=expected_records()
    for label in LABELS:
        require(gzip.decompress(raw('records/'+label+'.gz'))==packed,'wrong full UTF-16 input/result records: '+label)
        require(read('records/'+label+'.json')==dict(Implementation=label,Inputs=262864,ResultsSHA256=sha(packed)),'wrong record report')
    guard=[]
    for length in (0,1,2,3,7,15,16,17,31,32,33,127,256,257,2047,2048):
        a=[i*257&65535 for i in range(length)]
        b=[(i*257+1)&65535 for i in range(min(length,3))]
        for first in range(2):
            for second in range(2):
                guard.append(dict(Length=length,FirstSide=first,SecondSide=second,Result=oracle(a,b)))
    aliases=[]
    data=[i*513&65535 for i in range(128)]
    for offset in (0,1,7,31):
        for length in (0,1,2,16,65):
            aliases.append(dict(Offset=offset,Length=length,Result=oracle(data[:length],data[offset:offset+length])))
    codegen={}
    for label in LABELS[1:]:
        require(read('guard/'+label+'.json')==guard,'wrong guard-page result')
        require(read('aliases/'+label+'.json')==aliases,'wrong readonly-alias result')
        for kind in range(8):
            name=f'invalid/{label}-{kind}.txt'
            require(name in logs and next(c for c in commands if c['Log']==name)['ExitCode']==70,'invalid descriptor did not abort')
        for a,b in (('first','second'),('first','empty'),('empty','second'),('empty','empty')):
            first=units(raw('files/'+a+'.txt').decode('utf-8'))
            second=units(raw('files/'+b+'.txt').decode('utf-8'))
            require(read(f'file-runs/{label}-{a}-{b}.json')==dict(
                FirstCodeUnits=len(first),SecondCodeUnits=len(second),Distance=oracle(first,second)),'wrong real file caller result')
        impl,profile=label.split('-')
        image=root/f'native/{profile}/{impl}.dll'
        _,codegen[label]=PE(image,('distance',))
        image_bytes=raw(f'native/{profile}/{impl}.dll')
        pe=struct.unpack_from('<I',image_bytes,0x3c)[0]
        require(struct.unpack_from('<II',image_bytes,pe+24+224)==(0,0),'unexpected CLR directory')
        disasm=raw(f'native/{profile}/codegen/{impl}.disasm.txt').decode('utf-8-sig')
        require('File Type: DLL' in disasm and 'ret' in disasm,'missing actual DLL disassembly')
    parent=Path('benchmarks/results/2026-12-25-copyout-records-win-x64')
    require(raw('regression/parent-sharpest.dll')==(parent/'native/release/sharpest.dll').read_bytes(),'wrong parent DLL')
    for i,name in enumerate(('examples/int32-records/Api.sp','lib/Sharpest.Text/Int32Records.sp','lib/Sharpest.Text/Utf8Parser.sp','lib/Sharpest.Text/Utf8.sp')):
        require(raw(f'regression/input-{i}.sp')==(parent/'sources'/name).read_bytes(),'wrong frozen regression input')
    old,old_info=PE(root/'regression/parent-sharpest.dll',('summarize','summarize_once'))
    current,current_info=PE(root/'regression/sharpest.dll',('summarize','summarize_once'))
    require(old==current and old_info==current_info,'existing byte/copyout machine code changed')
    gate=read('verification/inputs.json')
    require(gate['Before']==gate['After'],'gate fingerprints changed')
    for name,value in gate['Before'].items():
        if name in origin['SourceSHA256']:
            require(value==origin['SourceSHA256'][name],'gate/source snapshot differs')
        elif '/Sharpest.Cli/bin/' in '/'+name:
            require(value==origin['CompilerSHA256'][Path(name).name],'gate/compiler differs')
        else:
            require(name.endswith('/Sharpest.Compiler.Tests.dll') and sha(raw('verification/Sharpest.Compiler.Tests.dll'))==value,'gate assembly differs')
    tests=ET.fromstring(raw('verification/sharpest.trx')).findall('.//{*}UnitTestResult')
    require(len(tests)==6859 and all(t.get('outcome')=='Passed' for t in tests),'full regression failed/incomplete')
    prior=ET.fromstring((parent/'verification/full-release.trx').read_bytes()).findall('.//{*}UnitTestResult')
    names=Counter(t.get('testName') for t in tests)
    previous=Counter(t.get('testName') for t in prior)
    require(len(prior)==6684 and not previous-names and sum((names-previous).values())==175,'prior regression lost cases')
    focused=ET.fromstring(raw('verification/focused.trx')).findall('.//{*}UnitTestResult')
    subset=[t for t in tests if any(k+'.' in t.get('testName','') for k in ('CharTests','CharExportTests','FastenshteinTests'))]
    require(len(focused)==len(subset)==175 and all(t.get('outcome')=='Passed' for t in focused) and
        Counter(t.get('testName') for t in focused)==Counter(t.get('testName') for t in subset),'focused/full coverage differs')
    log=raw('verification/verify.log').decode('utf-8-sig')
    require(log.count('已生成 ')==29 and '验证通过：构建、回归套件与原生示例。' in log,'native example gate incomplete')
    examples={p.stem for p in (root/'verification/examples').glob('*.exe')}
    require(len(examples)==29 and 'fastenshtein' in examples,'missing native example images')
    return dict(PrimaryBaseline='Rust',FullAcceptance=False,TimingMeasured=False,ProcessMemoryMeasured=False,
        FreshFullCompilerRegression=True,InputsPerConfiguration=262864,Configurations=5,ScalarResults=1314320,
        GuardCases=256,AliasCases=80,InvalidRuns=32,FileRuns=16,Tests=len(tests),FocusedTests=len(focused),
        PreservedPriorTests=len(prior),NativeExamples=29,GateInputs=len(gate['Before']),SourceFingerprints=len(source_names),
        ImageFingerprints=len(images),LegacyCodegen=current_info,Codegen=codegen,PortBodyUnchanged=True)


def damage_checks(root):
    rejected=[]
    def reject(label,name,data):
        try:
            verify(root,overlay={name:data})
        except (ValueError,KeyError,TypeError,OSError,struct.error):
            rejected.append(label)
        else:
            raise ValueError('damaged evidence accepted: '+label)
    def change(label,name,action):
        data=json.loads((root/name).read_text(encoding='utf-8-sig'))
        action(data)
        reject(label,name,json.dumps(data).encode())
    change('wrong baseline','provenance.json',lambda d:d.update(PrimaryBaseline='NET'))
    change('unmeasured performance claim','provenance.json',lambda d:d.update(TimingMeasured=True))
    change('wrong UTF16 guard result','guard/sharpest-release.json',lambda d:d[-1].update(Result=0))
    change('missing readonly alias case','aliases/sharpest-release.json',lambda d:d.pop())
    change('wrong file codeunit length','file-runs/sharpest-release-first-second.json',lambda d:d.update(FirstCodeUnits=0))
    change('missing full-gate test','verification/inputs.json',lambda d:d['After'].clear())
    name='records/sharpest-release.gz'
    data=gzip.decompress((root/name).read_bytes())
    reject('truncated full records',name,gzip.compress(data[:-1],mtime=0))
    altered=bytearray(data)
    struct.pack_into('<i',altered,8,1) # empty/empty result: zero -> one
    reject('wrong scalar result with valid encoding',name,gzip.compress(altered,mtime=0))
    for name in ('native/release/sharpest.dll','native/release/rust.dll','sources/third_party/fastenshtein/StaticLevenshtein.cs',
        'sources/modules/Fastenshtein/StaticLevenshtein.sp'):
        reject('changed '+name,name,b'changed')
    return rejected


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',action='store_true')
    parser.add_argument('--damage-checks',action='store_true')
    parser.add_argument('--save',action='store_true')
    args=parser.parse_args()
    root=args.directory
    if (root/'archive.json').is_file():
        manifest=json.loads((root/'archive.json').read_text(encoding='utf-8'))
        require(set(manifest)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},'incomplete archive')
        require(all(sha((root/n).read_bytes())==v for n,v in manifest.items()),'archive changed')
    result=verify(root,args.worktree)
    if args.damage_checks:
        result['RejectedDamagedCases']=damage_checks(root)
    if args.save:
        with (root/'verification/result.json').open('x',encoding='utf-8') as file:
            json.dump(result,file,indent=2)
    print(json.dumps(result,indent=2))
