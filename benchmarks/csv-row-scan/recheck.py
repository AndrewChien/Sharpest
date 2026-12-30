"""Fresh original CSV oracle, actual before/after/Rust libraries and paired native replay.

Requires caller-supplied before/after CLI paths; never reads historical result directories.
"""
from pathlib import Path
from collections import Counter
import argparse,datetime,gzip,hashlib,importlib.util,json,math,shutil,statistics,struct,subprocess,sys,time
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[2]
def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
API=load('csv_scan_api',ROOT/'eng/analyze-csv-scan.py')
PE=load('csv_native_pe',ROOT/'benchmarks/csv-entity-mapping/native-timing/measure.py')
def require(ok,message):
    if not ok:raise ValueError(message)
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def save(p,value):
    require(not p.exists(),'Refuse overwrite '+str(p));p.parent.mkdir(parents=True,exist_ok=True)
    p.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
def command(directory,args,name):
    p=directory/name;p.parent.mkdir(parents=True,exist_ok=True)
    start=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
    with p.open('xb') as log:process=subprocess.Popen(list(map(str,args)),cwd=ROOT,stdout=log,stderr=subprocess.STDOUT);code=process.wait()
    row=dict(command=list(map(str,args)),pid=process.pid,exit_code=code,started_utc=start,
        completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick,log=name)
    records=read(directory/'commands.json') if (directory/'commands.json').exists() else []
    records.append(row);(directory/'commands.json').write_text(json.dumps(records,indent=2)+'\n',encoding='utf-8')
    require(code==0,'Failed command retained '+name);print(name,'completed',flush=True);return row

