"""Streaming caller-buffer UTF timing with same-DLL A/A and Rust.

prepare <fresh-study> <new-protocol>; run <protocol> <new-batch>; verify <batch>.
All outputs are distinct within a window and completely checked after timing.
"""
import argparse,datetime,gzip,hashlib,importlib.util,json,math,platform,shutil,statistics,struct,subprocess,sys,time
from functools import cache
from pathlib import Path
sys.dont_write_bytecode=True
SIDES=['a','b','rust'];ORDERS=[[0,1,2],[2,1,0],[1,0,2],[2,0,1],[0,2,1],[1,2,0]]
ROW=struct.Struct('<iiiiqqqqII');RUN=struct.Struct('<iiiiI');LIMIT=64*1024*1024
INPUT_MAGIC=0x00890002
ENVIRONMENT=r'''
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[System.Text.UTF8Encoding]::new($false)
$os=Get-CimInstance Win32_OperatingSystem
$cpu=Get-CimInstance Win32_Processor
$computer=Get-CimInstance Win32_ComputerSystem
$processes=Get-Process | ForEach-Object {
    [ordered]@{Id=$_.Id;Name=$_.ProcessName;CPU=$_.CPU;WorkingSet64=$_.WorkingSet64}
}
[ordered]@{
    utc=[DateTime]::UtcNow.ToString('o')
    computer=$computer.Name
    memoryBytes=$computer.TotalPhysicalMemory
    os=[ordered]@{Caption=$os.Caption;Version=$os.Version;Build=$os.BuildNumber;Boot=$os.LastBootUpTime.ToUniversalTime().ToString('o')}
    cpu=@($cpu | Select-Object Name,Manufacturer,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed,ProcessorId)
    power=@(& powercfg /getactivescheme)
    environment=@(Get-ChildItem Env: | Where-Object Name -Match '^(SHARPEST|DOTNET|COMPlus|RUST|LLVM|CARGO)' | Sort-Object Name | Select-Object Name,Value)
    processes=@($processes)
} | ConvertTo-Json -Depth 6 -Compress
'''
def require(ok,message):
    if not ok:raise ValueError(message)
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def save(path,value):
    with path.open('x',encoding='utf-8') as file:json.dump(value,file,ensure_ascii=False,indent=2);file.write('\n')
def oracle(kind,source):
    try:return source.decode('utf-8' if kind==0 else 'utf-16-le').encode('utf-16-le' if kind==0 else 'utf-8'),-1
    except UnicodeDecodeError as error:return b'',error.start//(1 if kind==0 else 2)
