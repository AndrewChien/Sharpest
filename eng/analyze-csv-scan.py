"""Read-only CSV cost replay: original fields, full outputs, heap, native timing and memory."""
import argparse,gzip,hashlib,json,math,runpy,statistics,struct,sys
from collections import Counter
from functools import cache
from pathlib import Path
import xml.etree.ElementTree as ET
sys.dont_write_bytecode=True
API=runpy.run_path(str(Path(__file__).with_name('csv-scan-corpus.py')))
PARENT_SHA='CB3CC9F30C99E9B29CADB60ACC8F30AAEAA726F7B22D50301A9EB61F563EC754'
ROW=struct.Struct('<iiiiqqqqII')
def require(ok,message):
    if not ok:raise ValueError(message)
def digest(data):return hashlib.sha256(data).hexdigest().upper()
def raw(root,name):
    path=root/name
    return path.read_bytes() if path.exists() else gzip.decompress(path.with_suffix(path.suffix+'.gz').read_bytes())
def read(root,name):return json.loads(raw(root,name).decode('utf-8-sig'))
def ranges(data):
    h=struct.unpack_from('<I',data,60)[0];require(data[h:h+4]==b'PE\0\0','Not PE')
    size=struct.unpack_from('<H',data,h+20)[0];require(struct.unpack_from('<H',data,h+24)[0]==0x20b,'Not PE32+')
    result=[]
    for i in range(struct.unpack_from('<H',data,h+6)[0]):
        a=h+24+size+40*i;length,rva,_,_=struct.unpack_from('<IIII',data,a+8)
        if struct.unpack_from('<I',data,a+36)[0]&0x20000000:result.append((rva,rva+length))
    return result
def export_summary(data):
    header=struct.unpack_from('<I',data,60)[0];optional=header+24
    count=struct.unpack_from('<H',data,header+6)[0];start=optional+struct.unpack_from('<H',data,header+20)[0];sections=[]
    for i in range(count):
        at=start+40*i;size,rva,rawsize,offset=struct.unpack_from('<IIII',data,at+8);sections.append((rva,size,offset,rawsize))
    def position(rva):
        for base,size,offset,rawsize in sections:
            if base<=rva<base+rawsize:return offset+rva-base
        raise ValueError('Invalid export RVA')
    exports_rva=struct.unpack_from('<I',data,optional+112)[0];at=position(exports_rva)
    functions,names=struct.unpack_from('<II',data,at+20);ft,nt,ot=struct.unpack_from('<III',data,at+28);exports={}
    for i in range(names):
        nr=struct.unpack_from('<I',data,position(nt+4*i))[0];a=position(nr);name=data[a:data.index(0,a)].decode('ascii')
        ordinal=struct.unpack_from('<H',data,position(ot+2*i))[0];require(ordinal<functions,'Invalid export ordinal')
        exports[name]=struct.unpack_from('<I',data,position(ft+4*ordinal))[0]
    require(set(exports)=={'csv_scan'},'CSV export set differs')
    table,size=struct.unpack_from('<II',data,optional+112+24);function_ranges={}
    for offset in range(0,size,12):
        begin,end,_=struct.unpack_from('<III',data,position(table+offset));require(end>begin,'Invalid unwind range');function_ranges[begin]=end
    begin=exports['csv_scan'];require(begin in function_ranges,'Export unwind range missing');end=function_ranges[begin]
    return dict(RVA=begin,UnwindBytes=end-begin,FunctionSHA256=digest(data[position(begin):position(begin)+end-begin]))
def native_address(base,address,sections):return any(base+a<=address<base+b for a,b in sections)
def encode(cases):
    data=bytearray(struct.pack('<i',len(cases)))
    for c in cases:
        data+=struct.pack('<i',len(c['Input']))+struct.pack('<'+'H'*len(c['Input']),*c['Input'])
        data+=struct.pack('<11i',*c['Arguments'],c['Calls'],c['Expected'])
    return data
