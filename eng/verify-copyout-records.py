"""Independently replay single-call/copy-out results, aliases, guard pages and full gate."""
import argparse
from collections import Counter
import gzip
import hashlib
import json
from pathlib import Path
import re
import runpy
import struct
import xml.etree.ElementTree as ET

API=runpy.run_path(str(Path(__file__).with_name('verify-int32-records.py')))
PE=runpy.run_path(str(Path(__file__).with_name('verify-ref-local-codegen.py')))['pe_text']
LABELS=['CSharp']+[impl+'-'+profile for profile in ('dev','release') for impl in ('sharpest','rust')]


def require(value,message):
    if not value:raise ValueError(message)


def sha(data):return hashlib.sha256(data).hexdigest().upper()


def verify(root,worktree=False,overlay=None):
    overlay=overlay or {}
    def raw(name):return overlay[name] if name in overlay else (root/name).read_bytes()
    def read(name):return json.loads(raw(name).decode('utf-8-sig'))
    origin=read('provenance.json')
    require((origin['PrimaryBaseline'],origin['FullAcceptance'],origin['TimingMeasured'],origin['ProcessMemoryMeasured'])==('Rust',False,False,False),'wrong scope')
    require(origin['Profiles']=={'dev':0,'release':2} and origin['CPU']=='x86-64' and origin['Target']=='x86_64-pc-windows-msvc' and
        origin['SharpestLLVM']=='20.1.2' and origin['LTO'] is False and origin['PGO'] is False and
        'release: 1.98.1' in origin['RustVersion'] and 'LLVM version: 22.1.8' in origin['RustVersion'],'wrong codegen policy')
    sources={p.relative_to(root/'sources').as_posix() for p in (root/'sources').rglob('*') if p.is_file()}
    require(set(origin['SourceSHA256'])==sources and {'eng/copyout-records.py','eng/verify-copyout-records.py',
        'src/Sharpest.Compiler/LlvmEmitter.cs','src/Sharpest.Compiler/NativeExport.cs','benchmarks/int32-records/SinglePassProbe.cs'}<=sources,'incomplete sources')
    for name,value in origin['SourceSHA256'].items():
        require(sha(raw('sources/'+name))==value,'changed source: '+name)
        if worktree:require(sha(Path(name).read_bytes())==value,'worktree differs: '+name)
    images={p.relative_to(root).as_posix() for folder in ('compiler','host','example-host','native','regression') for p in (root/folder).rglob('*') if p.is_file()}
    require(set(origin['ImageSHA256'])==images,'incomplete image provenance')
    for name,value in origin['ImageSHA256'].items():require(sha(raw(name))==value,'changed image: '+name)
    for name,value in origin['CompilerSHA256'].items():require(sha(raw('compiler/'+Path(name).name))==value,'wrong compiler')
    parent=(root/origin['RegressionParentArchive']).resolve()
    require(sha((parent/'archive.json').read_bytes())==origin['RegressionParentArchiveSHA256'],'wrong legacy parent archive')
    require(raw('regression/parent-sharpest.dll')==(parent/'native/release/sharpest.dll').read_bytes(),'wrong legacy baseline DLL')
    for i,name in enumerate(('examples/int32-records/Api.sp','lib/Sharpest.Text/Int32Records.sp','lib/Sharpest.Text/Utf8Parser.sp','lib/Sharpest.Text/Utf8.sp')):
        require(raw(f'regression/input-{i}.sp')==(parent/'sources'/name).read_bytes(),'wrong legacy source inputs')
    for host in ('host','example-host'):
        require(read(host+'/Host.runtimeconfig.json')['runtimeOptions']['framework']=={'name':'Microsoft.NETCore.App','version':'10.0.10'},'wrong .NET requirement')
    commands=origin['Commands'];logs={'tools/rust.txt','records/CSharp.json','tools/legacy-rebuild.txt'}
    logs.update(f'tools/{host}-{mode}.txt' for host in ('host','example-host') for mode in ('restore','build'))
    logs.update(f'tools/{kind}-{profile}.txt' for kind in ('sharpest','rust','disasm') for profile in ('dev','release'))
    for label in LABELS[1:]:
        logs.update(f'records/{label}{tail}.json' for tail in ('','-legacy'))
        logs.update(f'{kind}/{label}.json' for kind in ('guard','aliases'))
        logs.update(f'invalid/{label}-{i}.txt' for i in range(3))
        logs.update(f'file-runs/{label}-{name}-{mode}.json' for name in ('sample','empty','invalid','overflow') for mode in ('once','legacy'))
    require(len(commands)==len(logs) and {c['Log'] for c in commands}==logs and all(c['ExitCode']==c['ExpectedExitCode'] for c in commands),'incomplete/failed commands')
    corpus=list(API['inputs']());oracle=API['oracle'];require(len(corpus)==5671,'wrong corpus')
    packed=b''.join(struct.pack('<i',len(data))+data+struct.pack('<4i',*oracle(data)) for data in corpus);accepted=sum(oracle(data)[0] for data in corpus)
    for label in LABELS+[l+'-legacy' for l in LABELS[1:]]:
        data=gzip.decompress(raw(f'records/{label}.gz'))
        require(data==packed,'wrong full input/field record: '+label)
        require(read(f'records/{label}.json')==dict(Implementation=label,Inputs=5671,Accepted=accepted,Rejected=5671-accepted,ResultsSHA256=sha(data)),'wrong record report')
    files={'sample':raw('sources/examples/int32-records/sample.tsv')}
    files.update((name,raw(f'files/{name}.tsv')) for name in ('empty','invalid','overflow'))
    guard=[]
    for length in (0,1,2,3,7,15,16,17,31,32,33,255,256,257,4095,4096):
        for side in range(2):
            for output_side in range(2):
                for invalid in range(2):
                    data=bytearray(b'a'*length)
                    if length>=3:data[-2:]=b'\t1'
                    if length and invalid:data[-1]=255
                    ok,total,count,error=oracle(data)
                    guard.append(dict(Length=length,InputSide=side,OutputSide=output_side,InvalidTail=invalid,
                        Output=dict(Success=bool(ok),Sum=total,Count=count,ErrorOffset=error)))
    aliases=[]
    for index,data in enumerate(corpus[:32]):
        ok,total,count,error=oracle(data)
        for kind in range(3):aliases.append(dict(InputIndex=index,Kind=kind,Success=ok,SumSlot=error if kind==1 else total,CountSlot=error if kind==1 else count,ErrorSlot=error))
    native={}
    for label in LABELS[1:]:
        require(read(f'guard/{label}.json')==guard,'wrong guard/output boundary records')
        require(read(f'aliases/{label}.json')==aliases,'wrong ordered copy-out aliases')
        for kind in range(3):
            c=next(c for c in commands if c['Log']==f'invalid/{label}-{kind}.txt')
            require(c['ExitCode']==70 and c['ExpectedExitCode']==70 and c['Arguments'][-1]==str(kind),'invalid output did not abort')
        for name,data in files.items():
            ok,total,count,error=oracle(data)
            for mode in ('once','legacy'):
                log=f'file-runs/{label}-{name}-{mode}.json';c=next(c for c in commands if c['Log']==log)
                require(read(log)==dict(Success=bool(ok),Sum=total,Count=count,ErrorOffset=error) and c['ExitCode']==(0 if ok else 1),'wrong file result')
                require(('--single-pass' in c['Arguments'])==(mode=='once'),'wrong file interface')
        impl,profile=label.split('-');image=root/f'native/{profile}/{impl}.dll';_,info=PE(image,('summarize','summarize_once'));native[label]=info
        image_bytes=raw(f'native/{profile}/{impl}.dll');pe=struct.unpack_from('<I',image_bytes,0x3c)[0]
        require(struct.unpack_from('<II',image_bytes,pe+24+224)==(0,0),'unexpected CLR directory')
        disasm=raw(f'native/{profile}/codegen/{impl}.disasm.txt').decode('utf-8-sig')
        require('File Type: DLL' in disasm and 'ret' in disasm,'missing actual DLL disassembly')
    for profile,level in (('dev',0),('release',2)):
        c=next(c['Arguments'] for c in commands if c['Log']==f'tools/rust-{profile}.txt')
        require(f'opt-level={level}' in c and 'target-cpu=x86-64' in c and 'panic=abort' in c,'wrong Rust options')
        ir=raw(f'native/{profile}/sharpest.ll').decode('utf-8-sig');wrapper=ir.split('define i32 @sharpest_export_summarize_once',1)[1]
        require('(ptr %a0_data, i32 %a0_length, ptr %a1, ptr %a2, ptr %a3)' in wrapper and 'noalias' not in wrapper and
            wrapper.index('%a3_output = alloca')<wrapper.index('br i1') and wrapper.index('store i32 %a1_value')>wrapper.index('%result = call'),'wrong copy-out wrapper')
        imports=API['import_info'](raw(f'native/{profile}/sharpest.dll'))
        require(imports['Imports']=={'KERNEL32.dll':['ExitProcess']} and imports['ClrDirectory']==(0,0),'unexpected Sharpest runtime imports')
    old,old_info=PE(root/'regression/parent-sharpest.dll',('summarize',));current,current_info=PE(root/'regression/sharpest.dll',('summarize',))
    require(old==current and old_info==current_info,'legacy readonly export machine code changed')
    result=dict(PrimaryBaseline='Rust',FullAcceptance=False,TimingMeasured=False,ProcessMemoryMeasured=False,InputsEach=5671,
        SinglePassConfigurations=5,LegacyConfigurations=4,FullRecords=5671*9,ScalarOutputs=5671*9*4,GuardCases=len(guard)*4,AliasCases=len(aliases)*4,
        InvalidOutputRuns=12,FileRuns=32,VerifiedSources=len(sources),VerifiedImages=len(images),ResultsSHA256=sha(packed),Native=native,LegacyTextBytes=len(old),LegacyTextAndExportsUnchanged=True)
    if (root/'verification/tested-inputs.json').is_file():
        before=read('verification/tested-inputs.json');after=read('verification/tested-inputs-after.json')
        require(before==after and len(before)==210,'gate inputs changed')
        for name,value in before.items():
            require(sha(raw('verification/inputs/'+name))==value,'changed gate snapshot')
            if worktree:require(sha(Path(name).read_bytes())==value,'tested worktree differs')
        require(all(before[n]==v for n,v in origin['CompilerSHA256'].items()),'gate compiler mismatch')
        tests=ET.fromstring(raw('verification/full-release.trx')).findall('.//{*}UnitTestResult')
        require(len(tests)==6684 and all(t.get('outcome')=='Passed' for t in tests),'full compiler regression incomplete')
        prior_bytes=(parent/'verification/full-release.trx').read_bytes()
        parent_manifest=json.loads((parent/'archive.json').read_text(encoding='utf-8-sig'))
        require(sha(prior_bytes)==parent_manifest['verification/full-release.trx'],'changed prior regression results')
        prior=ET.fromstring(prior_bytes).findall('.//{*}UnitTestResult')
        prior_names=Counter(t.get('testName') for t in prior);names=Counter(t.get('testName') for t in tests)
        previous='Sharpest.Compiler.Tests.OutParameterTests.Output_parameters_do_not_expand_the_public_native_abi'
        current='Sharpest.Compiler.Tests.OutParameterTests.Output_parameters_use_the_explicit_copyout_native_abi'
        require(len(prior)==6666 and prior_names[previous]==1 and prior_names[current]==0 and
            names[previous]==0 and names[current]==1,'historical out-ABI contract rename differs')
        del prior_names[previous];prior_names[current]=1
        added=names-prior_names
        require(not prior_names-names and sum(added.values())==18 and
            sum(v for n,v in added.items() if '.CopyOutExportTests.' in n)==15 and
            sum(v for n,v in added.items() if '.Int32RecordTests.Single_pass_' in n)==3,
            'prior regression coverage differs beyond one contract rename and 18 additions')
        focused=ET.fromstring(raw('verification/focused.trx')).findall('.//{*}UnitTestResult')
        subset=[t for t in tests if any(k+'.' in t.get('testName','') for k in ('CopyOutExportTests','Int32RecordTests')) or
            'OutParameterTests.Output_parameters_use_the_explicit_copyout_native_abi' in t.get('testName','')]
        require(len(focused)==len(subset)==90 and all(t.get('outcome')=='Passed' for t in focused) and
            Counter(t.get('testName') for t in focused)==Counter(t.get('testName') for t in subset),'focused and full tests differ')
        log=raw('verification/full-gate.log').decode('utf-8-sig')
        require(log.count('已生成 ')==28 and '验证通过：构建、回归套件与原生示例。' in log,'full native examples incomplete')
        result.update(Tests=len(tests),FocusedTests=len(focused),NativeExamples=28,TestedInputs=len(before),
            PreservedPriorTests=6666,RenamedContractTests=1,AddedTests=18)
    return result