@cache
def cases():
    rows=[]
    def add(name,kind,source,short=False):
        output,error=oracle(kind,source);width=2 if kind==0 else 1;count=len(output)//width
        capacity=count-1 if short else count if error==-1 else 0
        require(capacity>=0,'Nonempty shortage case');stride=(32+capacity*width+3)&~3
        n=len(source)
        if not n or error==0:budget=1048576
        elif error>0:budget=1048576 if error<=32 else 16384
        elif n<128:budget=524288
        elif n<4096:budget=32768
        else:budget=max(128,1048576//n)
        calls=min(budget,LIMIT//(stride+12));require(128<=calls<=1048576,'Fixed bounded call budget')
        success=error==-1 and capacity>=count
        rows.append(dict(name=name,kind=kind,source=source.hex(),output=output.hex(),error=error,capacity=capacity,calls=calls,stride=stride,
            result=int(success),written=count if success else 0,shortage=short))
    for n in [32,4096]:
        for name,pattern in [('ascii','Sharpest\0UTF8'),('bmp','中文界'),('supplementary','😀𝄞'),('mixed','a中😀\0\ufeffe\u0301')]:
            for kind in [0,1]:add(f'{name}-{n}-'+['decode','encode'][kind],kind,(pattern*n).encode('utf-8' if kind==0 else 'utf-16-le'))
    for kind in [0,1]:add('empty-'+['decode','encode'][kind],kind,b'')
    for n in [32,4096]:
        for kind in [0,1]:
            valid=('A'*n).encode('utf-8' if kind==0 else 'utf-16-le');bad=b'\xff' if kind==0 else b'\x00\xd8'
            for name,source in [('early',bad+valid),('late',valid+bad)]:add(f'invalid-{name}-{n}-'+['decode','encode'][kind],kind,source)
    for n in [1,7,15,16,17,31,32,33]:
        for kind in [0,1]:add(f'tiny-{n}-'+['decode','encode'][kind],kind,('A'*n).encode('utf-8' if kind==0 else 'utf-16-le'))
    for n in [32,4096]:
        for name,pattern in [('ascii','Sharpest\0UTF8'),('mixed','a中😀\0\ufeffe\u0301')]:
            for kind in [0,1]:add(f'shortage-{name}-{n}-'+['decode','encode'][kind],kind,(pattern*n).encode('utf-8' if kind==0 else 'utf-16-le'),True)
    require(len(rows)==50 and len({c['name'] for c in rows})==50,'Complete fixed inventory');return rows
def bundle():
    return struct.pack('<ii',INPUT_MAGIC,50)+b''.join(struct.pack('<iiiiii',c['kind'],c['error'],len(bytes.fromhex(c['source']))//(1 if c['kind']==0 else 2),len(bytes.fromhex(c['output']))//(2 if c['kind']==0 else 1),c['capacity'],c['calls'])+bytes.fromhex(c['source'])+bytes.fromhex(c['output']) for c in cases())
def policy():
    return dict(primary='b/rust',revision=2,cases=50,family=55,processes=7,samples=12,warmups=8,seed=0x5EED8902,affinity_mask=4,
        target=dict(target='x86_64-pc-windows-msvc',cpu='x86-64',backend_features='+cx16,+sse,+sse2,+sse3,+sahf',rust_features='+cmpxchg16b,+sse,+sse2,+sse3'),
        budget='Valid nonempty inputs below128bytes use524288calls (four times revision1), still bounded by64MiB pool+states. Other budgets unchanged. No adaptive calibration or resampling.',
        aggregates=['all','success','failure','decode','encode'],minimum_window_ms=1,maximum_output_and_state_bytes=LIMIT,
        statistic='Median of six mirrored paired log ratios per process; geometric mean across seven processes; equal case weights in each aggregate.',
        uncertainty='Exact 1716 multinomial compositions, total weight 7^7; each tail alpha=.05/55 separately per comparison, without joint-tail or cross-comparison coverage.',
        qualification='Identical complete Sharpest DLL bytes in a/b roles; all 50 case and five aggregate b/a intervals inside [1/1.03,1.03]; every timed window>=1ms. One frozen batch, no resampling to pass.',
        criterion='Qualified b/rust all upper<=1.10 is this batch exploratory gate only; every case upper>1.25 disclosed; failed A/A leaves Rust ratios diagnostic. No candidate adoption.',
        storage='Each call writes a distinct initialized slot with 16-byte guards and alignment padding. Same pool addresses across roles within a mirrored pair. Pool plus 12-byte states bounded by64MiB. Eight complete batch warmups per case/side before its first pair.',
        scope='Native indirect C call, strict validation/count/conversion, writes to caller slots, scalar copyout and result store. Allocation/reset, complete post-window output/guard/source validation and serialization excluded. Streaming independent outputs, not repeatedly reusing one destination; no module-heap, RSS, GC, startup, build-time or full-language claim.')

def snapshot(output,name):
    args=['powershell','-NoProfile','-NonInteractive','-Command',ENVIRONMENT]
    command(output,args,name);data=read(output/(name+'.log'))
    require(data['cpu'] and data['power'] and data['processes'],'Actual machine, power and background snapshot')
    return data

def inventory(output):
    return {p.relative_to(output).as_posix():sha(p) for p in sorted(output.rglob('*')) if p.is_file() and p!=output/'manifest.json'}

def check_inventory(output):
    require(read(output/'manifest.json')==inventory(output),'Exact frozen inventory and bytes')

def check_input_names(names):
    expected={'a.dll','b.dll','rust.dll','host.exe','inputs.bin'}
    require(set(names) in [expected,expected|{'host.pdb'}],'Exact timing inputs with optional host symbols')
def sequence(index,checking=False):
    state=(policy()['seed']+index)&0xffffffff
    def shuffled(n):
        nonlocal state
        values=list(range(n))
        for i in range(n-1,0,-1):state=(1664525*state+1013904223)&0xffffffff;j=state%(i+1);values[i],values[j]=values[j],values[i]
        return values
    for pair in range(1 if checking else 6):
        for case in shuffled(50):
            order=shuffled(3)
            for sample,sides in [(0,order)] if checking else [(pair*2,order),(pair*2+1,list(reversed(order)))]:
                for side in sides:yield case,sample,side
@cache
def weights():
    def parts(left,n):
        if n==1:yield(left,);return
        for value in range(left+1):
            for tail in parts(left-value,n-1):yield(value,)+tail
    return [(p,math.factorial(7)//math.prod(math.factorial(n) for n in p)) for p in parts(7,7)]
def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(v) for v in logs),'Seven finite process log ratios')
    values=sorted((math.exp(sum(n*v for n,v in zip(p,logs))/7),weight) for p,weight in weights())
    def quantile(rank):
        total=0
        for value,weight in values:
            total+=weight
            if total>rank:return value
        raise ValueError('Weighted bootstrap rank')
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(.05/55*7**7)),upper=quantile(math.ceil((1-.05/55)*7**7)-1),process_logs=logs)
def image(path):
    # Same PE32+ RVA rules as the existing native timing verifiers; standalone for archive replay.
    data=path.read_bytes();require(data[:2]==b'MZ','Native PE magic');pe=struct.unpack_from('<I',data,0x3c)[0];header=pe+24
    require(data[pe:pe+4]==b'PE\0\0' and struct.unpack_from('<H',data,pe+4)[0]==0x8664 and struct.unpack_from('<H',data,header)[0]==0x20b,'Native x64 PE')
    require(struct.unpack_from('<II',data,header+224)==(0,0),'No CLR header')
    table=header+struct.unpack_from('<H',data,pe+20)[0];sections=[];ranges=[]
    for i in range(struct.unpack_from('<H',data,pe+6)[0]):
        at=table+40*i;size,rva,raw,offset=struct.unpack_from('<IIII',data,at+8);sections.append((size,rva,raw,offset))
        if struct.unpack_from('<I',data,at+36)[0]&0x20000000:ranges.append((rva,rva+size))
    require(ranges,'Executable sections')
    def at(rva,n):
        for _,address,raw,offset in sections:
            if address<=rva and rva+n<=address+raw:return data[offset+rva-address:offset+rva-address+n]
        raise ValueError('RVA outside raw section')
    exports={};rva=struct.unpack_from('<I',data,header+112)[0]
    if rva:
        directory=at(rva,40);count,functions,names,ordinals=struct.unpack_from('<IIII',directory,24)
        for i in range(count):
            address=struct.unpack('<I',at(names+i*4,4))[0];name=bytearray()
            while (char:=at(address+len(name),1))!=b'\0':name+=char
            ordinal=struct.unpack('<H',at(ordinals+i*2,2))[0];exports[name.decode()]=struct.unpack('<I',at(functions+ordinal*4,4))[0]
    return ranges,exports
def command(folder,args,name):
    with (folder/(name+'.log')).open('xb') as log:
        process=subprocess.Popen(list(map(str,args)),stdout=log,stderr=subprocess.STDOUT);code=process.wait()
    save(folder/(name+'.command.json'),dict(command=list(map(str,args)),exit_code=code));require(code==0,'Command failed: '+name)
def invoke(inputs,index,mode,path):
    args=[inputs/'host.exe',*[inputs/(s+'.dll') for s in SIDES],inputs/'inputs.bin',index,mode,path]
    started=datetime.datetime.now(datetime.timezone.utc).isoformat();tick=time.perf_counter()
    with path.with_suffix('.log').open('xb') as log:process=subprocess.Popen(list(map(str,args)),stdout=log,stderr=subprocess.STDOUT);code=process.wait()
    row=dict(index=index,pid=process.pid,command=list(map(str,args)),exit_code=code,started_utc=started,
        completed_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsed_seconds=time.perf_counter()-tick)
    save(path.with_suffix('.launch.json'),row);require(code==0,'Native process failed; preserve batch');return row
def parse_process(path,launch,recorded_inputs,index,checking=False):
    mode='check' if checking else 'time';recorded_output=recorded_inputs.parent/('check.bin' if checking else f'{index}.bin')
    command=[str(recorded_inputs/'host.exe'),*[str(recorded_inputs/(s+'.dll')) for s in SIDES],str(recorded_inputs/'inputs.bin'),str(index),mode,str(recorded_output)]
    require((launch['index'],launch['command'],launch['exit_code'])==(index,command,0),'Actual native invocation')
    begin,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']);require(begin<end and launch['elapsed_seconds']>0,'Actual process interval')
    actual_inputs=path.parent/'inputs';images={s:image(actual_inputs/(s+'.dll')) for s in SIDES};host=image(actual_inputs/'host.exe')[0]
    open_stream=gzip.open if path.suffix=='.gz' else Path.open
    times={};durations=[];total=0;short=[]
    with open_stream(path,'rb') as stream:
        require(stream.read(8)==b'UTFBF208','Native binary magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata length');meta=json.loads(stream.read(size))
        require((meta['Carrier'],meta['Mode'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'])==('Native',mode,index,ORDERS[index%6],0 if checking else 8,1 if checking else 12),'Native process policy')
        require(meta['PID']==launch['pid'] and meta['TID']>0,'Actual process identity')
        created=meta['ProcessCreationFileTime']/10000000-11644473600;require(begin.timestamp()-.2<=created<=end.timestamp(),'Actual process creation')
        require(meta['AffinityMask']==4 and meta['PreviousAffinityMask']&4==4 and meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'Native carrier, affinity and QPC')
        require(meta['Host']==command[0] and meta['HostBase']>0 and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host),'Actual native batch address')
        require(len(meta['Modules'])==3 and len({m['Base'] for m in meta['Modules']})==3,'Three actually loaded modules')
        for side,module in zip(SIDES,meta['Modules']):require(module['Name']==side and module['Base']>0 and module['Path']==str(recorded_inputs/(side+'.dll')) and [p-module['Base'] for p in module['Exports']]==[images[side][1][n] for n in ['decode','encode']],'Actual export addresses')
        last=meta['StartQpc']
        for case,sample,side in sequence(index,checking):
            ci,si,ki,count,start,finish,tc,pc,first_cpu,last_cpu=ROW.unpack(stream.read(ROW.size));c=cases()[case];calls=5 if checking else c['calls']
            require((ci,si,ki,count)==(case,sample,side,calls),'Exact sample order and count')
            require(last<=start<finish and tc>=0 and pc>=0 and first_cpu==last_cpu==2,'Pinned sample clocks');last=finish
            n=struct.unpack('<I',stream.read(4))[0];require(0<n<=count,'RLE run count');runs=[RUN.unpack(stream.read(RUN.size)) for _ in range(n)]
            expected=(c['result'],c['written'],c['error'],0)
            require(sum(r[4] for r in runs)==count and all(r[4]>0 and r[:4]==expected for r in runs) and all(a[:4]!=b[:4] for a,b in zip(runs,runs[1:])),'Every scalar tuple and complete output/guard/source comparison')
            total+=count;seconds=(finish-start)/meta['Frequency'];times[case,sample,side]=seconds;durations.append(seconds*1000)
            if not checking and seconds*1000<1:short.append(dict(process=index,name=c['name'],sample=sample,side=SIDES[side],ms=seconds*1000))
        require(stream.read(8)==b'UTFBFEND','Native footer');rows,finish=struct.unpack('<Iq',stream.read(12))
        require(rows==50*(1 if checking else 12)*3 and finish>=last and not stream.read(1),'Complete actual result inventory')
    return dict(meta=meta,times=times,total=total,durations=durations,short=short)
def prepare(study,output):
    output.mkdir(parents=True,exist_ok=False);source=output/'source';source.mkdir();shutil.copytree(study,output/'prepared')
    for name in ['timing.py','timing-host.rs','test_timing.py','controls.py','study.py','test_study.py']:shutil.copy2(Path(__file__).with_name(name),source/name)
    command(output,[sys.executable,'-B','-X','utf8',output/'prepared/source/study.py','verify',output/'prepared'],'correctness')
    save(output/'versions.json',dict(rust=subprocess.check_output(['rustc','-vV'],text=True),python=sys.version,machine=platform.uname()._asdict()))
    command(output,['rustc',source/'timing-host.rs','--edition=2024','--test','-C','opt-level=3','-C','target-cpu=x86-64','-o',output/'unit-tests.exe'],'unit-build')
    command(output,[output/'unit-tests.exe'],'unit-tests')
    inputs=output/'inputs';inputs.mkdir()
    command(output,['rustc',source/'timing-host.rs','--edition=2024','-C','opt-level=3','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-o',inputs/'host.exe'],'host-build')
    for side,name in [('a','sharpest-o2.dll'),('b','sharpest-o2.dll'),('rust','rust_o2.dll')]:shutil.copy2(output/'prepared'/name,inputs/(side+'.dll'))
    (inputs/'inputs.bin').write_bytes(bundle());check_input_names(p.name for p in inputs.iterdir())
    save(output/'plan.json',dict(policy=policy(),cases=cases(),recorded_directory=str(output),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    launch=invoke(inputs,0,'check',output/'check.bin');parse_process(output/'check.bin',launch,inputs,0,True)
    save(output/'manifest.json',inventory(output))
def verify_protocol(output):
    check_inventory(output)
    require(sha(output/'source/timing.py')==sha(Path(__file__)),'Exact revision2 verifier; older batches use their frozen scripts')
    require(sha(Path(__file__).with_name('timing-host.rs'))==sha(output/'source/timing-host.rs'),'Unchanged frozen native host source')
    require(sha(output/'source/study.py')==sha(output/'prepared/source/study.py'),'Exact independent build verifier')
    spec=importlib.util.spec_from_file_location('caller_buffer_build',output/'source/study.py');build=importlib.util.module_from_spec(spec);spec.loader.exec_module(build)
    contract=build.verify_build(output/'prepared');require(contract==read(output/'prepared/build-contract.json'),'Same-build pre/post IR provenance')
    require(all(contract['policy'][key]==value for key,value in policy()['target'].items()),'Explicit common compilation-unit target')
    plan=read(output/'plan.json');require(plan['policy']==policy() and plan['cases']==cases(),'Fixed policy and complete independent oracle')
    inputs=output/'inputs';require((inputs/'inputs.bin').read_bytes()==bundle(),'All independent complete inputs and expected arrays')
    require((inputs/'a.dll').read_bytes()==(inputs/'b.dll').read_bytes()==(output/'prepared/sharpest-o2.dll').read_bytes(),'Same complete Sharpest DLL bytes in A/A roles')
    require((inputs/'rust.dll').read_bytes()==(output/'prepared/rust_o2.dll').read_bytes(),'Fixed actual Rust DLL')
    require(read(output/'unit-tests.command.json')['exit_code']==0 and '3 passed; 0 failed' in (output/'unit-tests.log').read_text(encoding='utf-8'),'Three actual native host tests')
    checked=parse_process(output/'check.bin',read(output/'check.launch.json'),Path(plan['recorded_directory'])/'inputs',0,True)
    return dict(manifest_sha256=sha(output/'manifest.json'),native_check_calls=checked['total'],native_check_windows=len(checked['times']),correctness=read(output/'correctness.log'))
def run(protocol,output):
    qualified=verify_protocol(protocol)
    output.mkdir(parents=True,exist_ok=False);shutil.copytree(protocol,output/'protocol');shutil.copytree(protocol/'inputs',output/'inputs')
    snapshot(output,'environment-before')
    save(output/'plan.json',dict(policy=policy(),cases=cases(),recorded_directory=str(output),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
        protocol=qualified,input_sha256={p.name:sha(p) for p in (output/'inputs').iterdir()}))
    launches=[]
    for index in range(7):
        path=output/f'{index}.bin';launches.append(invoke(output/'inputs',index,'time',path))
        with path.open('rb') as source,gzip.open(path.with_suffix('.bin.gz'),'wb') as target:shutil.copyfileobj(source,target)
        path.unlink();print('Completed native process',index,launches[-1]['pid'],flush=True)
    save(output/'launches.json',dict(plan_sha256=sha(output/'plan.json'),launches=launches))
    snapshot(output,'environment-after');save(output/'manifest.json',inventory(output))
def summarize(all_times):
    families={}
    for a,b in [('b','a'),('b','rust'),('a','rust')]:
        ai,bi=SIDES.index(a),SIDES.index(b);rows=[]
        for index,c in enumerate(cases()):
            logs=[statistics.median(statistics.mean(math.log(t[index,s,ai]/t[index,s,bi]) for s in [2*p,2*p+1]) for p in range(6)) for t in all_times]
            ns={side:math.exp(statistics.mean(math.log(statistics.median(t[index,s,k] for s in range(12))/c['calls']*1e9) for t in all_times)) for k,side in enumerate(SIDES)}
            rows.append(dict(name=c['name'],ns_per_call=ns,**bounds(logs)))
        def member(c,name):return name=='all' or name=='success' and c['result']==1 or name=='failure' and c['result']==0 or name==['decode','encode'][c['kind']]
        aggregates={name:bounds([statistics.mean(rows[i]['process_logs'][p] for i,c in enumerate(cases()) if member(c,name)) for p in range(7)]) for name in policy()['aggregates']}
        families[a+'/'+b]=dict(cases=rows,aggregates=aggregates)
    return families
def verify(output):
    check_inventory(output)
    protocol=verify_protocol(output/'protocol');plan=read(output/'plan.json');launches=read(output/'launches.json');recorded=Path(plan['recorded_directory'])
    require(plan['policy']==policy() and plan['cases']==cases() and plan['protocol']==protocol,'Fixed actual protocol and complete inputs')
    check_input_names(plan['input_sha256'])
    for name,digest in plan['input_sha256'].items():require(sha(output/'inputs'/name)==digest==sha(output/'protocol/inputs'/name),'Actual calibrated input '+name)
    require(launches['plan_sha256']==sha(output/'plan.json') and len(launches['launches'])==7,'Exact launch inventory')
    results=[];previous=datetime.datetime.fromisoformat(plan['frozen_utc']);pids=set()
    for index,launch in enumerate(launches['launches']):
        require(read(output/f'{index}.launch.json')==launch,'Actual per-process launch record')
        start,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']);require(previous<=start<end,'Sequential independent processes');previous=end
        row=parse_process(output/f'{index}.bin.gz',launch,recorded/'inputs',index);require(row['meta']['PID'] not in pids,'Unique actual process');pids.add(row['meta']['PID']);results.append(row)
    before,after=(read(output/(name+'.log')) for name in ['environment-before','environment-after'])
    for key in ['computer','memoryBytes','os','cpu','power','environment']:
        require(before[key]==after[key],'Stable recorded environment '+key)
    require(datetime.datetime.fromisoformat(before['utc'])<=datetime.datetime.fromisoformat(plan['frozen_utc']) and
        previous<=datetime.datetime.fromisoformat(after['utc']),'Environment brackets all sampling')
    families=summarize([r['times'] for r in results]);failures=[];excludes=[];short=[s for r in results for s in r['short']]
    for row in families['b/a']['cases']+[dict(name=n,**r) for n,r in families['b/a']['aggregates'].items()]:
        if row['lower']<1/1.03 or row['upper']>1.03:failures.append(dict(name=row['name'],lower=row['lower'],upper=row['upper']))
        if not row['lower']<=1<=row['upper']:excludes.append(row['name'])
    calibrated=not failures and not short;durations=[d for r in results for d in r['durations']]
    return dict(policy=policy(),calibrated=calibrated,calibration_failures=failures,calibration_excludes_one=excludes,short_windows=short,
        exploratory_rust_gate_passed=calibrated and families['b/rust']['aggregates']['all']['upper']<=1.10,
        rust_case_gaps=[r['name'] for r in families['b/rust']['cases'] if r['upper']>1.25],families=families,
        timed_full_output_comparisons=sum(r['total'] for r in results),timed_windows=len(durations),process_metadata=[r['meta'] for r in results],
        environment=dict(before=before,after=after),manifest_sha256=sha(output/'manifest.json'),
        verification=dict(recorded_source_sha256=sha(output/'protocol/source/timing.py'),active_source_sha256=sha(Path(__file__)),revision=2),
        batch_ms=dict(min=min(durations),median=statistics.median(durations),max=max(durations)))
if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','run','verify','verify-protocol']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action in ['prepare','run']:require(len(paths)==2,'prepare/run <input> <new-directory>');(prepare if args.action=='prepare' else run)(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps((verify if args.action=='verify' else verify_protocol)(paths[0]),indent=2))