def matrices(directory,expected_datasets=None):
    original=read(directory/'original.json');datasets=read(directory/'datasets.json')
    expected_datasets=API.API['datasets']()+API.API['datasets'](memory=True) if expected_datasets is None else expected_datasets
    require(datasets==expected_datasets,'Declared original datasets')
    require(len(original)==174 and len({r['Name'] for r in original})==174,'Original coverage')
    for actual,expected in zip(original[:15],datasets):require(all(actual[k]==v for k,v in expected.items()),'Original input binding')
    cases=[];correct=[]
    for c in original:
        require(API.API['expected'](c['Rows'])==c['Expected'],'Independent original field fold')
        for mode in [0,1]:
            row=dict(Name=c['Name']+('-borrow' if mode==0 else '-owned'),Input=c['Input'],Arguments=API.API['configured'](c,mode),
                Expected=c['Expected'],Group=c['Group'],Calls=max(1,min(4096,262144//max(1,len(c['Input'])))))
            correct.append(row)
            if c['Group'] in ['main','empty','error']:cases.append(row)
    require(len(cases)==28 and len(correct)==348,'Full case matrix')
    return original,cases,correct

def policy():
    return dict(primary='after/Rust',comparisons=['rust','before'],processes_each=7,samples=12,warmups=10,
        cases=28,family=31,aggregates=['main24','borrow12','owned12'],
        statistic='Within-process median of 12 paired sample log ratios; geometric mean across seven independent processes. Exact 1716 multinomial bootstrap compositions; 28 cases and three aggregates per comparison, each one-sided alpha=0.05/31. No joint confidence claim across comparisons.',
        criteria='after/before every case and aggregate upper<=1.03; after/Rust every case and aggregate upper<=1.10. Retain all failures; claim improvement only for upper<1.',
        task='Unchanged real CsvRowScan: owned input copy, complete parse, each field code unit, borrowed scratch or owned values retained through EOF/Reset, cleanup and output store. Hash consumes every unit but is not collision-free.',
        excludes='Startup, loading, warmup, validation, heap observation and serialization. No process-memory, GC, build-speed or full-language claim.')

def prepare(before,after,directory):
    import ctypes
    directory.mkdir(parents=True,exist_ok=False);save(directory/'datasets.json',API.API['datasets']()+API.API['datasets'](memory=True))
    command(directory,['dotnet','run','--project','benchmarks/csv-row-scan/oracle-host/OracleHost.csproj','-c','Release','-p:RestoreLockedMode=true','--',directory/'datasets.json',directory/'original.json'],'oracle.log')
    original,cases,correct=matrices(directory);save(directory/'cases.json',cases);save(directory/'correctness-cases.json',correct)
    (directory/'inputs.bin').write_bytes(API.encode(cases))
    # The large retained-input case remains in correctness; heap uses the 28 timed shapes.
    save(directory/'plan.json',policy())
    modules=['lib/Sharpest.Text/Utf16String.sp',*['modules/TinyCsvParser/'+n+'.sp' for n in ['CsvMappingError','CsvFieldRange','CsvOptions','CsvTokenizer','CsvBufferReader','CsvRow']],'benchmarks/csv-row-scan/Kernels.sp']
    save(directory/'source-identity.json',dict(sources={n:sha(ROOT/n) for n in modules},compiler={n:sha(p.parent/'Sharpest.Compiler.dll') for n,p in [('before',before),('after',after)]}))
    command(directory,['rustc','benchmarks/csv-scan/host/main.rs','--edition=2024','-C','opt-level=2','-C','panic=abort','-C','target-cpu=x86-64','--emit=link,obj,llvm-ir,asm','-o',directory/'host.exe'],'host.log')
    command(directory,['dotnet','build','benchmarks/csv-scan/heap-host/Host.csproj','-c','Release','-p:RestoreLockedMode=true','-o',directory/'heap-host'],'heap-host.log')
    outputs=[]
    for profile,level in [('dev',0),('release',2)]:
        native=directory/profile;native.mkdir()
        for name,cli in [('before',before),('after',after),('rust',None)]:
            path=native/(name+'.dll')
            if cli:
                args=['dotnet',cli,'build-library',*modules,'--profile',profile,'--export','csv_scan=CsvRowScan.Scan','-o',path]
            else:
                args=['rustc','benchmarks/csv-row-scan/main.rs','--edition=2024','--crate-type=cdylib','--crate-name=rust','-C',f'opt-level={level}','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64',f'--emit=link={path},llvm-ir={path.with_suffix(".ll")},asm={path.with_suffix(".s")}']
            command(directory,args,f'{profile}/{name}.log')
            dll=ctypes.CDLL(str(path));fn=dll.csv_scan;fn.restype=ctypes.c_int;fn.argtypes=[ctypes.c_void_p]+[ctypes.c_int]*10
            for i,c in enumerate(correct):
                units=(ctypes.c_uint16*len(c['Input']))(*c['Input']);actual=fn(units,len(units),*c['Arguments'])
                require(actual==c['Expected'],'Actual complete-call output')
                outputs.append(dict(profile=profile,implementation=name,case=i,actual=actual))
            command(directory,['dotnet',directory/'heap-host/Host.dll',path,directory/'inputs.bin'],f'heap/{profile}-{name}.json')
    save(directory/'outputs.json',outputs)
    save(directory/'prepared.json',dict(source_sha256=sha(directory/'source-identity.json'),plan_sha256=sha(directory/'plan.json'),
        artifacts={p.relative_to(directory).as_posix():sha(p) for p in [directory/'host.exe',directory/'inputs.bin',*[directory/p/(n+'.dll') for p in ['dev','release'] for n in ['before','after','rust']]]}))

def measure(directory):
    require(read(directory/'plan.json')==policy(),'Fixed native policy');prepared=read(directory/'prepared.json')
    for n,d in prepared['artifacts'].items():require(sha(directory/n)==d,'Actual prepared artifact '+n)
    launches=[]
    for index in range(7):
        for comparison in (['rust','before'] if index%2==0 else ['before','rust']):
            output=directory/'timing'/comparison/f'{index}.bin';output.parent.mkdir(parents=True,exist_ok=True)
            row=command(directory,[directory/'host.exe','time',directory/'release/after.dll',directory/'release'/(comparison+'.dll'),directory/'inputs.bin',index,output],f'timing/{comparison}/{index}.log')
            launches.append(dict(index=index,comparison=comparison,**row))
            with output.open('rb') as source,gzip.open(output.with_suffix('.bin.gz'),'wb',compresslevel=6) as target:shutil.copyfileobj(source,target)
            output.unlink()
    save(directory/'launches.json',dict(recorded_directory=str(directory),plan_sha256=sha(directory/'plan.json'),launches=launches))

def verify_prepared(directory,expected_datasets=None):
    require(read(directory/'plan.json')==policy(),'Fixed native policy');original,cases,correct=matrices(directory,expected_datasets)
    require(read(directory/'cases.json')==cases and read(directory/'correctness-cases.json')==correct and (directory/'inputs.bin').read_bytes()==API.encode(cases),'Exact original matrices')
    prepared=read(directory/'prepared.json');require(prepared['plan_sha256']==sha(directory/'plan.json') and prepared['source_sha256']==sha(directory/'source-identity.json'),'Prepared policy/source')
    for n,d in prepared['artifacts'].items():require(sha(directory/n)==d,'Prepared image '+n)
    outputs=read(directory/'outputs.json');expected=[dict(profile=p,implementation=n,case=i,actual=c['Expected']) for p in ['dev','release'] for n in ['before','after','rust'] for i,c in enumerate(correct)]
    require(outputs==expected,'All actual native complete-call results')
    original_by_name={c['Name']:c for c in original};heap=[]
    for profile in ['dev','release']:
        for name in ['before','after','rust']:
            report=read(directory/f'heap/{profile}-{name}.json')
            require(report['Runtime']=='10.0.10' and report['SHA256'].lower()==sha(directory/profile/(name+'.dll')) and len(report['Rows'])==28,'Actual heap image/runtime/count')
            for index,(row,c) in enumerate(zip(report['Rows'],cases)):
                require(row['Case']==index and row['InputLength']==len(c['Input']) and row['Arguments']==c['Arguments'] and row['Expected']==c['Expected'],'Heap input binding')
                control=row['Calibration'];require(control['Allocations']==control['Frees']==1 and control['AllocationHistogram']=={'17/0':1} and control['RemainingBlocks']==0,'Positive heap calibration')
                model=API.heap_model(c,original_by_name[c['Name'].rsplit('-',1)[0]]['Rows'],'rust' if name=='rust' else 'sharpest');sizes=Counter()
                for k,v in row['Heap']['AllocationHistogram'].items():
                    size,flags=map(int,k.split('/'));require(flags in [0,8],'Actual heap flags');sizes[str(size)]+=v
                require(dict(sizes)==model.pop('SizeHistogram') and all(row['Heap'][k]==v for k,v in model.items()) and row['Heap']['Output']==c['Expected'],'Actual resource model')
                heap.append(dict(profile=profile,implementation=name,case=index,**row['Heap']))
    return outputs,heap,cases

def verify(directory,expected_datasets=None):
    outputs,heap,cases=verify_prepared(directory,expected_datasets)
    launch=read(directory/'launches.json');require(launch['plan_sha256']==sha(directory/'plan.json'),'Launch policy');recorded=Path(launch['recorded_directory'])
    expected_order=[(i,n) for i in range(7) for n in (['rust','before'] if i%2==0 else ['before','rust'])]
    require(len(launch['launches'])==14,'Native process count');pids=set();families={};process_logs={n:[] for n in ['rust','before']};timed=0;durations=[];prior=None
    host_ranges=API.ranges((directory/'host.exe').read_bytes());images={n:API.export_summary((directory/'release'/(n+'.dll')).read_bytes()) for n in ['before','after','rust']}
    calibration=API.API['mix'](-2128831035,-2128831035)
    for row,(index,comparison) in zip(launch['launches'],expected_order):
        command_args=[str(recorded/'host.exe'),'time',str(recorded/'release/after.dll'),str(recorded/'release'/(comparison+'.dll')),str(recorded/'inputs.bin'),str(index),str(recorded/f'timing/{comparison}/{index}.bin')]
        require(row['index']==index and row['comparison']==comparison and row['command']==command_args and row['exit_code']==0,'Actual native invocation')
        start,end=(datetime.datetime.fromisoformat(row[k]) for k in ['started_utc','completed_utc'])
        require(start<end and (prior is None or prior<=start),'Sequential actual processes');prior=end
        with gzip.open(directory/f'timing/{comparison}/{index}.bin.gz','rb') as stream:
            require(stream.read(8)==b'SPCSV001','Native record magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata size');meta=json.loads(stream.read(size))
            require((meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'])==(index,[0,1] if index%2==0 else [1,0],10,12),'Worker sampling policy')
            require(meta['PID']==row['pid'] and meta['PID'] not in pids and meta['ClrModuleHandles']==[0,0,0] and meta['Calibrations']==[calibration]*2,'Actual process/native calibration');pids.add(meta['PID'])
            created=meta['ProcessCreationFileTime']/10000000-11644473600
            require(start.timestamp()-.2<=created<=end.timestamp() and meta['Frequency']>0,'Process creation/clock')
            require(meta['Host']==str(recorded/'host.exe') and API.native_address(meta['HostBase'],meta['LoopEntry'],host_ranges),'Actual host loop')
            require([m['Name'] for m in meta['Modules']]==['Sharpest','Rust'] and len({m['Base'] for m in meta['Modules']})==2,'Two actual module slots')
            for name,module in zip(['after',comparison],meta['Modules']):
                require(module['Path']==str(recorded/'release'/(name+'.dll')) and module['Export']-module['Base']==images[name]['RVA'],'Actual module/export binding')
            last=meta['StartQpc'];samples={}
            for c,s,side in API.sequence(index):
                ci,si,ki,count,begin,finish,tc,pc,first_cpu,last_cpu=API.ROW.unpack(stream.read(API.ROW.size))
                require((ci,si,ki,count)==(c,s,side,cases[c]['Calls']) and last<=begin<finish and tc>=0 and pc>=0 and first_cpu<4096 and last_cpu<4096,'Sample sequence/count/clocks')
                require(stream.read(4*count)==struct.pack('<i',cases[c]['Expected'])*count,'Every full timed result');last=finish;timed+=count
                samples[c,s,side]=finish-begin;durations.append((finish-begin)/meta['Frequency']*1000)
            require(stream.read(8)==b'SPCSEND1','Native record footer');count,endqpc=struct.unpack('<Iq',stream.read(12))
            require(count==672 and endqpc>=last and not stream.read(1),'Complete native records')
            process_logs[comparison].append([statistics.median(math.log(samples[c,s,0]/samples[c,s,1]) for s in range(12)) for c in range(28)])
    failures=[]
    for comparison,logs in process_logs.items():
        rows=[dict(name=c['Name'],**API.bounds([p[i] for p in logs])) for i,c in enumerate(cases)]
        aggregates={name:API.bounds([statistics.mean(p[i] for i in ids) for p in logs]) for name,ids in [('main24',range(24)),('borrow12',range(0,24,2)),('owned12',range(1,24,2))]}
        families['after/'+comparison]=dict(cases=rows,aggregates=aggregates)
        limit=1.10 if comparison=='rust' else 1.03
        for row in rows+[dict(name=n,**r) for n,r in aggregates.items()]:
            if row['Upper']>limit:failures.append(dict(comparison='after/'+comparison,name=row['name'],limit=limit,actual=row['Upper']))
    return dict(native_results=len(outputs),heap_records=len(heap),timed_outputs=timed,process_ids=sorted(pids),families=families,acceptance_failures=failures,
        batch_ms=dict(min=min(durations),median=statistics.median(durations),max=max(durations)),policy=policy(),heap=heap)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','measure','verify','verify-prepared']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args()
    if args.mode=='prepare':
        require(len(args.paths)==3,'prepare <before-cli.dll> <after-cli.dll> <new-directory>');prepare(*(p.resolve() for p in args.paths))
    elif args.mode=='verify-prepared':
        require(len(args.paths)==1,'verify-prepared <directory>');outputs,heap,cases=verify_prepared(args.paths[0].resolve())
        print(json.dumps(dict(native_results=len(outputs),heap_records=len(heap),cases=len(cases),timed=False),indent=2))
    else:
        require(len(args.paths)==1,'measure/verify <directory>');result=(measure if args.mode=='measure' else verify)(args.paths[0].resolve())
        if args.mode=='verify':print(json.dumps(result,ensure_ascii=False,indent=2))