def damage_checks(root):
    rejected=[]
    def reject(label,name,data):
        try:verify(root,overlay={name:data})
        except (ValueError,KeyError,TypeError,OSError,struct.error):rejected.append(label)
        else:raise ValueError('damaged evidence accepted: '+label)
    def change(label,name,action):
        data=json.loads((root/name).read_text(encoding='utf-8-sig'));action(data);reject(label,name,json.dumps(data).encode())
    change('wrong baseline','provenance.json',lambda d:d.update(PrimaryBaseline='NET'))
    change('unmeasured timing claim','provenance.json',lambda d:d.update(TimingMeasured=True))
    change('missing source coverage','provenance.json',lambda d:d['SourceSHA256'].clear())
    change('missing image coverage','provenance.json',lambda d:d['ImageSHA256'].clear())
    change('wrong optimization','provenance.json',lambda d:d.update(Profiles={'dev':2,'release':2}))
    change('wrong Rust','provenance.json',lambda d:d.update(RustVersion=['release: 0']))
    change('wrong legacy baseline','provenance.json',lambda d:d.update(RegressionParentArchiveSHA256='0'*64))
    change('wrong copy-out alias value','aliases/sharpest-release.json',lambda d:d[1].update(SumSlot=123))
    change('missing alias case','aliases/sharpest-release.json',lambda d:d.pop())
    change('wrong guard output','guard/sharpest-release.json',lambda d:d[-1]['Output'].update(Sum=123))
    change('missing guard case','guard/sharpest-release.json',lambda d:d.pop())
    change('wrong error line','file-runs/sharpest-release-invalid-once.json',lambda d:d.update(ErrorOffset=0))
    change('bad descriptor returned','provenance.json',lambda d:next(c for c in d['Commands'] if c['Log']=='invalid/sharpest-release-0.txt').update(ExitCode=0,ExpectedExitCode=0))
    name='records/sharpest-release.gz';data=gzip.decompress((root/name).read_bytes())
    reject('truncated full records',name,gzip.compress(data[:-1],mtime=0))
    altered=bytearray(data);struct.pack_into('<ii',altered,4,0,1)
    reject('equal-sum output corruption',name,gzip.compress(altered,mtime=0))
    for name in ('native/release/sharpest.dll','native/release/rust.dll','host/Host.dll','sources/src/Sharpest.Compiler/LlvmEmitter.cs','regression/sharpest.dll'):
        reject('changed '+name,name,b'changed')
    return rejected


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path);p.add_argument('--worktree',action='store_true');p.add_argument('--damage-checks',action='store_true');p.add_argument('--save',action='store_true');args=p.parse_args()
    root=args.directory
    if (root/'archive.json').is_file():
        manifest=json.loads((root/'archive.json').read_text(encoding='utf-8'))
        require(set(manifest)=={f.relative_to(root).as_posix() for f in root.rglob('*') if f.is_file()}-{'archive.json'},'incomplete archive')
        require(all(sha((root/n).read_bytes())==v for n,v in manifest.items()),'archive changed')
    result=verify(root,args.worktree)
    if args.damage_checks:result['RejectedDamagedCases']=damage_checks(root)
    if args.save:
        path=root/'verification/result.json';path.parent.mkdir(exist_ok=True)
        with path.open('x',encoding='utf-8') as file:json.dump(result,file,indent=2)
    print(json.dumps(result,indent=2))