def sequence(index):
    state=0x5EED9145+index
    def shuffled(n):
        nonlocal state
        values=list(range(n))
        for i in range(n-1,0,-1):
            state=(state*1664525+1013904223)&0xffffffff;j=state%(i+1);values[i],values[j]=values[j],values[i]
        return values
    return [(c,s,k) for s in range(12) for c in shuffled(28) for k in shuffled(2)]
@cache
def weights():
    def parts(n,w):
        if w==1:yield(n,)
        else:
            for first in range(n+1):
                for tail in parts(n-first,w-1):yield(first,)+tail
    result=[(p,math.factorial(7)//math.prod(math.factorial(n) for n in p)) for p in parts(7,7)]
    require(len(result)==1716 and sum(w for _,w in result)==7**7,'Bootstrap enumeration differs');return result
def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(x) for x in logs),'Invalid process logs')
    values=sorted((math.exp(sum(a*b for a,b in zip(p,logs))/7),w) for p,w in weights())
    def quantile(rank):
        total=0
        for value,w in values:
            total+=w
            if total>rank:return value
        raise ValueError('Invalid rank')
    return dict(Ratio=math.exp(statistics.mean(logs)),Lower=quantile(math.floor(.05/31*7**7)),Upper=quantile(math.ceil((1-.05/31)*7**7)-1))

def heap_model(c,original,implementation):
    n=len(c['Input']);mode,_,_,_,_,_,capacity,scratch,saved=c['Arguments'];hist=Counter();live=peak=blocks=peakblocks=0;allocations=0
    def alloc(size):
        nonlocal live,peak,blocks,peakblocks,allocations
        if not size:return
        live+=size;blocks+=1;allocations+=1;peak=max(peak,live);peakblocks=max(peakblocks,blocks);hist[size]+=1
    def free(size):
        nonlocal live,blocks
        if size:live-=size;blocks-=1
    alloc(n*2);alloc(capacity*12)
    if mode==0:alloc(scratch*2)
    else:alloc(saved*16)
    lengths=[]
    for row in original:
        # Every valid timing input fits after ordinary doubling; no errors during
        # intermediate attempts. Error-prefix sample has one field and no growth.
        while capacity<row[4]:
            new=1 if capacity==0 else capacity*2;alloc(new*12);free(capacity*12);capacity=new
        error_bytes=0
        if row[0]==2:
            require(c['Name'].startswith('malformed-prefix-'),'Undeclared error allocation model')
            # The fixed input has x after the closing quote at position 10.
            # Sharpest interpolates exact UTF-8 length; Rust format! initially
            # reserves twice the total literal bytes for this format string.
            template="Unexpected character '{}' after closing quote at position {}."
            error_bytes=len(template.format('x',10).encode()) if implementation=='sharpest' else 2*len(template.replace('{}','').encode())
            alloc(error_bytes)
        for field in API['fields'](row):
            if mode==1:alloc(len(field)*2);lengths.append(len(field)*2)
        free(error_bytes)
    free(n*2)
    if mode==0:free(scratch*2)
    else:
        for size in lengths:free(size)
        free(saved*16)
    free(capacity*12);require(live==blocks==0,'Heap model leaked')
    return dict(Allocations=allocations,Frees=allocations,Reallocations=0,TotalRequestedBytes=sum(n*c for n,c in hist.items()),
        TotalResizeRequestedBytes=0,PeakLiveRequestedBytes=peak,PeakLiveBlocks=peakblocks,
        RemainingBlocks=0,RemainingRequestedBytes=0,SizeHistogram={str(n):count for n,count in sorted(hist.items())})

