"""Read-only replay of reusable native-process memory and rejected post-O2 probes."""
import argparse
from datetime import datetime
from functools import cache
import gzip,hashlib,json,math,runpy,statistics,struct
from pathlib import Path

PARENT='benchmarks/results/2026-12-25-nullable-drops-validated-win-x64'
PARENT_SHA='D83A6173A1EFDE1243CBF3681D1F7E772788BC205F1AF299B34C8F97C39149A9'
PREPARATIONS={
    'benchmarks/results/2026-12-25-reusable-memory-win-x64':'1664B9B9B80F09D2D877D25D217D0E80B8D54871769C7C129D68961B071BBFAF',
    'benchmarks/results/2026-12-25-reusable-memory-verified-win-x64':'1ED5FF02C432C7732369818BE17C69BA2A5229CAED634394C04494E0E9254FFD'}
STAGES=['BeforeRead','AfterRead','AfterLoad','AfterCalibration','AfterWarmup','AfterWork','AfterUnload']
FIELDS=['WorkingSet','PeakWorkingSet','PrivateBytes','PeakPrivateCommit']
ORDER=[['empty','sharpest','rust'],['empty','rust','sharpest'],['sharpest','empty','rust'],
    ['sharpest','rust','empty'],['rust','empty','sharpest'],['rust','sharpest','empty']]
def require(value,message):
    if not value:raise ValueError(message)
def sha(data):return hashlib.sha256(data).hexdigest().upper()
@cache
def parent():
    for j,(name,digest) in enumerate(PREPARATIONS.items()):
        failed=Path(name);require(sha((failed/'archive.json').read_bytes())==digest,'preparation manifest differs')
        manifest=json.loads((failed/'archive.json').read_bytes())
        require(manifest['MemoryObservationCompleted']==bool(j) and manifest['ValidMemoryRecords']==21*j,'preparation scope differs')
        actual={p.relative_to(failed).as_posix() for p in failed.rglob('*') if p.is_file()}-{'archive.json'}
        require(actual==set(manifest['Files']),'preparation file set differs')
        for n,v in manifest['Files'].items():require(sha((failed/n).read_bytes())==v,'preparation file differs')
    p=Path(PARENT);require(sha((p/'archive.json').read_bytes())==PARENT_SHA,'parent manifest differs')
    api=runpy.run_path(str(p/'sources/eng/verify-nullable-drops.py'))
    return api,api['verify'](p)

