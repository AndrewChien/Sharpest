"""Read-only validation of the NoInlining/CSV EOF experiment and fresh compiler gate."""
import argparse,copy,gzip,hashlib,json,math,runpy,statistics,struct,sys
from collections import Counter
from pathlib import Path
import xml.etree.ElementTree as ET
sys.dont_write_bytecode=True
PARENT_SHA='F19F064EE47F71474D8187BD81BEFCF74A3DFA127A91EF379A1B4F7AA271BBC5'
def require(ok,message):
    if not ok:raise ValueError(message)
def sha(data):return hashlib.sha256(data).hexdigest().upper()
def raw(root,name):
    path=root/name
    return path.read_bytes() if path.exists() else gzip.decompress(path.with_suffix(path.suffix+'.gz').read_bytes())
def read(root,name):return json.loads(raw(root,name).decode('utf-8-sig'))
def verify(root,worktree=False,rerun=False):
    scope=read(root,'scope.json')
    require(scope==dict(Round=146,ParentCommit='18e1cf6',PrimaryBaseline='Rust',CompilerChanged=True,LibraryChanged=True,
        FreshFullGate=True,NewProcessMemory=False,GCComparison=False,BuildCostsMeasured=False,CompleteSecondModule=False),'Scope differs')
    require(sha(raw(root,'parent-archive.json'))==PARENT_SHA,'Parent archive differs');parent=read(root,'parent-archive.json')
    api=runpy.run_path(str(root/'sources/eng/analyze-csv-scan.py'))
    for name in ['eng/analyze-csv-scan.py','eng/csv-scan-corpus.py']:
        require(sha(raw(root,'sources/'+name))==parent['Files']['sources/'+name],'Inherited analyzer differs')
    before=read(root,'gate/inputs-before.json');require(before==read(root,'gate/inputs-after.json'),'Gate input drift')
    for name,value in before.items():
        prefix='assemblies/' if '/bin/' in name else 'sources/'
        require(sha(raw(root,prefix+name))==value,'Gate snapshot differs: '+name)
        if worktree and prefix=='sources/':require(sha(Path(name).read_bytes())==value,'Worktree input differs: '+name)
    def tests(name):
        tree=ET.fromstring(gzip.decompress(raw(root,name)));counts=tree.find('.//{*}Counters').attrib
        require(int(counts['failed'])==int(counts['notExecuted'])==0 and counts['total']==counts['passed'],'Incomplete full gate')
        return int(counts['total']),Counter(e.attrib['testName'] for e in tree.findall('.//{*}UnitTestResult'))
    total,current=tests('gate/full.trx.gz');old,prior=tests('parent-full.trx.gz')
    require(total==9679 and old==9651 and not prior-current and sum((current-prior).values())==28,'Test retention differs')
    require(len(list((root/'gate/examples').glob('*.exe')))==39,'Native examples missing')
    require(sha(raw(root,'parent-full.trx.gz'))==parent['Files']['parent-full.trx.gz'],'Prior gate binding differs')
    for name in ['cases.json','correctness-cases.json','heap-inputs.bin','original.json']:
        # Parent manifests hash compressed storage; bind that exact storage as well.
        require(sha((root/(name+'.gz')).read_bytes())==parent['Files'][name+'.gz'],'Parent task binding differs: '+name)
    require(raw(root,'oracle-current.json')==raw(root,'original.json'),'Current C# original-field oracle differs')
    cases=read(root,'cases.json');correct=read(root,'correctness-cases.json')
    experiment=root/'experiment';ready=read(experiment,'ready.json')
    for name,value in ready.items():require(sha(raw(experiment,name))==value,'Measured image/input differs: '+name)
    require(sha(raw(experiment,'host/host.exe'))==parent['Files']['host/host.exe'],'Native host differs')
    require(raw(experiment,'inputs.bin')==api['encode'](cases),'Timed input differs')
    require(sha(raw(experiment,'native/parent.dll'))==parent['Files']['native/release/sharpest.dll'] and
        sha(raw(experiment,'native/rust.dll'))==parent['Files']['native/release/rust.dll'],'Measured baselines differ')
    require(read(experiment,'plan.json')==dict(Primary='candidate/Rust',Secondary='candidate/parent',ProcessesEach=7,Samples=12,Warmups=10,
        Cases=28,FamilyEach=31,Acceptance='Both empty candidate/parent upper < 0.95; main24 candidate/Rust upper <= 1.10; no nonempty main candidate/parent lower > 1.02. Retain all cases and failed candidates.',
        NativeInput='parent fixed inputs.bin',GCComparison=False,FreshProcessMemory=False,Scope='NoInlining method attribute plus CSV EOF wrapper experiment; no preselection timing pilot'),'Experiment plan differs')
    native_outputs=read(root,'native/outputs.json');require(len(native_outputs)==696,'Native coverage differs');seen=set()
    for row in native_outputs:
        key=(row['Profile'],row['Case']);require(key not in seen and key[0] in ['dev','release'] and 0<=key[1]<348,'Duplicate native result');seen.add(key)
        require(row['Actual']==correct[key[1]]['Expected'],'Native output differs')
    code={}
    for profile in ['dev','release']:
        image=raw(root,f'native/{profile}/sharpest.dll');code[profile]=api['export_summary'](image)
        if profile=='release':require(image==raw(experiment,'native/candidate.dll'),'Final and measured candidate differ')
        source=raw(root,f'native/{profile}/sharpest.ll').decode();optimized=raw(root,f'native/{profile}/sharpest.codegen.ll').decode()
        import re
        method=re.search(r'; TinyCsvParser.Native.CsvBufferReader.ReadNext\s+define internal i1 @s(\d+)\([^\n]*\) noinline \{',source)
        require(method is not None,'ReadNext noinline lowering absent')
        group=re.search(r'(?m)^define[^\n]*@s'+method[1]+r'\([^\n]* #(\d+)',optimized)
        require(group is not None and re.search(r'(?m)^attributes #'+group[1]+r' = \{[^\n]*\bnoinline\b',optimized) is not None,'Actual noinline attribute absent')
        if rerun:
            import ctypes
            dll=ctypes.CDLL(str((root/f'native/{profile}/sharpest.dll').resolve()));fn=dll.csv_scan;fn.restype=ctypes.c_int;fn.argtypes=[ctypes.c_void_p]+[ctypes.c_int]*10
            for c in correct:
                units=(ctypes.c_uint16*len(c['Input']))(*c['Input']);require(fn(units,len(units),*c['Arguments'])==c['Expected'],'Archived native output differs')
        trace=read(root,f'heap/{profile}.json');old_trace=read(root,f'heap/parent-{profile}.json')
        require(trace['Runtime']=='10.0.10' and trace['SHA256']==sha(image),'Heap runtime/image differs')
        require(sha(raw(root,f'heap/parent-{profile}.json'))==parent['Files'][f'heap/{profile}-sharpest.json'],'Parent heap binding differs')
        require(trace['Rows']==old_trace['Rows'],'Heap calls/control/outputs differ from frozen parent')
    host_ranges=api['ranges'](raw(experiment,'host/host.exe'))
    image_code={n:api['export_summary'](raw(experiment,'native/'+n+'.dll')) for n in ['candidate','rust','parent']}
    image_ranges={n:api['ranges'](raw(experiment,'native/'+n+'.dll')) for n in image_code}
    pids=set();timed=zero=0;comparisons={}
    calibration=api['API']['mix'](-2128831035,-2128831035)
    for baseline in ['rust','parent']:
        logs=[];durations={c['Name']:[[],[]] for c in cases}
        for index in range(7):
            data=gzip.decompress(raw(experiment,f'timing/{baseline}/{index}.bin.gz'));require(data[:8]==b'SPCSV001','Timing header differs')
            n=struct.unpack_from('<I',data,8)[0];meta=json.loads(data[12:12+n]);at=12+n
            require(meta['ProcessIndex']==index and meta['LoadOrder']==([0,1] if index%2==0 else [1,0]) and meta['Warmups']==10 and meta['Samples']==12,'Timing metadata differs')
            require(meta['PID'] not in pids and meta['ClrModuleHandles']==[0,0,0] and meta['Calibrations']==[calibration]*2,'Timing PID/CLR/calibration differs');pids.add(meta['PID'])
            require(api['native_address'](meta['HostBase'],meta['LoopEntry'],host_ranges),'Loop outside native host')
            require([m['Name'] for m in meta['Modules']]==['Sharpest','Rust'],'Module roles differ')
            for name,m in zip(['candidate',baseline],meta['Modules']):
                require(Path(m['Path']).name==name+'.dll' and m['Export']-m['Base']==image_code[name]['RVA'] and api['native_address'](m['Base'],m['Export'],image_ranges[name]),'Actual timed DLL/export differs')
            samples={};last=meta['StartQpc']
            for c,s,side in api['sequence'](index):
                ci,si,ki,count,start,end,tc,pc,cs,ce=api['ROW'].unpack_from(data,at);at+=56
                require((ci,si,ki,count)==(c,s,side,cases[c]['Calls']),'Timing order/count differs')
                require(last<=start<end and meta['Frequency']>0 and tc>=0 and pc>=0,'Invalid timing clocks');last=end;zero+=tc==0
                values=struct.unpack_from('<'+'i'*count,data,at);at+=count*4
                require(all(v==cases[c]['Expected'] for v in values),'Timed output differs');timed+=count;samples[c,s,side]=end-start
                durations[cases[c]['Name']][side].append((end-start)/meta['Frequency']/count*1e9)
            require(data[at:at+8]==b'SPCSEND1' and len(data)==at+20 and struct.unpack_from('<I',data,at+8)[0]==672 and struct.unpack_from('<q',data,at+12)[0]>=last,'Timing trailer differs')
            logs.append([statistics.median(math.log(samples[c,s,0]/samples[c,s,1]) for s in range(12)) for c in range(28)])
        rows=[dict(Name=c['Name'],**api['bounds']([p[i] for p in logs]),CandidateMedianNs=statistics.median(durations[c['Name']][0]),BaselineMedianNs=statistics.median(durations[c['Name']][1])) for i,c in enumerate(cases)]
        aggregates={n:api['bounds']([statistics.mean(p[i] for i in indices) for p in logs]) for n,indices in [('main24',range(24)),('borrow12',range(0,24,2)),('owned12',range(1,24,2))]}
        comparisons[baseline]=dict(Timing=rows,Aggregates=aggregates)
    before_tools=read(experiment,'tools/before.json');stable=before_tools==read(experiment,'tools/after.json') and all(p['NodeFlag'] for p in before_tools)
    accepted=stable and all(x['Upper']<.95 for x in comparisons['parent']['Timing'][24:26]) and comparisons['rust']['Aggregates']['main24']['Upper']<=1.10 and not any(x['Lower']>1.02 for x in comparisons['parent']['Timing'][:24])
    exploratory=dict(Verified=True,Accepted=accepted,BackgroundStable=stable,UniquePIDs=len(pids),TimedOutputs=timed,Comparisons=comparisons)
    require(exploratory==read(experiment,'analysis.json'),'Saved experiment analysis differs')
    return dict(Verified=True,Tests=total,RetainedPrior=old,AddedTests=28,NativeExamples=39,GateInputs=len(before),NativeCorrectness=696,HeapRows=58,
        NativeRerun=rerun,TimingProcesses=len(pids),TimingBatches=9408,TimedOutputs=timed,QuantizedZeroThreadCpuSamples=zero,
        BackgroundStable=stable,CandidateAccepted=accepted,ActualExportCode=code,Comparisons=comparisons,NewProcessMemory=False,FullAcceptance=False)

