"""Replay nullable-drop evidence, fresh regression, native statuses and exact statistics."""
import argparse
from collections import Counter
from datetime import datetime
from functools import cache
import gzip
import hashlib
import json
import math
from pathlib import Path
import runpy
import statistics
import struct
import xml.etree.ElementTree as ET

API=runpy.run_path(str(Path(__file__).with_name('analyze-reusable-fastenshtein-costs.py')))
PARENT='benchmarks/results/2026-12-25-reusable-branch-layout-clean-win-x64'
PARENT_SHA='F1CF4142D9EAA8FC42786FBD428382BD594FA91175969942DF7C783322C3354A'
OWNED=API['PARENT']
ROW=struct.Struct('<iiiiqqqqII')
require=API['require']
sha=API['digest']

CHANGED={'src/Sharpest.Compiler/NativeLlvm.cs': '3598F1D90492248E9CD0B3C5D0369F43252BB8393150FF1376C9C3D4F0436C65', 'src/Sharpest.Compiler/LlvmEmitter.cs': '06FD8301BC178189C6A22F27BF00D8CCAF9604C91F4F3848574AA01340F4F5A1', 'tests/Sharpest.Compiler.Tests/StorageReuseTests.cs': 'C49B510A4E95CE92AB29218B38AE26456E9F01432F761142ABA133C8DBD5618C', 'eng/branch-layout-regression.py': 'C006984A90ABC6DD205B33F83EF77BAC1D669CA601D122DCD7E7DED259A278A0'}
CHANGED['tests/Sharpest.Compiler.Tests/DynamicAppendLoopTests.cs']='4CE8E9F00C355964F1FD8BDD06B500263F33982CFCCF487CF9BD7AE023D42FDB'

@cache
def parent():
    failed=Path('benchmarks/results/2026-12-25-nullable-drops-win-x64')
    require(sha((failed/'archive.json').read_bytes())=='509C12322A38B29150741145FD3335FE980555A8829E8D5EEA39F3AFC80BC775','interrupted preparation manifest differs')
    failed_manifest=json.loads((failed/'archive.json').read_text(encoding='utf-8-sig'))
    require(failed_manifest['FullGateCompleted'] is False and failed_manifest['TimingCollected'] is False,'interrupted preparation scope differs')
    for name,value in failed_manifest['Files'].items():require(sha((failed/name).read_bytes())==value,'interrupted preparation file differs')
    failed=Path('benchmarks/results/2026-12-25-nullable-drops-verified-win-x64')
    require(sha((failed/'archive.json').read_bytes())=='FEB56D95386FE47A934F90734411F757B2E7263383D120AC9AF347D196AE2A45','failed append-check manifest differs')
    failed_manifest=json.loads((failed/'archive.json').read_text(encoding='utf-8-sig'))
    require(failed_manifest['FullGateCompleted'] is False and failed_manifest['TimingCollected'] is False,'failed append-check scope differs')
    for name,value in failed_manifest['Files'].items():require(sha((failed/name).read_bytes())==value,'failed append-check file differs')
    failed=Path('benchmarks/results/2026-12-25-nullable-drops-final-win-x64')
    require(sha((failed/'archive.json').read_bytes())=='ED3D1C72B1FA38662518B09F32F02F46B88590DC0997D93B399F7FBD667EFB42','metadata-drift preparation manifest differs')
    failed_manifest=json.loads((failed/'archive.json').read_text(encoding='utf-8-sig'))
    require(failed_manifest['FullGateCompleted'] is False and failed_manifest['TimingCollected'] is False,'metadata-drift preparation scope differs')
    for name,value in failed_manifest['Files'].items():require(sha((failed/name).read_bytes())==value,'metadata-drift preparation file differs')
    root=Path(PARENT)
    require(sha((root/'archive.json').read_bytes())==PARENT_SHA,'parent manifest differs')
    checker=runpy.run_path(str(root/'sources/eng/verify-reusable-branch-layout.py'))
    result=checker['verify'](root)
    import contextlib,io
    scope=runpy.run_path(str(root/'protocol/repeat-reusable-branch-layout.py'))
    with contextlib.redirect_stdout(io.StringIO()):
        scope['verify_inheritance'](root.with_name('2026-12-25-reusable-branch-layout-win-x64'),root)
    return result,json.loads((root/'provenance.json').read_text(encoding='utf-8-sig'))