def verify(root,worktree=False,overlay=None):
    overlay=overlay or {}
    def raw(n):return overlay[n] if n in overlay else (root/n).read_bytes()
    def load(n):return json.loads(raw(n).decode('utf-8-sig'))
    api,inherited=parent();origin=load('provenance.json');base=Path(origin['RecordedDirectory'])
    require((origin['Parent'],origin['ParentSHA256'])==(PARENT,PARENT_SHA),'wrong parent')
    require(origin['PreparationArchives']==PREPARATIONS,'wrong preparation archives')
    require(load('verification/parent.json')==inherited,'inherited verification differs')
    expected_sources={'eng/measure-reusable-memory.py','eng/verify-reusable-memory.py',
        'benchmarks/fastenshtein/reusable/memory-host/main.rs','eng/benchmark-tool-state.ps1',
        'modules/Fastenshtein/ReusableLevenshtein.sp','benchmarks/fastenshtein/reusable/Api.sp',
        'global.json','Directory.Build.props','AGENTS.md'}
    require(set(origin['SourceSHA256'])==expected_sources,'source set differs')
    for n,v in origin['SourceSHA256'].items():
        require(sha(raw('sources/'+n))==v,'source differs')
        if worktree:require(sha(Path(n).read_bytes())==v,'worktree differs: '+n)
    old_origin=json.loads((Path(PARENT)/'provenance.json').read_text(encoding='utf-8-sig'))
    for n,v in old_origin['GateInputs'].items():
        if n.endswith('.md') or '/bin/' in n:continue
        if worktree:require(sha(Path(n).read_bytes())==v,'inherited compiler input differs: '+n)
    for n in ['sharpest','rust']:
        require(raw(f'native/{n}.dll')==(Path(PARENT)/f'native/release/{n}.dll').read_bytes(),'DLL differs from measured parent')
    require(raw('inputs.bin')==(Path(PARENT)/'inputs.bin').read_bytes() and load('inputs.json')==api['API']['cases'](),'input corpus differs')
    plan=load('plan.json');order=[dict(ProcessIndex=i,Implementation=n) for i in range(7) for n in ORDER[i%6]]
    require(plan==dict(PrimaryBaseline='RustDefault',FullAcceptance=False,CompilerChanged=False,FreshFullCompilerRegression=False,
        ProcessMemoryMeasured=True,NativeHeapMeasured=False,BuildCostsMeasured=False,GCComparisonMeasured=False,
        ProcessesEach=7,Cases=40,WarmupPasses=1,WorkPasses=5,Stages=STAGES,Order=order,
        InputPolicy='same frozen 40 cases; original calls retained in input but one checker call per case per pass',
        Observation='self snapshots and process high-water counters through AfterUnload; report serialization excluded',
        Summary='per-stage median/min/max by implementation; no baseline subtraction or memory acceptance threshold',
        RejectedProbes='three-process point estimates only; no candidate adopted'),'scope/plan differs')
    ready=load('ready.json')
    require(ready['PlanSHA256']==sha(raw('plan.json')) and ready['InputsSHA256']==sha(raw('inputs.bin')),'ready fingerprints differ')
    require(set(ready['Images'])=={'host/memory-host.exe','native/sharpest.dll','native/rust.dll'},'image set differs')
    for n,v in ready['Images'].items():require(sha(raw(n))==v,'image fingerprint differs')
    require(load('tools/before.json')==load('tools/after.json')==[],'background gate failed')
    commands=load('commands.json')
    require(commands==origin['Commands'] and all(c['ExitCode']==0 for c in commands),'command ledger failed/differs')
    require(len({c['Log'] for c in commands})==len(commands) and all((root/c['Log']).is_file() for c in commands),'missing/duplicate command logs')
    for c in commands:require(datetime.fromisoformat(c['StartedAt'])<datetime.fromisoformat(c['CompletedAt']),'invalid command times')
    for a,b in zip(commands,commands[1:]):require(datetime.fromisoformat(a['CompletedAt'])<=datetime.fromisoformat(b['StartedAt']),'commands overlap')
    workers=[c for c in commands if c['Log'].startswith('memory/')]
    require([c['Log'] for c in workers]==[f'memory/{r["ProcessIndex"]}-{r["Implementation"]}.log' for r in order],'workers reordered/missing')
    require(datetime.fromisoformat(ready['At'])<datetime.fromisoformat(workers[0]['StartedAt']),'plan frozen after work')
    build=next(c for c in commands if c['Log']=='tools/host-build.log')
    require(build['Arguments']==['rustc','benchmarks/fastenshtein/reusable/memory-host/main.rs','--edition=2024','--target','x86_64-pc-windows-msvc',
        '-C','opt-level=2','-C','target-cpu=x86-64','-C','panic=abort','-C','debuginfo=1','-o',str(base/'host/memory-host.exe')],'host build differs')
    host_ranges,_=api['pe'](raw('host/memory-host.exe'));ids=set();rows=[]
    require({p.name for p in (root/'memory').glob('*.json')}=={f'{r["ProcessIndex"]}-{r["Implementation"]}.json' for r in order},'memory record set differs')
    for row,command in zip(order,workers):
        i=row['ProcessIndex'];name=row['Implementation'];n=f'memory/{i}-{name}.json';d=load(n)
        binary='-' if name=='empty' else str(base/f'native/{name}.dll')
        require(command['Arguments']==[str(base/'host/memory-host.exe'),binary,str(base/'inputs.bin'),str(i),str(base/n)],'memory invocation differs')
        identity=(d['PID'],d['ProcessCreationFileTime'])
        require(d['Carrier']=='Native' and d['ProcessIndex']==i and d['PID']==command['PID'] and d['PID']>0 and identity not in ids,'process identity differs');ids.add(identity)
        created=d['ProcessCreationFileTime']/10000000-11644473600
        require(datetime.fromisoformat(command['StartedAt']).timestamp()-0.2<=created<=datetime.fromisoformat(command['CompletedAt']).timestamp(),'creation outside invocation')
        require(d['Host']==str(base/'host/memory-host.exe') and d['HostBase']>0 and any(a<=d['LoopEntry']-d['HostBase']<b for a,b in host_ranges),'wrong host/loop address')
        require(d['Binary']==binary and d['ClrModuleHandles']==[0,0,0],'wrong DLL/CLR carrier')
        require(d['InputPath']==str(base/'inputs.bin') and d['InputBytes']==len(raw('inputs.bin')) and d['InputUnchanged'] is True,'input changed')
        require(d['MemoryApi']=='K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX','wrong memory API')
        if name=='empty':
            require(d['ModuleBase']==d['Export']==0 and d['Calibration'] is d['WarmupValues'] is d['Values'] is None,'empty host performed module work')
        else:
            _,exports=api['pe'](raw(f'native/{name}.dll'))
            require(d['ModuleBase']>0 and d['Export']-d['ModuleBase']==exports['check'],'wrong actual export')
            require(d['Calibration']==2 and d['WarmupValues']==[0]*40 and d['Values']==[0]*200,'wrong checker/control output')
        snapshots=d['Snapshots'];require([s['Stage'] for s in snapshots]==STAGES,'missing/reordered stages')
        qpc=d['StartQpc'];peak_ws=peak_private=0
        require(type(qpc) is int and qpc>0,'invalid start clock')
        for s in snapshots:
            require(type(s['Qpc']) is int and s['Qpc']>=qpc,'decreasing snapshot clock');qpc=s['Qpc']
            require(all(type(s[f]) is int and s[f]>0 for f in FIELDS),'invalid memory counter')
            require(s['PeakWorkingSet']>=max(peak_ws,s['WorkingSet']) and s['PeakPrivateCommit']>=max(peak_private,s['PrivateBytes']),'invalid process peak')
            peak_ws=s['PeakWorkingSet'];peak_private=s['PeakPrivateCommit']
        require(d['EndQpc']>=qpc and d['EndQpc']>d['StartQpc'],'invalid end clock')
        rows.append((name,d))
    summary={name:{stage:{field:dict(Median=statistics.median(values),Min=min(values),Max=max(values))
        for field in FIELDS for values in [[d['Snapshots'][j][field] for n,d in rows if n==name]]}
        for j,stage in enumerate(STAGES)} for name in ['empty','sharpest','rust']}
    # Independent replay of every exploratory status and point estimate; no confidence or acceptance claim.
    probe_plan=load('rejected-probes/plan.json');probe_base=Path(probe_plan['Parent'])
    require(probe_plan['Exploratory'] is True and probe_plan['FullAcceptance'] is False and probe_plan['ProductionChanged'] is False and
        probe_plan['Variants']==['cse','unswitch','o2'] and probe_plan['Processes']==3 and probe_plan['Cases']==40 and probe_plan['Samples']==12 and
        probe_plan['InputSHA256']==sha(raw('inputs.bin')),'probe scope differs')
    for n,v in probe_plan['Scripts'].items():require(sha(raw('rejected-probes/'+n))==v,'probe source differs')
    require(raw('rejected-probes/baseline/sharpest.obj')==(Path(PARENT)/'native/release/sharpest.obj').read_bytes(),'control object differs')
    for name in ['combine','vector']:require(raw(f'rejected-probes/{name}/sharpest.obj')==raw('rejected-probes/baseline/sharpest.obj'),'unchanged probe object differs')
    require(load('rejected-probes/corpus.json')==dict(Inputs=262864,Variants=['cse','unswitch','o2'],Rounds=3,WrongExpected=[2,2,2]),'probe corpus scope differs')
    require(gzip.decompress(raw('rejected-probes/corpus-status.bin.gz'))==bytes(262864*12),'wrong probe corpus output')
    require(load('rejected-probes/tools-before.json')==load('rejected-probes/tools-after.json')==[],'probe background gate failed')
    probe_commands=load('rejected-probes/commands.json');probe_result={};probe_checked=0
    require(all(c['ExitCode']==0 for c in probe_commands),'failed probe command')
    for variant in probe_plan['Variants']:
        image=raw(f'rejected-probes/{variant}/sharpest.dll');require(sha(image)==probe_plan['Images'][variant],'probe image differs')
        probe=load(f'rejected-probes/{variant}/probe.json');candidate=str(Path(next(n[5:] for n in probe['Arguments'] if n.startswith('/out:'))))
        require(probe['ExitCode']==0 and probe['InstructionSelectionFlags']==['-x86-branches-within-32B-boundaries'],'probe build differs')
        logs={};checked=0
        for i in range(3):
            data=gzip.decompress(raw(f'rejected-probes/{variant}/{i}.bin.gz'));size=struct.unpack_from('<I',data,8)[0];meta=json.loads(data[12:12+size]);at=12+size
            command=next(c for c in probe_commands if c['Log']==f'{variant}/{i}.log')
            identity=(meta['PID'],meta['ProcessCreationFileTime'])
            require(meta['PID']==command['PID'] and meta['PID']>0 and identity not in ids,'probe identity differs');ids.add(identity)
            require(data[:8]==b'SPREUSE1' and meta['ProcessIndex']==i and meta['Calibrations']==[2,2,2] and meta['ClrModuleHandles']==[0,0,0],'probe metadata differs')
            require(len(meta['Modules'])==3 and meta['LoadOrder']==api['API']['LOAD_ORDERS'][i%6] and meta['Warmups']==10 and meta['Samples']==12,'probe module/policy differs')
            probe_ranges,_=api['pe']((Path(PARENT)/'host/paired-host.exe').read_bytes())
            require(meta['Host']==str(probe_base/'host/paired-host.exe') and meta['HostBase']>0 and
                any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in probe_ranges),'probe host differs')
            require(command['Arguments']==[str(probe_base/'host/paired-host.exe'),candidate,str(probe_base/'native/release/rust.dll'),
                str(probe_base/'native/release/sharpest.dll'),str(probe_base/'inputs.bin'),str(i),str(i%6),str(Path(candidate).with_name(f'{i}.bin'))],'probe invocation differs')
            for entry,path,bytes_ in zip(meta['Modules'],[candidate,str(probe_base/'native/release/rust.dll'),str(probe_base/'native/release/sharpest.dll')],
                    [image,raw('native/rust.dll'),raw('native/sharpest.dll')]):
                _,exports=api['pe'](bytes_)
                require(entry['Path']==path and entry['Base']>0 and entry['Export']-entry['Base']==exports['check'],'probe image/export differs')
            times={};last=meta['StartQpc']
            for c,s,side in api['API']['sequence'](i):
                case,sample,impl,count,t0,t1,tc,pc,cs,ce=api['ROW'].unpack_from(data,at);at+=api['ROW'].size
                require((case,sample,impl,count)==(c,s,side,api['API']['cases']()[c]['Calls']),'probe row differs')
                require(last<=t0<t1 and tc>=0 and pc>=0 and cs<4096 and ce<4096,'invalid probe clocks/CPU')
                require(data[at:at+4*count]==bytes(4*count),'wrong timed probe output');at+=4*count;checked+=count;last=t1
                times[c,s,side]=t1-t0
            require(data[at:at+8]==b'SPREND01' and len(data)==at+20 and struct.unpack_from('<Iq',data,at+8)[0]==1440,'probe footer differs')
            for c in range(40):
                for side in [1,2]:logs[i,c,side]=statistics.median(math.log(times[c,s,0]/times[c,s,side]) for s in range(12))
        cases=[dict(Name=c['Name'],Rust=math.exp(statistics.mean(logs[i,j,1] for i in range(3))),Prior=math.exp(statistics.mean(logs[i,j,2] for i in range(3)))) for j,c in enumerate(api['API']['cases']())]
        overall={n:math.exp(statistics.mean(logs[i,c,side] for i in range(3) for c in range(40))) for n,side in [('Rust',1),('Prior',2)]}
        probe_result[variant]=dict(Exploratory=True,FullAcceptance=False,Processes=3,CheckedOutcomes=checked,Overall=overall,Cases=cases);probe_checked+=checked
    require(probe_result==load('rejected-probes/results.json'),'saved probe result differs')
    result=dict(PrimaryBaseline='RustDefault',FullAcceptance=False,CompilerChanged=False,FreshFullCompilerRegression=False,
        InheritedFullTests=inherited['FullTests'],InheritedGateInputs=inherited['GateInputs'],ProcessMemoryMeasured=True,
        Processes=21,MemorySnapshots=147,MemoryCheckerOutcomes=3360,Summary=summary,RejectedProbes=probe_result,
        ProbeCorpusOutcomes=788592,ProbeTimedOutcomes=probe_checked,BuildCostsMeasured=False,GCComparisonMeasured=False)
    if (root/'verification/result.json').exists():require(load('verification/result.json')==result,'saved memory summary differs')
    if (root/'archive.json').exists() and not overlay:
        files=load('archive.json')['Files'];actual={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'}
        require(actual==set(files),'archive file set differs')
        for n,v in files.items():require(sha(raw(n))==v,'archive file changed: '+n)
    return result

def damage_checks(root):
    tests=[]
    def change(n,fn):
        d=json.loads((root/n).read_text(encoding='utf-8-sig'));fn(d);return json.dumps(d).encode()
    for label,n,fn in [
        ('scope','plan.json',lambda d:d.update(FullAcceptance=True)),
        ('parent','provenance.json',lambda d:d.update(ParentSHA256='0'*64)),
        ('order','plan.json',lambda d:d['Order'].reverse()),
        ('input','memory/0-sharpest.json',lambda d:d.update(InputUnchanged=False)),
        ('PID','memory/0-sharpest.json',lambda d:d.update(PID=0)),
        ('creation','memory/0-sharpest.json',lambda d:d.update(ProcessCreationFileTime=0)),
        ('host','memory/0-sharpest.json',lambda d:d.update(LoopEntry=0)),
        ('DLL path','memory/0-sharpest.json',lambda d:d.update(Binary='other.dll')),
        ('export','memory/0-rust.json',lambda d:d.update(Export=0)),
        ('CLR','memory/0-rust.json',lambda d:d.update(ClrModuleHandles=[1,0,0])),
        ('calibration','memory/0-rust.json',lambda d:d.update(Calibration=0)),
        ('warmup','memory/0-rust.json',lambda d:d['WarmupValues'].__setitem__(0,1)),
        ('wrong status','memory/0-sharpest.json',lambda d:d['Values'].__setitem__(0,1)),
        ('equal-sum wrong status','memory/0-sharpest.json',lambda d:d['Values'].__setitem__(slice(0,2),[1,-1])),
        ('missing status','memory/0-sharpest.json',lambda d:d['Values'].pop()),
        ('empty executed','memory/0-empty.json',lambda d:d.update(Values=[0]*200)),
        ('API','memory/0-sharpest.json',lambda d:d.update(MemoryApi='other')),
        ('missing stage','memory/0-sharpest.json',lambda d:d['Snapshots'].pop()),
        ('stage order','memory/0-sharpest.json',lambda d:d['Snapshots'].reverse()),
        ('QPC','memory/0-sharpest.json',lambda d:d['Snapshots'][2].update(Qpc=0)),
        ('end QPC','memory/0-sharpest.json',lambda d:d.update(EndQpc=0)),
        ('negative memory','memory/0-sharpest.json',lambda d:d['Snapshots'][2].update(PrivateBytes=-1)),
        ('peak','memory/0-sharpest.json',lambda d:d['Snapshots'][2].update(PeakWorkingSet=0)),
        ('probe ratio','rejected-probes/results.json',lambda d:d['o2']['Overall'].update(Prior=0.1)),
        ('command failed','commands.json',lambda d:d[0].update(ExitCode=1))]:tests.append((label,n,change(n,fn)))
    for n in ['host/memory-host.exe','native/sharpest.dll','inputs.bin','sources/benchmarks/fastenshtein/reusable/memory-host/main.rs']:
        tests.append(('changed '+n,n,b'wrong'))
    rejected=[]
    for label,n,data in tests:
        try:verify(root,overlay={n:data})
        except (ValueError,KeyError,TypeError,OSError,struct.error,IndexError):rejected.append(label)
        else:raise ValueError('corruption accepted: '+label)
    return rejected
if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path)
    parser.add_argument('--worktree',action='store_true');parser.add_argument('--save',action='store_true');parser.add_argument('--damage-checks',action='store_true')
    args=parser.parse_args();result=verify(args.directory,args.worktree)
    if args.save:
        with (args.directory/'verification/result.json').open('x',encoding='utf-8') as f:json.dump(result,f,ensure_ascii=False,indent=2)
    if args.damage_checks:result['RejectedDamages']=damage_checks(args.directory)
    print(json.dumps(result,ensure_ascii=False,indent=2))