def check(root,worktree=False,rerun=False,damage=False):
    manifest=read(root,'archive.json');files={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file() and p!=root/'archive.json'}
    require(files==set(manifest['Files']) and manifest['Round']==146 and manifest['Frozen'] is True,'Archive scope/file set differs')
    for name,value in manifest['Files'].items():require((root/name).resolve().is_relative_to(root.resolve()) and sha((root/name).read_bytes())==value,'Archive bytes differ: '+name)
    require(sum((root/n).stat().st_size for n in files)==manifest['CoveredBytes'],'Archive size differs')
    result=verify(root,worktree,rerun);expected=copy.deepcopy(result);expected['NativeRerun']=False
    require(expected==read(root,'analysis.json'),'Saved final analysis differs')
    rejected=[]
    if damage:
        original=globals()['raw']
        def reject(label,name,mutate):
            data=read(root,name);mutate(data);overlay=json.dumps(data).encode()
            globals()['raw']=lambda r,n:overlay if (r/n).resolve()==(root/name).resolve() else original(r,n)
            try:verify(root)
            except (ValueError,KeyError,struct.error) as error:rejected.append(dict(Case=label,Rejected=True,Diagnostic=str(error)))
            else:raise RuntimeError('Damage accepted: '+label)
            finally:globals()['raw']=original
        reject('false GC claim','scope.json',lambda x:x.update(GCComparison=True))
        reject('wrong baseline','scope.json',lambda x:x.update(PrimaryBaseline='DotNet'))
        reject('missing input fingerprint','gate/inputs-after.json',lambda x:x.pop(next(iter(x))))
        reject('forged native output','native/outputs.json',lambda x:x[0].update(Actual=0))
        reject('missing native observation','native/outputs.json',lambda x:x.pop())
        reject('duplicate native observation','native/outputs.json',lambda x:x.__setitem__(1,x[0]))
        reject('heap runtime','heap/release.json',lambda x:x.update(Runtime='10.0.14'))
        reject('heap leak','heap/dev.json',lambda x:x['Rows'][0]['Heap'].update(RemainingBlocks=1))
        reject('heap calibration','heap/release.json',lambda x:x['Rows'][0]['Calibration'].update(Allocations=0))
        reject('saved acceptance forged','experiment/analysis.json',lambda x:x.update(Accepted=False))
    return dict(Verified=True,CoveredFiles=len(files),CoveredBytes=manifest['CoveredBytes'],Tests=result['Tests'],AddedTests=28,
        NativeCorrectness=696,HeapRows=58,TimedOutputs=result['TimedOutputs'],CandidateAccepted=result['CandidateAccepted'],NativeRerun=rerun,DamageChecks=rejected,FullAcceptance=False)
if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path);p.add_argument('--worktree',action='store_true');p.add_argument('--rerun-native',action='store_true');p.add_argument('--damage-checks',action='store_true');p.add_argument('--output',type=Path)
    a=p.parse_args();result=check(a.directory,a.worktree,a.rerun_native,a.damage_checks);text=json.dumps(result,indent=2)+'\n'
    if a.output:a.output.write_text(text,encoding='utf-8')
    print(text if not a.output else 'Archive verified: '+str(a.output))
