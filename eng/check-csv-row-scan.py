"""Independently recompute actual-row outputs, heap, paired process timing and native memory."""
from pathlib import Path
from collections import Counter
import argparse,ctypes,gzip,hashlib,itertools,json,math,runpy,statistics,struct,sys,xml.etree.ElementTree as ET
sys.dont_write_bytecode=True
BASE=runpy.run_path(str(Path(__file__).with_name('analyze-csv-scan.py')))
PARENT_SHA='8952E4682E822F690CC1622882F6AA5166F7FCE9C40085DB6092E0DDF1D3B2A7'
HISTORY_SHA='F19F064EE47F71474D8187BD81BEFCF74A3DFA127A91EF379A1B4F7AA271BBC5'
def require(ok,message):
    if not ok:raise ValueError(message)
def sha(data):return hashlib.sha256(data).hexdigest().upper()
def raw(root,name):
    path=root/name;return path.read_bytes() if path.exists() else gzip.decompress(path.with_suffix(path.suffix+'.gz').read_bytes())
def read(root,name):return json.loads(raw(root,name).decode('utf-8-sig'))

def verify(root,gate=False,measured=False,sealed=False,rerun=False,worktree=False):
    scope=read(root,'scope.json');require(scope['Round']==152 and scope['PrimaryBaseline']=='Rust' and scope['FullAcceptance'] is False and scope['GCComparison'] is False,'Scope')
    require(scope['CompilerChanged'] is False and scope['ProductionLibraryChanged'] is False and scope['FreshFullGateRequired'] is True,'Production scope')
    parent=read(root,'parent-archive.json');require(sha(raw(root,'parent-archive.json'))==PARENT_SHA,'Parent manifest')
    historical=read(root,'historical-archive.json')
    require(sha(raw(root,'historical-archive.json'))==HISTORY_SHA,'Historical manifest')
    require(sha(raw(root,'native/release/historical.dll'))==historical['Files']['native/release/sharpest.dll'],'Historical code')
    api=BASE['API'];require(read(root,'datasets.json')==api['datasets']()+api['datasets'](memory=True),'Declared corpus')
    original=read(root,'original.json');require(len(original)==174,'Original case coverage')
    require([c['Name'] for c in original[:15]]==[c['Name'] for c in read(root,'datasets.json')],'Main dataset identity')
    old=json.loads(gzip.decompress((root/'historical-original.json.gz').read_bytes()))
    require(sha((root/'historical-original.json.gz').read_bytes())==historical['Files']['original.json.gz'],'Historical original oracle binding')
    require(original==old,'Fresh row C# and pinned historical original outputs')
    cases=[];correct=[];memory=[]
    for c in original:
        require(api['expected'](c['Rows'])==c['Expected'],'Independent original output')
        for mode in [0,1]:
            item=dict(Name=c['Name']+('-borrow' if mode==0 else '-owned'),Input=c['Input'],Arguments=api['configured'](c,mode),Expected=c['Expected'],Group=c['Group'],Calls=max(1,min(4096,262144//max(1,len(c['Input'])))))
            correct.append(item)
            if c['Group'] in ['main','empty','error']:cases.append(item)
            if c['Group']=='memory' and mode==1:memory.append(item)
    require((len(cases),len(correct),len(memory))==(28,348,1),'Task count')
    require(read(root,'cases.json')==cases and read(root,'correctness-cases.json')==correct and read(root,'memory-cases.json')==memory,'Case values')
    for name,items in [('inputs.bin',cases),('memory-input.bin',memory),('heap-inputs.bin',cases+memory)]:require(raw(root,name)==BASE['encode'](items),'Ordered binary inputs: '+name)
    code={};native=0;heap_count=0;originals={c['Name']:c['Rows'] for c in original};heap_summary={}
    for profile in ['dev','release']:
        code[profile]={}
        output=read(root,f'native/{profile}/outputs.json')
        require(len(output)==1044 and len({(v['Case'],v['Implementation']) for v in output})==1044,'Native result coverage')
        for value in output:
            require(value['Implementation'] in ['sharpest','rust','reader'] and 0<=value['Case']<348 and value['Actual']==correct[value['Case']]['Expected'],'Native complete output');native+=1
        dump=read(root,f'native/{profile}/codegen/manifest.json')
        require(dump['PrimaryBaseline']=='Rust' and len(dump['Binaries'])==2 and {v['Implementation'] for v in dump['Binaries']}=={'sharpest','rust'},'Actual code evidence')
        for v in dump['Binaries']:
            require(v['SHA256']==sha(raw(root,f'native/{profile}/'+v['Implementation']+'.dll')),'Actual dump binding')
            for suffix in ['pe.txt','disasm.txt']:require(len(raw(root,f'native/{profile}/codegen/'+v['Implementation']+'.'+suffix))>100,'Actual DLL dump')
        for side in ['sharpest','rust','reader']:
            code[profile][side]=BASE['export_summary'](raw(root,f'native/{profile}/{side}.dll'))
            if rerun:
                dll=ctypes.CDLL(str((root/f'native/{profile}/{side}.dll').resolve()));fn=dll.csv_scan;fn.restype=ctypes.c_int;fn.argtypes=[ctypes.c_void_p]+[ctypes.c_int]*10
                for c in correct:
                    units=(ctypes.c_uint16*len(c['Input']))(*c['Input']);require(fn(units,len(units),*c['Arguments'])==c['Expected'],'Frozen native rerun')
            heap=read(root,f'heap/{profile}-{side}.json');require(heap['Runtime']=='10.0.10' and heap['SHA256']==sha(raw(root,f'native/{profile}/{side}.dll')),'Heap image/runtime')
            require(len(heap['Rows'])==29,'Heap coverage');summary=[]
            for index,(r,c) in enumerate(zip(heap['Rows'],cases+memory)):
                require(r['Case']==index and r['Arguments']==c['Arguments'] and r['InputLength']==len(c['Input']) and r['Expected']==c['Expected'],'Heap arguments')
                control=r['Calibration'];require(control['AllocationHistogram']=={'17/0':1} and control['Allocations']==control['Frees']==1 and control['RemainingBlocks']==0,'IAT calibration')
                model=BASE['heap_model'](c,originals[c['Name'].rsplit('-',1)[0]],'rust' if side=='rust' else 'sharpest');sizes=Counter()
                observed=r['Heap']
                for key,count in observed['AllocationHistogram'].items():
                    size,flags=map(int,key.split('/'));require(flags in [0,8],'Allocation flag');sizes[str(size)]+=count
                require(dict(sizes)==model.pop('SizeHistogram'),'Actual heap sizes')
                require(all(observed[k]==v for k,v in model.items()) and observed['Output']==c['Expected'],'Heap resource model')
                require(observed['PeakLiveHeapBytes']>=observed['PeakLiveRequestedBytes'],'Heap extent')
                summary.append(dict(Name=c['Name'],**observed));heap_count+=1
            heap_summary[profile+'-'+side]=summary
    plan=read(root,'plan.json');require((plan['Primary'],plan['Comparisons'],plan['ProcessesEach'],plan['Samples'],plan['Warmups'],plan['Cases'],plan['FamilyEach'])==('candidate/Rust',['rust','reader','historical'],7,12,10,28,31),'Plan')
    require(plan['MainIndices']==list(range(24)) and plan['Aggregates']==['main24','borrow12','owned12'] and plan['FullAcceptance'] is False and plan['GCComparison'] is False,'Plan acceptance')
    require(plan['Decision']=='main24 candidate/Rust upper<=1.10; explain any case ratio>1.25; disclose every reader/historical regression. No API replacement inferred.','Predeclared decision')
    require(plan['Memory']==dict(ProcessesEach=7,Implementations=['empty','sharpest','rust','reader'],WarmupCalls=1,WorkCalls=5,Stages=['BeforeRead','AfterRead','AfterLoad','AfterCalibration','AfterWarmup','AfterWork','AfterUnload']),'Memory plan')
    require(plan['Build']['ProcessesEach']==7 and plan['Build']['Implementations']==['sharpest','rust'] and plan['Build']['Acceptance'] is False,'Build plan')
    gate_summary=None
    if gate or measured:
        before=read(root,'gate/inputs-before.json');require(before==read(root,'gate/inputs-after.json') and len(before)>780,'Gate inputs')
        for name,value in before.items():
            folder='assemblies' if '/bin/' in name else 'sources';require(sha(raw(root,folder+'/'+name))==value,'Gate snapshot: '+name)
            if worktree:require(sha(Path(name).read_bytes())==value,'Worktree drift: '+name)
        trx=ET.fromstring(gzip.decompress(raw(root,'gate/full.trx.gz')));previous=ET.fromstring(gzip.decompress(raw(root,'parent-full.trx.gz')))
        require(sha(raw(root,'parent-full.trx.gz'))==parent['Files']['gate/full.trx.gz'],'Parent gate binding')
        counts=trx.find('.//{*}Counters').attrib;require([int(counts[k]) for k in ['total','passed','failed','notExecuted']]==[10734,10734,0,0],'Full gate counts')
        def tests(tree):return Counter((v.attrib['testId'],v.attrib['testName'],v.attrib['outcome']) for v in tree.findall('.//{*}UnitTestResult'))
        old,new=tests(previous),tests(trx);require(sum(old.values())==10573 and sum(new.values())==10734 and not old-new,'Every parent execution')
        examples=list((root/'gate/examples').glob('*.exe'));prior=list((root/'gate/parent-examples').glob('*.exe'))
        require(len(examples)==45 and len(prior)==44,'Native examples')
        pe=runpy.run_path(str(Path(__file__).with_name('check-span-ranges.py')))['PE']
        for p in prior:require(pe(p).text_hash()==pe(root/'gate/examples'/p.name).text_hash(),'Prior example text: '+p.name)
        gate_summary=dict(Tests=10734,Added=161,Examples=45,Inputs=len(before),OldExamplesUnchanged=44)
    result=dict(PrimaryBaseline='Rust',OriginalCases=174,NativeCorrectness=native,HeapRecords=heap_count,ActualExportCode=code,Heap=heap_summary,Gate=gate_summary,FullAcceptance=False)
    if measured:
        ready=read(root,'ready.json')
        for name,value in ready.items():require(sha(raw(root,name))==value,'Measured input/image: '+name)
        require(set(ready)=={'plan.json','inputs.bin','memory-input.bin','host/host.exe',*[f'native/release/{s}.dll' for s in ['sharpest','rust','reader','historical']]},'Measured fingerprint set')
        before_tools=read(root,'tools/before.json');after_tools=read(root,'tools/after.json');stable=before_tools==after_tools and all(p['NodeFlag'] for p in before_tools)
        host_ranges=BASE['ranges'](raw(root,'host/host.exe'));image_ranges={s:BASE['ranges'](raw(root,f'native/release/{s}.dll')) for s in ['sharpest','rust','reader','historical']}
        release={s:BASE['export_summary'](raw(root,f'native/release/{s}.dll')) for s in image_ranges};pids=set();comparisons={};timed=zero=0
        calibration=BASE['API']['mix'](-2128831035,-2128831035)
        for baseline in ['rust','reader','historical']:
            logs=[];durations={c['Name']:[[],[]] for c in cases}
            for index in range(7):
                data=gzip.decompress(raw(root,f'timing/{baseline}/{index}.bin.gz'));require(data[:8]==b'SPCSV001','Timing header')
                n=struct.unpack_from('<I',data,8)[0];meta=json.loads(data[12:12+n]);at=12+n
                require(meta['ProcessIndex']==index and meta['LoadOrder']==([0,1] if index%2==0 else [1,0]) and meta['Warmups']==10 and meta['Samples']==12,'Process/order/warmup')
                require(meta['PID'] not in pids and meta['ClrModuleHandles']==[0,0,0] and meta['Calibrations']==[calibration]*2,'PID/CLR/calibration');pids.add(meta['PID'])
                require(BASE['native_address'](meta['HostBase'],meta['LoopEntry'],host_ranges),'Native loop location')
                require([m['Name'] for m in meta['Modules']]==['Sharpest','Rust'],'Host slot labels')
                for side,m in zip(['sharpest',baseline],meta['Modules']):
                    require(Path(m['Path']).name==side+'.dll' and m['Export']-m['Base']==release[side]['RVA'] and BASE['native_address'](m['Base'],m['Export'],image_ranges[side]),'Actual timed role/image/export')
                samples={};last=meta['StartQpc']
                for c,s,side in BASE['sequence'](index):
                    ci,si,ki,count,start,end,tc,pc,cs,ce=BASE['ROW'].unpack_from(data,at);at+=BASE['ROW'].size
                    require((ci,si,ki,count)==(c,s,side,cases[c]['Calls']),'Timing order/count')
                    require(last<=start<end and meta['Frequency']>0 and tc>=0 and pc>=0,'Clocks');last=end;zero+=tc==0
                    values=struct.unpack_from('<'+'i'*count,data,at);at+=count*4
                    require(all(v==cases[c]['Expected'] for v in values),'Every timed output');timed+=count;samples[c,s,side]=end-start
                    durations[cases[c]['Name']][side].append((end-start)/meta['Frequency']/count*1e9)
                require(data[at:at+8]==b'SPCSEND1' and struct.unpack_from('<I',data,at+8)[0]==672 and len(data)==at+20 and struct.unpack_from('<q',data,at+12)[0]>=last,'Timing trailer')
                logs.append([statistics.median(math.log(samples[c,s,0]/samples[c,s,1]) for s in range(12)) for c in range(28)])
            rows=[]
            for c,item in enumerate(cases):
                stat=BASE['bounds']([r[c] for r in logs]);stat.update(Name=item['Name'],CandidateMedianNs=statistics.median(durations[item['Name']][0]),BaselineMedianNs=statistics.median(durations[item['Name']][1]));rows.append(stat)
            aggregates={name:BASE['bounds']([statistics.mean(r[c] for c in ids) for r in logs]) for name,ids in [('main24',list(range(24))),('borrow12',list(range(0,24,2))),('owned12',list(range(1,24,2)))]}
            comparisons[baseline]=dict(Cases=rows,Aggregates=aggregates,Regressions=[r['Name'] for r in rows if r['Lower']>1])
        memory_rows={s:[] for s in ['empty','sharpest','rust','reader']}
        for index,side in itertools.product(range(7),memory_rows):
            r=read(root,f'memory/{index}-{side}.json')
            require(r['ProcessIndex']==index and r['PID'] not in pids and r['InputUnchanged'] is True and r['ClrModuleHandles']==[0,0,0],'Memory process/input');pids.add(r['PID'])
            require(BASE['native_address'](r['HostBase'],r['LoopEntry'],host_ranges),'Native memory loop')
            require(r['InputBytes']==len(raw(root,'memory-input.bin')),'Memory input bytes')
            if side=='empty':require(r['Binary']=='-' and r['ModuleBase']==r['Export']==0 and r['Values'] is r['WarmupValues'] is r['Calibration'] is None,'Empty host')
            else:
                require(r['Calibration']==calibration and r['Values']==[memory[0]['Expected']]*5 and r['WarmupValues']==[memory[0]['Expected']],'Memory actual values')
                require(Path(r['Binary']).name==side+'.dll' and r['Export']-r['ModuleBase']==release[side]['RVA'] and BASE['native_address'](r['ModuleBase'],r['Export'],image_ranges[side]),'Actual memory image')
            require([s['Stage'] for s in r['Snapshots']]==plan['Memory']['Stages'],'Memory stages');last=r['StartQpc'];highw=highp=0
            for snap in r['Snapshots']:
                require(last<=snap['Qpc']<=r['EndQpc'] and snap['WorkingSet']>0 and snap['PrivateBytes']>0 and snap['PeakWorkingSet']>=max(highw,snap['WorkingSet']) and snap['PeakPrivateCommit']>=max(highp,snap['PrivateBytes']),'Memory values/highwater')
                last=snap['Qpc'];highw=snap['PeakWorkingSet'];highp=snap['PeakPrivateCommit']
            memory_rows[side].append(r)
        memory_summary={side:{stage:{field:dict(Median=statistics.median(v),Min=min(v),Max=max(v)) for field in ['WorkingSet','PeakWorkingSet','PrivateBytes','PeakPrivateCommit'] for v in [[r['Snapshots'][at][field] for r in rows]]} for at,stage in enumerate(plan['Memory']['Stages'])} for side,rows in memory_rows.items()}
        builds=read(root,'build-cost/records.json');require(len(builds)==14,'Build process count');build_pids=set();expected_order=[(i,s) for i in range(7) for s in (['sharpest','rust'] if i%2==0 else ['rust','sharpest'])]
        for r,(i,s) in zip(builds,expected_order):
            require((r['Index'],r['Side'])==(i,s) and r['PID'] not in pids|build_pids and r['WallNs']>0,'Build sample identity');build_pids.add(r['PID'])
            require(r['DLLSHA256']==sha(raw(root,f'build-cost/{i}/{s}.dll')),'Build actual artifact')
        build_summary={s:dict(MedianWallMs=statistics.median(v),MinWallMs=min(v),MaxWallMs=max(v)) for s in ['sharpest','rust'] for v in [[r['WallNs']/1e6 for r in builds if r['Side']==s]]}
        collected=read(root,'collected.json');require((collected['TimingProcesses'],collected['MemoryProcesses'],collected['BuildProcesses'])==(21,28,14),'Collection completion')
        result.update(Comparisons=comparisons,TimingProcesses=21,TimingSamples=14112,TimedOutputs=timed,MemoryProcesses=28,UniqueRuntimePIDs=len(pids),BuildProcesses=14,
            BackgroundStable=stable,QuantizedZeroThreadCpuSamples=zero,Memory=memory_summary,Build=build_summary,
            ExploratoryMainPass=stable and comparisons['rust']['Aggregates']['main24']['Upper']<=1.10)
    if sealed:
        manifest=read(root,'archive.json');files={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file() and p.relative_to(root).as_posix()!='archive.json'}
        # Nested historical manifest files are named parent/historical-archive.json and remain covered.
        require(manifest['Frozen'] is True and set(manifest['Files'])==files,'Sealed file set')
        for name,value in manifest['Files'].items():require(sha((root/name).read_bytes())==value,'Sealed bytes: '+name)
    return result

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path)
    for flag in ['gate','measured','sealed','rerun','worktree']:p.add_argument('--'+flag,action='store_true')
    p.add_argument('--output',type=Path);a=p.parse_args();result=verify(a.directory,a.gate,a.measured,a.sealed,a.rerun,a.worktree)
    data=json.dumps(result,ensure_ascii=False,indent=2)+'\n'
    if a.output:a.output.write_text(data,encoding='utf-8');print('Verified; wrote '+str(a.output))
    else:print(data)