def verify(root,worktree=False,rerun_native=False):
    scope=read(root,'scope.json')
    require(scope==dict(Round=145,ParentCommit='1b260dd21451c9ace14d6aac7e99086e4722b4ab',PrimaryBaseline='Rust',CompilerChanged=False,
        FreshFullCompilerRegression=False,TimingCollected=True,NativeHeapCollected=True,ProcessMemoryCollected=True,
        BuildCostCollected=False,GCComparisonCollected=False,CompleteSecondModule=False),'Scope differs')
    require(digest(raw(root,'parent-archive.json'))==PARENT_SHA,'Parent archive differs');parent=read(root,'parent-archive.json')
    require(digest(raw(root,'parent-full.trx.gz'))==parent['Files']['verification/full.trx.gz'],'Parent gate differs')
    counts=ET.fromstring(gzip.decompress(raw(root,'parent-full.trx.gz'))).find('.//{*}Counters').attrib
    require([int(counts[k]) for k in ['total','passed','failed','notExecuted']]==[9651,9651,0,0],'Incomplete inherited gate')
    inherited=read(root,'verification/parent-replay.json');require(inherited['Verified'] and inherited['NativeRerun'] and inherited['NativeExamples']==39,'Parent replay incomplete')
    before=read(root,'verification/inherited-inputs-before.json')
    require(len(before)==708 and before==read(root,'verification/inherited-inputs-after.json'),'Inherited inputs drifted')
    for name in ['sharpest.dll','Sharpest.Compiler.dll','Sharpest.Ownership.dll']:
        require(digest(raw(root,'compiler/'+name))==parent['Files']['assemblies/src/Sharpest.Cli/bin/Release/net10.0/'+name],'Frozen compiler differs')
    for name,value in before.items():
        folder='assemblies' if '/bin/' in name else 'sources'
        require(parent['Files'][folder+'/'+name]==value,'Inherited fingerprint differs')
        if folder=='sources':require(digest(raw(root,'sources/'+name))==value,'Inherited source differs: '+name)
        if worktree:require(digest(Path(name).read_bytes())==value,'Worktree source differs: '+name)
    for name,value in read(root,'verification/measurement-inputs.json').items():
        require(digest(raw(root,'sources/'+name))==value,'Measurement source differs: '+name)
        if worktree:require(digest(Path(name).read_bytes())==value,'Worktree measurement differs: '+name)
    original=read(root,'original.json');require(len(original)==174 and len({c['Name'] for c in original})==174,'Original coverage differs')
    require(read(root,'datasets.json')==API['datasets']()+API['datasets'](memory=True),'Declared datasets differ')
    expected_inputs=read(root,'datasets.json')
    for actual,expected in zip(original[:15],expected_inputs):
        require({k:actual[k] for k in expected}==expected,'Original input binding differs')
    require(digest(raw(root,'parent-original-rows.json'))==parent['Files']['original-rows.json'],'Fixed parent CSV oracle differs')
    for c,p in zip(original[15:],read(root,'parent-original-rows.json')):
        require(c['Name']=='original-'+p['Name'] and c['Rows']==p['Rows'] and
            all(c[k]==p[k] for k in ['Input','Delimiter','Quote','Escape','Skip','Comment','Capacity']),'Pinned original case differs')
    cases=[];memory=[];correct=[]
    for c in original:
        expected=API['expected'](c['Rows']);require(expected==c['Expected'],'Original checksum differs')
        for mode in [0,1]:
            row=dict(Name=c['Name']+('-borrow' if mode==0 else '-owned'),Input=c['Input'],Arguments=API['configured'](c,mode),
                Expected=expected,Group=c['Group'],Calls=max(1,min(4096,262144//max(1,len(c['Input'])))))
            correct.append(row)
            if c['Group'] in ['main','empty','error']:cases.append(row)
            if c['Group']=='memory' and mode==1:memory.append(row)
    require(cases==read(root,'cases.json') and correct==read(root,'correctness-cases.json') and memory==read(root,'memory-cases.json'),'Case configurations differ')
    require((len(cases),len(correct),len(memory))==(28,348,1),'Task counts differ')
    require(raw(root,'inputs.bin')==encode(cases) and raw(root,'memory-input.bin')==encode(memory) and raw(root,'heap-inputs.bin')==encode(cases+memory),'Binary inputs differ')
    ready=read(root,'ready.json');require(ready['PlanSHA256']==digest(raw(root,'plan.json')) and ready['InputsSHA256']==digest(raw(root,'inputs.bin')) and
        ready['MemoryInputSHA256']==digest(raw(root,'memory-input.bin')) and ready['HostSHA256']==digest(raw(root,'host/host.exe')),'Ready input/images differ')
    plan=read(root,'plan.json')
    require((plan['PrimaryBaseline'],plan['Processes'],plan['Samples'],plan['Warmups'],plan['Cases'],plan['FamilySize'],plan['MainIndices'])==('Rust',7,12,10,28,31,list(range(24))),'Timing plan differs')
    require(plan['FullAcceptance'] is False and plan['GCComparison'] is False and plan['BuildCostMeasured'] is False,'Unsupported acceptance claim')
    require(plan['Aggregates']==['main24','borrow12','owned12'] and plan['ExploratoryOverallUpperLimit']==1.10 and plan['ExplainIndividualPointRatioAbove']==1.25,'Main criteria differ')
    require(plan['Memory']['ProcessesEach']==7 and plan['Memory']['Implementations']==['empty','sharpest','rust'] and
        plan['Memory']['WarmupCalls']==1 and plan['Memory']['WorkCalls']==5,'Memory workload differs')
    require(plan['Memory']['Stages']==['BeforeRead','AfterRead','AfterLoad','AfterCalibration','AfterWarmup','AfterWork','AfterUnload'],'Memory stages differ')
    commands=read(root,'commands.json');require(all(c['ExitCode']==0 and (root/c['Log']).is_file() for c in commands),'Command failed or log absent')
    for profile in ['dev','release']:
        outputs=read(root,f'native/{profile}/outputs.json')
        require(len(outputs)==696,'Native outputs missing');seen=set()
        for row in outputs:
            key=(row['Case'],row['Implementation']);require(key not in seen and key[1] in ['sharpest','rust'] and 0<=key[0]<348,'Duplicate/extra native result');seen.add(key)
            require(row['Actual']==row['Expected']==correct[key[0]]['Expected'],'Native correctness differs')
        if rerun_native:
            import ctypes
            for impl in ['sharpest','rust']:
                dll=ctypes.CDLL(str((root/f'native/{profile}/{impl}.dll').resolve()));fn=dll.csv_scan;fn.restype=ctypes.c_int;fn.argtypes=[ctypes.c_void_p]+[ctypes.c_int]*10
                for c in correct:
                    units=(ctypes.c_uint16*len(c['Input']))(*c['Input']);require(fn(units,len(units),*c['Arguments'])==c['Expected'],'Archived native output differs')
    heap_summary={}
    originals={c['Name']:c for c in original}
    for profile in ['dev','release']:
        heap_summary[profile]={}
        for impl in ['sharpest','rust']:
            trace=read(root,f'heap/{profile}-{impl}.json');require(trace['SHA256']==digest(raw(root,f'native/{profile}/{impl}.dll')) and trace['Runtime']=='10.0.10','Heap image/runtime differs')
            require(len(trace['Rows'])==29,'Heap coverage differs');records=[]
            for index,(row,c) in enumerate(zip(trace['Rows'],cases+memory)):
                require(row['Case']==index and row['Arguments']==c['Arguments'] and row['InputLength']==len(c['Input']) and row['Expected']==c['Expected'],'Heap arguments differ')
                control=row['Calibration'];require(control['AllocationHistogram']=={'17/0':1} and control['Allocations']==control['Frees']==1 and control['RemainingBlocks']==0,'IAT control differs')
                model=heap_model(c,originals[c['Name'].rsplit('-',1)[0]]['Rows'],impl);observed=row['Heap'];sizes=Counter()
                for key,value in observed['AllocationHistogram'].items():
                    size,flags=map(int,key.split('/'));require(flags in [0,8],'Unknown allocation flags');sizes[str(size)]+=value
                require(dict(sizes)==model.pop('SizeHistogram'),'Actual allocation sizes differ')
                require(all(observed[k]==v for k,v in model.items()) and observed['Output']==c['Expected'],'Actual heap differs from field/storage model')
                require(observed['PeakLiveHeapBytes']>=observed['PeakLiveRequestedBytes'],'Heap extent below request')
                records.append(dict(Name=c['Name'],**observed))
            heap_summary[profile][impl]=records
    before_tools=read(root,'tools/before.json');after_tools=read(root,'tools/after.json')
    background_stable=before_tools==after_tools and all(p['NodeFlag'] for p in before_tools)
    calibration=API['mix'](-2128831035,-2128831035);host_ranges=ranges(raw(root,'host/host.exe'))
    image_ranges={n:ranges(raw(root,f'native/release/{n}.dll')) for n in ['sharpest','rust']}
    code={profile:{impl:export_summary(raw(root,f'native/{profile}/{impl}.dll')) for impl in ['sharpest','rust']} for profile in ['dev','release']}
    for name in image_ranges:require(ready['NativeSHA256'][name]==digest(raw(root,f'native/release/{name}.dll')),'Timed DLL differs')
    pids=set();process_logs=[];timed=0;durations={c['Name']:{'sharpest':[],'rust':[]} for c in cases};cpu_zero=0
    for index in range(7):
        data=gzip.decompress(raw(root,f'timing/{index}.bin.gz'));require(data[:8]==b'SPCSV001','Timing header differs')
        n=struct.unpack_from('<I',data,8)[0];meta=json.loads(data[12:12+n]);at=12+n
        require(meta['ProcessIndex']==index and meta['LoadOrder']==([0,1] if index%2==0 else [1,0]) and meta['Warmups']==10 and meta['Samples']==12,'Timing process/order differs')
        require(meta['PID'] not in pids and meta['ClrModuleHandles']==[0,0,0] and meta['Calibrations']==[calibration]*2,'PID/CLR/calibration differs');pids.add(meta['PID'])
        require(native_address(meta['HostBase'],meta['LoopEntry'],host_ranges),'Timing loop outside actual host')
        require([m['Name'] for m in meta['Modules']]==['Sharpest','Rust'],'Timed modules differ')
        for impl,m in zip(['sharpest','rust'],meta['Modules']):
            require(native_address(m['Base'],m['Export'],image_ranges[impl]),'Export outside actual DLL')
            require(m['Export']-m['Base']==code['release'][impl]['RVA'],'Timed export RVA differs')
            require(Path(m['Path']).name==impl+'.dll','Timed module path differs')
        samples={};last=meta['StartQpc']
        for c,s,side in sequence(index):
            ci,si,ki,count,start,end,tc,pc,cs,ce=ROW.unpack_from(data,at);at+=ROW.size
            require((ci,si,ki,count)==(c,s,side,cases[c]['Calls']),'Sample order/count differs')
            require(last<=start<end and tc>=0 and pc>=0 and meta['Frequency']>0,'Invalid clocks/CPU');last=end;cpu_zero+=tc==0
            values=struct.unpack_from('<'+'i'*count,data,at);at+=4*count
            require(all(v==cases[c]['Expected'] for v in values),'Timed output differs');timed+=count
            ticks=end-start;samples[(c,s,side)]=ticks
            durations[cases[c]['Name']][['sharpest','rust'][side]].append(ticks/meta['Frequency']/count*1e9)
        require(data[at:at+8]==b'SPCSEND1' and struct.unpack_from('<I',data,at+8)[0]==672 and len(data)==at+20 and struct.unpack_from('<q',data,at+12)[0]>=last,'Timing trailer differs')
        process_logs.append([statistics.median(math.log(samples[c,s,0]/samples[c,s,1]) for s in range(12)) for c in range(28)])
    timing_rows=[]
    for c,case in enumerate(cases):
        stat=bounds([logs[c] for logs in process_logs]);stat.update(Name=case['Name'],Group=case['Group'],
            SharpestMedianNs=statistics.median(durations[case['Name']]['sharpest']),RustMedianNs=statistics.median(durations[case['Name']]['rust']))
        timing_rows.append(stat)
    aggregates={name:bounds([statistics.mean(logs[c] for c in ids) for logs in process_logs]) for name,ids in
        [('main24',list(range(24))),('borrow12',list(range(0,24,2))),('owned12',list(range(1,24,2)))]}
    memory_rows={n:[] for n in ['empty','sharpest','rust']}
    for index in range(7):
        for impl in memory_rows:
            row=read(root,f'memory/{index}-{impl}.json')
            require(row['ProcessIndex']==index and row['PID'] not in pids and row['InputUnchanged'] is True and row['ClrModuleHandles']==[0,0,0],'Memory process/input differs');pids.add(row['PID'])
            require(native_address(row['HostBase'],row['LoopEntry'],host_ranges),'Memory loop outside host')
            require(row['InputBytes']==len(raw(root,'memory-input.bin')),'Memory input size differs')
            if impl=='empty':require(row['Binary']=='-' and row['ModuleBase']==row['Export']==0 and row['Values'] is None and row['WarmupValues'] is None and row['Calibration'] is None,'Empty-host work differs')
            else:
                require(row['Calibration']==calibration and row['Values']==[memory[0]['Expected']]*5 and row['WarmupValues']==[memory[0]['Expected']],'Memory outputs differ')
                require(Path(row['Binary']).name==impl+'.dll' and native_address(row['ModuleBase'],row['Export'],image_ranges[impl]),'Memory module differs')
                require(row['Export']-row['ModuleBase']==code['release'][impl]['RVA'],'Memory export RVA differs')
            require([s['Stage'] for s in row['Snapshots']]==plan['Memory']['Stages'],'Memory stage coverage differs')
            last=row['StartQpc'];highw=highp=0
            for s in row['Snapshots']:
                require(last<=s['Qpc']<=row['EndQpc'] and s['WorkingSet']>0 and s['PrivateBytes']>0 and s['PeakWorkingSet']>=max(highw,s['WorkingSet']) and s['PeakPrivateCommit']>=max(highp,s['PrivateBytes']),'Invalid memory clock/highwater')
                last=s['Qpc'];highw=s['PeakWorkingSet'];highp=s['PeakPrivateCommit']
            memory_rows[impl].append(row)
    memory_summary={impl:{stage:{field:dict(Median=statistics.median(v),Min=min(v),Max=max(v)) for field in ['WorkingSet','PeakWorkingSet','PrivateBytes','PeakPrivateCommit']
        for v in [[r['Snapshots'][at][field] for r in rows]]} for at,stage in enumerate(plan['Memory']['Stages'])} for impl,rows in memory_rows.items()}
    require(read(root,'collected.json')['NativeCorrectness']==1392,'Collection incomplete')
    return dict(Verified=True,PrimaryBaseline='Rust',InheritedFullTests=9651,FreshFullCompilerRegression=False,CompilerChanged=False,
        OriginalCases=174,NativeCorrectness=1392,HeapRecords=116,TimingProcesses=7,TimingSamples=4704,TimedOutputs=timed,
        MemoryProcesses=21,UniquePIDs=len(pids),BackgroundStable=background_stable,QuantizedZeroThreadCpuSamples=cpu_zero,
        Timing=timing_rows,Aggregates=aggregates,ExploratoryOverallPass=background_stable and aggregates['main24']['Upper']<=1.10,ActualExportCode=code,
        Heap=heap_summary,Memory=memory_summary,NativeRerun=rerun_native,FullAcceptance=False,GCComparison=False,BuildCostsMeasured=False)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('directory',type=Path);parser.add_argument('--worktree',action='store_true');parser.add_argument('--rerun-native',action='store_true')
    parser.add_argument('--output',type=Path);args=parser.parse_args();result=verify(args.directory,args.worktree,args.rerun_native)
    data=json.dumps(result,ensure_ascii=False,indent=2)+'\n'
    if args.output:args.output.write_text(data,encoding='utf-8')
    print(data if not args.output else 'Verified; analysis written to '+str(args.output))