def pe(data):
    ranges=API['OLD']['executable_ranges'](data)
    start=struct.unpack_from('<I',data,60)[0];header=start+24
    at=header+struct.unpack_from('<H',data,start+20)[0]
    sections=[struct.unpack_from('<IIII',data,at+40*i+8) for i in range(struct.unpack_from('<H',data,start+6)[0])]
    def offset(rva):
        for size,base,rawsize,raw in sections:
            if base<=rva<base+max(size,rawsize):return raw+rva-base
        raise ValueError('RVA outside image')
    exports=struct.unpack_from('<I',data,header+112)[0]
    if not exports:return ranges,{}
    export=offset(exports)
    count,functions,names,ordinals=struct.unpack_from('<IIII',data,export+24)
    entries={}
    for i in range(count):
        name_at=offset(struct.unpack_from('<I',data,offset(names)+4*i)[0]);name=data[name_at:data.index(b'\0',name_at)].decode()
        ordinal=struct.unpack_from('<H',data,offset(ordinals)+2*i)[0]
        entries[name]=struct.unpack_from('<I',data,offset(functions)+4*ordinal)[0]
    return ranges,entries

def verify(root,worktree=False,overlay=None):
    overlay=overlay or {}
    def raw(n):return overlay[n] if n in overlay else (root/n).read_bytes()
    def load(n):return json.loads(raw(n).decode('utf-8-sig'))
    inherited,prior=parent();origin=load('provenance.json');base=Path(origin['RecordedDirectory'])
    require((origin['PrimaryBaseline'],origin['FullAcceptance'],origin['FreshFullCompilerRegression'])==('RustDefault',False,True),'scope differs')
    require(origin['Parent']==PARENT and origin['ParentSHA256']==PARENT_SHA and origin['OwnedParent']==OWNED and
        origin['OwnedParentSHA256']==API['PARENT_SHA'],'parent chain differs')
    for name,value in origin['SourceSHA256'].items():
        require(sha(raw('sources/'+name))==value,'source differs: '+name)
        if worktree:require(sha(Path(name).read_bytes())==value,'worktree differs: '+name)
    require({p.relative_to(root/'sources').as_posix() for p in (root/'sources').rglob('*') if p.is_file()}==set(origin['SourceSHA256']),'source set differs')
    for name,value in CHANGED.items():require(origin['SourceSHA256'][name]==value,'unreviewed source change: '+name)
    gate=load('verification/inputs.json')
    require(gate['Before']==gate['After']==origin['GateInputs'] and len(gate['Before'])>=630,'gate inputs changed/incomplete')
    for name,value in prior['GateInputs'].items():
        if name.endswith('.md') or '/bin/' in name:continue
        require(name in gate['Before'],'inherited gate input missing')
        expected=CHANGED.get(name,value)
        require(gate['Before'][name]==expected,'unexpected inherited source change: '+name)
        if worktree:require(sha(Path(name).read_bytes())==expected,'worktree compiler drift')
    for name,value in gate['Before'].items():
        if '/bin/' in name:
            target='verification/Sharpest.Compiler.Tests.dll' if name.endswith('/Sharpest.Compiler.Tests.dll') else 'compiler/'+Path(name).name
            require(sha(raw(target))==value,'compiler/test assembly differs')
    def trx(data):
        elements=[e for e in ET.fromstring(data).iter() if e.tag.endswith('UnitTestResult')]
        require(elements and all(e.attrib['outcome']=='Passed' for e in elements),'failed or empty TRX')
        return Counter(e.attrib['testName'] for e in elements)
    tests=trx(raw('verification/sharpest.trx'))
    oldtests=trx((Path(PARENT)/'verification/sharpest.trx').read_bytes())
    focused=trx(raw('verification/nullable-cleanup-final-focused.trx'))
    require(not oldtests-tests and not focused-tests and (tests-oldtests).total()==2,'prior/focused/new tests differ')
    log=raw('verification/full.log').decode('utf-8-sig')
    require('验证通过：构建、回归套件与原生示例。' in log and log.count('已生成 ')==30,'native examples incomplete')
    require(len(list((root/'verification/examples').glob('*.exe')))==30,'example images missing')
    require(load('verification/native.json')==dict(Inputs=262864,Configurations=['dev','release'],WrongExpected=[2,2],Rounds=3),'native corpus/control differs')
    require(gzip.decompress(raw('verification/native-status.bin.gz'))==bytes(262864*8),'native outcomes differ')
    require((raw('inputs.bin'),raw('heap-inputs.bin'))==API['bundles']() and load('inputs.json')==API['cases'](),'input corpus differs')
    plan=load('plan.json')
    groups={'default':['release/sharpest.dll','release/rust.dll','prior.dll']}
    require(plan==dict(PrimaryBaseline='RustDefault',FullAcceptance=False,FreshFullCompilerRegression=True,
        ProcessesPerGroup=7,Samples=12,Warmups=10,Cases=40,FamilySize=42,Groups=groups,
        Nonempty=list(range(30))+list(range(36,40)),PrimaryOverall=list(range(40)),
        Statistic='median paired sample log ratio per process; equal-weight mean over cases',
        Bounds='separate one-sided 95% Bonferroni bounds for 42 endpoints in each of two comparison families',
        Bootstrap='all 7^7 ordered process resamples',ExploratoryUpperLimit=1.10,
        SupplementalRegression='8 scalar/Copy-struct/array cases; 7 CPython ctypes workers; 12 paired samples; separate conservative 42-endpoint correction',
        TimingIncludes='create/copy; three checked queries per round; drop; C ABI and output store',
        ToolPolicy='empty listed-tool snapshots before and after timing required',
        ProcessMemoryMeasured=False,BuildCostsMeasured=False,GCComparisonMeasured=False),'plan differs')
    ready=load('ready.json')
    require(ready['PlanSHA256']==sha(raw('plan.json')) and ready['InputsSHA256']==sha(raw('inputs.bin')),'sealed plan/input differs')
    images={p.relative_to(root).as_posix() for d in ['native','host'] for p in (root/d).rglob('*') if p.is_file()}
    require(set(ready['Images'])==images,'image set differs')
    for name,value in ready['Images'].items():require(sha(raw(name))==value,'image differs: '+name)
    for profile in ['dev','release']:
        require(raw(f'native/{profile}/rust.dll')==(Path(OWNED)/f'native/{profile}/rust.dll').read_bytes(),'default Rust changed')
    require(raw('native/prior.dll')==(Path(PARENT)/'native/release/sharpest.dll').read_bytes(),'prior DLL differs')
    require(raw('host/paired-host.exe')==(Path(PARENT)/'host/paired-host.exe').read_bytes(),'native carrier differs')
    require(raw('native/release/sharpest.obj')==raw('preparation/guard-only/sharpest.obj'),'controlled probe not reproduced')
    release_ir=raw('native/release/sharpest.codegen.ll').decode('utf-8-sig')
    require('call fastcc void @sharpest_drop(' not in release_ir and
        'define internal fastcc void @sharpest_dealloc(ptr nonnull %object)' in release_ir,'late null-guard lowering missing')
    before=load('tools/before.json');after=load('tools/after.json')
    require(all(p['NodeFlag'] and p['NodeMode'] and p['CPU100ns']>=0 for p in before),'non-node tool at preflight')
    stable=before==after==[]
    commands=load('commands.json')
    require(commands==origin['Commands'] and all(c['ExitCode']==0 for c in commands),'command ledger failed/differs')
    require(len({c['Log'] for c in commands})==len(commands) and all((root/c['Log']).is_file() for c in commands),'command logs missing/duplicate')
    require(all(datetime.fromisoformat(c['StartedAt'])<datetime.fromisoformat(c['CompletedAt']) for c in commands),'command timestamps invalid')
    require(all(datetime.fromisoformat(a['CompletedAt'])<=datetime.fromisoformat(b['StartedAt']) for a,b in zip(commands,commands[1:])),'commands overlapped')
    require(next(i for i,c in enumerate(commands) if c['Log']=='tools/pre-gate-build.log')<next(i for i,c in enumerate(commands) if c['Log']=='verification/full.log'),'pre-gate build missing/reordered')
    workers=[c for c in commands if c['Log'].startswith('timing/')]
    require([c['Log'] for c in workers]==[f'timing/{g}/{i}.log' for g in groups for i in range(7)],'workers missing/reordered')
    require(datetime.fromisoformat(ready['At'])<datetime.fromisoformat(workers[0]['StartedAt']),'plan sealed after timing')
    require(datetime.fromisoformat(workers[-1]['CompletedAt'])<datetime.fromisoformat(next(c for c in commands if c['Log'].startswith('heap/'))['StartedAt']),'heap overlaps timing')
    host_ranges,_=pe(raw('host/paired-host.exe'));ids=set();out={};checked=0;cpu=Counter();durations=[];metas=[]
    for group,paths in groups.items():
        logs={};medians={}
        for i in range(7):
            command=next(c for c in workers if c['Log']==f'timing/{group}/{i}.log')
            require(command['Arguments']==[str(base/'host/paired-host.exe'),*(str(base/'native'/p) for p in paths),str(base/'inputs.bin'),str(i),str(i%6),str(base/f'timing/{group}/{i}.bin')],'invocation differs')
            data=gzip.decompress(raw(f'timing/{group}/{i}.bin.gz'));require(data[:8]==b'SPREUSE1','worker magic')
            size=struct.unpack_from('<I',data,8)[0];meta=json.loads(data[12:12+size]);at=12+size
            require((meta['Carrier'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'],meta['Calibrations'])==
                ('Native',i,API['LOAD_ORDERS'][i%6],10,12,[2,2,2]),'worker policy/calibration')
            require(meta['PID']==command['PID'] and meta['PID'] not in ids and meta['TID']>0,'wrong/reused PID');ids.add(meta['PID'])
            created=meta['ProcessCreationFileTime']/10000000-11644473600
            require(datetime.fromisoformat(command['StartedAt']).timestamp()-0.2<=created<=datetime.fromisoformat(command['CompletedAt']).timestamp(),'creation outside invocation')
            require(meta['Host']==str(base/'host/paired-host.exe') and meta['HostBase']>0 and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host_ranges),'wrong host/loop address')
            require(meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'CLR carrier/invalid QPC')
            require(len(meta['Modules'])==3 and len({m['Base'] for m in meta['Modules']})==3,'modules missing/overlap')
            for entry,name,path in zip(meta['Modules'],['Sharpest','Rust','OldClass'],paths):
                _,exports=pe(raw('native/'+path))
                require(entry['Name']==name and entry['Path']==str(base/'native'/path) and entry['Base']>0 and entry['Export']-entry['Base']==exports['check'],'wrong image/export')
            times={};last=meta['StartQpc']
            for c,s,side in API['sequence'](i):
                actual_c,actual_s,actual_side,count,t0,t1,tc,pc,cs,ce=ROW.unpack_from(data,at);at+=ROW.size
                require((actual_c,actual_s,actual_side,count)==(c,s,side,API['cases']()[c]['Calls']),'missing/reordered row')
                require(last<=t0<t1 and tc>=0 and pc>=0 and cs<4096 and ce<4096,'QPC/CPU invalid')
                require(data[at:at+4*count]==bytes(4*count),'wrong checker outcomes');at+=4*count;checked+=count
                times[c,s,side]=t1-t0;last=t1;durations.append((t1-t0)/meta['Frequency']*1000)
                cpu['ThreadZero']+=tc==0;cpu['ProcessZero']+=pc==0;cpu['ProcessorChanged']+=cs!=ce
            require(data[at:at+8]==b'SPREND01' and len(data)==at+20,'truncated/trailing worker')
            rows,end=struct.unpack_from('<Iq',data,at+8);require(rows==1440 and end>=last,'invalid footer')
            for c in range(40):
                for side in [1,2]:logs[i,c,side]=statistics.median(math.log(times[c,s,0]/times[c,s,side]) for s in range(12))
                for side in range(3):medians[i,c,side]=statistics.median(times[c,s,side]/meta['Frequency']*1000 for s in range(12))
            metas.append(meta)
        cases=[]
        for c,case in enumerate(API['cases']()):
            cases.append(dict(Name=case['Name'],ProcessMediansMs={n:[medians[i,c,j] for i in range(7)] for j,n in enumerate(['Sharpest','Rust','Prior'])},
                Logs={n:[logs[i,c,side] for i in range(7)] for side,n in [(1,'Rust'),(2,'Prior')]},
                Ratios={n:API['bounds']([logs[i,c,side] for i in range(7)]) for side,n in [(1,'Rust'),(2,'Prior')]}))
        overall={}
        for side,name in [(1,'Rust'),(2,'Prior')]:
            overall[name]={}
            for label,indices in [('All40',list(range(40))),('Nonempty34',plan['Nonempty'])]:
                values=[statistics.mean(logs[i,c,side] for c in indices) for i in range(7)]
                overall[name][label]=dict(Logs=values,**API['bounds'](values))
        out[group]=dict(Cases=cases,Overall=overall,
            CasesAboveRust125=[r['Name'] for r in cases if r['Ratios']['Rust']['GeometricMeanPairedProcessRatio']>1.25])
    regression_api=runpy.run_path(str(Path(__file__).with_name('branch-layout-regression.py')))
    inputs=regression_api['cases']()
    require(load('regression/inputs.json')==inputs,'supporting regression oracle differs')
    require(ready['SupplementalImages']=={n:sha(raw('regression/'+n)) for n in ['sharpest.dll','rust.dll','prior.dll']},'supporting images differ')
    preparation=load('regression/prepare.json')
    require(preparation['Images']==ready['SupplementalImages'] and all(c['ExitCode']==0 for c in preparation['Commands']),'supporting build failed')
    require(preparation['PriorCompilerSHA256']==sha((Path(PARENT)/'compiler/Sharpest.Compiler.dll').read_bytes()),'supporting prior compiler differs')
    for n,v in preparation['SourceSHA256'].items():require(origin['SourceSHA256'][n]==v,'supporting source differs')
    extra_logs={};extra_checked=0
    import random
    for i in range(7):
        value=load(f'regression/worker-{i}.json');command=next(c for c in commands if c['Log']==f'regression/worker-{i}.log')
        require(value['PrimaryBaseline']=='Rust' and value['FullAcceptance'] is False and value['Index']==i and value['PID']==command['PID'] and value['PID'] not in ids,'supporting scope/PID differs');ids.add(value['PID'])
        require(value['Images']=={n[:-4]:v for n,v in ready['SupplementalImages'].items()} and value['ClrModules']==[0,0,0],'supporting images/CLR differ')
        for side in ['sharpest','rust','prior']:
            module=value['Modules'][side];_,exports=pe(raw('regression/'+side+'.dll'))
            require(module['Path']==str(base/'regression'/f'{side}.dll') and module['Base']>0 and
                all(module['Exports'][n]-module['Base']==exports[n] for n in exports),'supporting module/path/export differs')
        rng=random.Random(0x5EED345+i);expected_order=[]
        for sample in range(12):
            order=list(range(8));rng.shuffle(order)
            for c in order:
                sides=['sharpest','rust','prior'];rng.shuffle(sides);expected_order.extend((c,sample,s) for s in sides)
        require(len(value['Rows'])==len(expected_order),'supporting rows missing')
        times={};last=0
        for row,key in zip(value['Rows'],expected_order):
            c,s,side=key;require((row['Case'],row['Sample'],row['Side'])==key,'supporting order differs')
            require(last<=row['Start']<row['End'] and row['CPU']>=0 and row['ThreadCPU']>=0,'supporting clock/CPU invalid');last=row['End']
            require(row['Values']==[inputs[c]['Expected']]*inputs[c]['Calls'],'supporting scalar outputs differ');extra_checked+=len(row['Values'])
            times[c,s,side]=row['End']-row['Start']
        for c in range(8):
            for side in ['rust','prior']:extra_logs[i,c,side]=statistics.median(math.log(times[c,s,'sharpest']/times[c,s,side]) for s in range(12))
    supplemental=[]
    for c,case in enumerate(inputs):
        supplemental.append(dict(Name=case['Export']+'-'+str(case['Count']),Logs={side:[extra_logs[i,c,side] for i in range(7)] for side in ['rust','prior']},
            Ratios={side:API['bounds']([extra_logs[i,c,side] for i in range(7)]) for side in ['rust','prior']}))
    supplemental_overall={side:API['bounds']([statistics.mean(extra_logs[i,c,side] for c in range(8)) for i in range(7)]) for side in ['rust','prior']}
    heaps={}
    for name,path in [('sharpest','release/sharpest.dll'),('rust','release/rust.dll'),('prior','prior.dll')]:
        value=load('heap/'+name+'.json')
        require(value['Runtime']=='10.0.10' and value['SHA256']==sha(raw('native/'+path)) and len(value['Rows'])==40,'heap scope')
        for i,(row,case) in enumerate(zip(value['Rows'],API['cases']())):
            n=len(case['First']);blocks=2*int(n>0)
            require((row['Case'],row['StoredLength'],row['QueryLength'],row['Expected'],row['Rounds'],row['WrongExpected'])==(i,n,len(case['Second']),case['Expected'],case['Rounds'],2),'heap descriptor/control')
            for h,control in [(row['Calibration'],True),(row['Heap'],False)]:
                count=1 if control else blocks;payload=17 if control else 6*n
                histogram={'17/0':1} if control else ({f'{2*n}/{0 if name.startswith("rust") else 8}':1,f'{4*n}/8':1} if n else {})
                expected=dict(PrimaryBaseline='Rust',Export='iat-control' if control else 'check',Count=17 if control else n,Seed=0 if control else case['Rounds'],Output=0,
                    Allocations=count,Frees=count,Reallocations=0,TotalRequestedBytes=payload,TotalResizeRequestedBytes=0,
                    PeakLiveBlocks=count,PeakLiveRequestedBytes=payload,RemainingBlocks=0,RemainingRequestedBytes=0,AllocationHistogram=histogram)
                require(all(h[k]==v for k,v in expected.items()),'heap allocations/control/leak')
                require(h['PeakLiveHeapBytes']>=payload and (count or h['PeakLiveHeapBytes']==0),'HeapSize invalid')
        heaps[name]=dict(Allocations=sum(r['Heap']['Allocations'] for r in value['Rows']),RequestedBytes=sum(r['Heap']['TotalRequestedBytes'] for r in value['Rows']),PeakHeapBytes=[r['Heap']['PeakLiveHeapBytes'] for r in value['Rows']])
    require(len({load('heap/'+n+'.json')['ProcessId'] for n in heaps})==3,'heap process reused')
    require(all(heaps[n]==heaps['sharpest'] for n in heaps),'actual heap differs')
    result=dict(PrimaryBaseline='RustDefault',FullAcceptance=False,FreshFullCompilerRegression=True,
        FullTests=tests.total(),PriorTests=oldtests.total(),FocusedTests=focused.total(),NativeExamples=30,
        GateInputs=len(gate['Before']),NativeCorpusOutcomes=262864*2,TimedOutcomes=checked,TimingRows=7*1440,
        SupplementalRegression=dict(Cases=supplemental,Overall=supplemental_overall,VerifiedScalars=extra_checked,Carrier='CPython ctypes; interpreter/call/output overhead included',FamilyCorrection=42),
        Groups=out,Heap=heaps,CPU=dict(cpu),BatchMs=dict(Min=min(durations),Median=statistics.median(durations),Max=max(durations)),
        BackgroundToolsStable=stable,WorkerMetadata=metas,
        ExploratoryDefaultRustThresholdPassed=stable and out['default']['Overall']['Rust']['All40']['BonferroniOneSided95Upper']<=1.10,
        ProcessMemoryMeasured=False,BuildCostsMeasured=False,GCComparisonMeasured=False)
    if (root/'verification/result.json').exists():
        saved=load('verification/result.json');saved.pop('RejectedDamages',None)
        require(saved==result,'saved result differs')
    if (root/'archive.json').exists() and not overlay:
        files=load('archive.json')['Files'];actual={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file() and p.relative_to(root).as_posix()!='archive.json'}
        require(set(files)==actual,'archive coverage')
        for n,v in files.items():require(sha(raw(n))==v,'archive differs: '+n)
    return result

def damage_checks(root):
    cases=[]
    def change(n,fn):
        d=json.loads((root/n).read_text(encoding='utf-8-sig'));fn(d);return json.dumps(d).encode()
    for n in ['sources/src/Sharpest.Compiler/NativeLlvm.cs','sources/src/Sharpest.Compiler/LlvmEmitter.cs',
            'sources/tests/Sharpest.Compiler.Tests/StorageReuseTests.cs','native/release/sharpest.dll','native/release/rust.dll','native/prior.dll','inputs.bin']:
        cases.append(('changed '+n,n,b'wrong'))
    for label,n,fn in [
        ('scope','provenance.json',lambda d:d.update(FullAcceptance=True)),
        ('missing full gate','verification/sharpest.trx',None),
        ('missing cases','plan.json',lambda d:d.update(PrimaryOverall=list(range(30)))),
        ('heap leak','heap/sharpest.json',lambda d:d['Rows'][0]['Heap'].update(RemainingBlocks=1)),
        ('heap calibration','heap/rust.json',lambda d:d['Rows'][0]['Calibration'].update(Allocations=0)),
        ('supporting wrong scalar','regression/worker-0.json',lambda d:d['Rows'][0]['Values'].__setitem__(0,-999)),
        ('supporting missing row','regression/worker-0.json',lambda d:d['Rows'].pop()),
        ('supporting prior compiler','regression/prepare.json',lambda d:d.update(PriorCompilerSHA256='0'*64))]:
        data=(root/n).read_bytes().replace(b'outcome="Passed"',b'outcome="Failed"',1) if fn is None else change(n,fn)
        cases.append((label,n,data))
    cases.append(('wrong native outcome','verification/native-status.bin.gz',gzip.compress(b'\1'+bytes(262864*8-1))))
    n='timing/default/0.bin.gz';data=gzip.decompress((root/n).read_bytes());size=struct.unpack_from('<I',data,8)[0];at=12+size
    for label,fn in [('truncated',lambda d:d.pop()),('wrong status',lambda d:struct.pack_into('<i',d,at+ROW.size,1)),
        ('equal-sum wrong status',lambda d:struct.pack_into('<ii',d,at+ROW.size,1,-1)),
        ('order',lambda d:struct.pack_into('<i',d,at+4,99)),('CPU',lambda d:struct.pack_into('<q',d,at+32,-1)),
        ('zero QPC',lambda d:struct.pack_into('<q',d,at+24,struct.unpack_from('<q',d,at+16)[0]))]:
        modified=bytearray(data);fn(modified);cases.append((label,n,gzip.compress(modified)))
    for label,fn in [('PID',lambda d:d.update(PID=0)),('CLR',lambda d:d.update(ClrModuleHandles=[1,0,0])),
        ('export',lambda d:d['Modules'][0].update(Export=0)),('path',lambda d:d['Modules'][1].update(Path='wrong')),
        ('control',lambda d:d.update(Calibrations=[0,0,0]))]:
        meta=json.loads(data[12:at]);fn(meta);text=json.dumps(meta).encode();cases.append((label,n,gzip.compress(data[:8]+struct.pack('<I',len(text))+text+data[at:])))
    if (root/'verification/result.json').exists():cases.append(('saved ratio','verification/result.json',change('verification/result.json',lambda d:d['Groups']['default']['Overall']['Rust']['All40'].update(GeometricMeanPairedProcessRatio=0.1))))
    rejected=[]
    for label,n,value in cases:
        try:verify(root,overlay={n:value})
        except (ValueError,KeyError,TypeError,OSError,struct.error,IndexError,ET.ParseError):rejected.append(label)
        else:raise ValueError('corruption accepted: '+label)
    return rejected

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',action='store_true');parser.add_argument('--save',action='store_true');parser.add_argument('--damage-checks',action='store_true')
    args=parser.parse_args();result=verify(args.directory,args.worktree)
    if args.damage_checks:result['RejectedDamages']=damage_checks(args.directory)
    if args.save:
        with (args.directory/'verification/result.json').open('x',encoding='utf-8') as file:json.dump(result,file,ensure_ascii=False,indent=2)
    print(json.dumps(result,ensure_ascii=False,indent=2))
