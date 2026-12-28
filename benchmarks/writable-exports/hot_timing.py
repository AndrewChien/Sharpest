"""Reused caller-buffer UTF timing: identical baseline A/A, candidate and Rust.

prepare <baseline-study> <candidate-study> <new-protocol>; run/verify as usual.
Every call scalar is checked, but only the final contents of 64 reused slots.
Intermediate overwritten output contents are NOT checked or retained.
"""
import argparse,datetime,gzip,hashlib,importlib.util,json,math,platform,shutil,statistics,struct,subprocess,sys,time
from functools import cache
from pathlib import Path
sys.dont_write_bytecode=True
SIDES=['a','b','candidate','rust'];ORDERS=[[0,1,2,3],[3,2,1,0],[1,2,3,0],[0,3,2,1],[2,3,0,1],[1,0,3,2],[3,0,1,2]]
ROW=struct.Struct('<iiiiqqqqII');RUN=struct.Struct('<iiiiI');LIMIT=64*1024*1024
INPUT_MAGIC=0x00890004
STREAM_MAGIC=b'UTFHR220'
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
        # Fixed budgets target64MiB input traversal; cheap/short calls use4Mi calls.
        traversed=(error*(1 if kind==0 else 2)+1) if error>=0 else n
        budget=4194304 if traversed<128 else max(128,67108864//traversed)
        calls=(budget+63)//64*64
        require(128<=calls<=4194304 and 64*stride+calls*12<=LIMIT,'Bounded reused slots and scalar states')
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
    return dict(primary='candidate/rust',revision=4,cases=50,family=55,comparisons=4,processes=7,samples=12,warmups=2,seed=0x5EED8A10,affinity_mask=4,
        target=dict(target='x86_64-pc-windows-msvc',cpu='x86-64',backend_features='+cx16,+sse,+sse2,+sse3,+sahf',rust_features='+cmpxchg16b,+sse,+sse2,+sse3'),
        budget='FourMi calls when bytes traversed<128, otherwise ceil64(64MiB/traversed), minimum128. No adaptive calibration or resampling.',
        schedule='Six distinct reversal pairs per process/case; every role occupies each position three times; every directed within-sample adjacency occurs three times. Fixed deterministic relabeling, pair order and orientation; multiply-high LCG permutation indices. Not a claim of independent random samples.',
        checking='All seven process indices and all12 samples at128 calls/window, no warmups. Check records are not performance samples.',
        aggregates=['all','success','failure','decode','encode'],minimum_window_ms=1,maximum_output_and_state_bytes=LIMIT,ring_slots=64,
        statistic='Median of six mirrored paired log ratios per process; geometric mean across seven processes; equal case weights in each aggregate.',
        uncertainty='Exact1716 multinomial compositions, weight7^7. Each tail .05/(2*55*4); nominal bootstrap Bonferroni allocation, not an exact coverage guarantee.',
        qualification='Identical complete baseline DLL bytes in a/b; all55 b/a intervals inside [1/1.03,1.03] and every timed window>=1ms. One frozen batch.',
        criterion='Adopt only when qualified: candidate/a all upper<=.98, decode upper<=.95, all50 case uppers<=1.05, candidate/rust all upper<=1.10. Disclose all Rust case uppers>1.25. No case omission or retry to pass.',
        storage='Each call cycles through64initialized guarded output slots; separate12B scalar state per call. Check every scalar, final64slots and full source after each window. Intermediate overwritten output bytes NOT checked or retained. Slot pool+states<=64MiB.',
        scope='Native indirect C call, strict validation/count/conversion, reused output writes, scalar copyout and state store. Allocation/reset, post-window checks and serialization excluded. Distinct hot-reuse workload; no streaming, heap, stack, RSS, GC, startup, build-time or full-language claim.')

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
    expected={'a.dll','b.dll','candidate.dll','rust.dll','host.exe','inputs.bin'}
    require(set(names) in [expected,expected|{'host.pdb'}],'Exact timing inputs with optional host symbols')
def shuffled(n,state):
    values=list(range(n))
    for i in range(n-1,0,-1):
        state=(1664525*state+1013904223)&0xffffffff;j=(state*(i+1))>>32;values[i],values[j]=values[j],values[i]
    return values,state
@cache
def role_orders(index,case):
    # Six representatives of the even permutations modulo reversal. Their
    # mirrors complete 12 distinct orders with exact position/adjacency balance.
    basis=[(0,1,2,3),(0,2,3,1),(0,3,1,2),(1,0,3,2),(1,2,0,3),(2,0,1,3)]
    labels,state=shuffled(4,(policy()['seed']+index*50+case)^0x9E3779B9)
    pairs,state=shuffled(6,state);orders=[]
    for pair in pairs:
        state=(1664525*state+1013904223)&0xffffffff
        order=tuple(labels[v] for v in basis[pair]);orders.append(order[::-1] if state>>31 else order)
    return tuple(orders)
def sequence(index):
    require(0<=index<7,'Seven process schedule indices');state=(policy()['seed']+index)&0xffffffff
    for pair in range(6):
        order,state=shuffled(50,state)
        for case in order:
            sides=role_orders(index,case)[pair]
            for sample,roles in [(pair*2,sides),(pair*2+1,sides[::-1])]:
                for side in roles:yield case,sample,side
def check_schedule(rows):
    require(len(rows)==2400 and set(rows)=={(c,s,k) for c in range(50) for s in range(12) for k in range(4)},'Complete balanced schedule inventory')
    positions=[[[0]*4 for _ in range(4)] for _ in range(50)];adjacent=[[[0]*4 for _ in range(4)] for _ in range(50)];orders=[set() for _ in range(50)]
    for at in range(0,len(rows),8):
        first,second=rows[at:at+4],rows[at+4:at+8];case,sample,_=first[0];sides=tuple(r[2] for r in first)
        require(sample%2==0 and all((c,s)==(case,sample) for c,s,_ in first) and
            all((c,s)==(case,sample+1) for c,s,_ in second) and tuple(r[2] for r in second)==sides[::-1],'Exact balanced schedule mirror')
        for roles in [sides,sides[::-1]]:
            orders[case].add(roles)
            for position,side in enumerate(roles):positions[case][side][position]+=1
            for a,b in zip(roles,roles[1:]):adjacent[case][a][b]+=1
    require(all(len(o)==12 for o in orders),'Twelve distinct balanced sample orders per case')
    require(all(count==3 for case in positions for role in case for count in role),'Exact per-case role position balance')
    require(all(count==(0 if a==b else 3) for case in adjacent for a,row in enumerate(case) for b,count in enumerate(row)),'Exact per-case directed adjacency balance')
    return dict(windows=len(rows),case_positions=positions,case_adjacencies=adjacent)
def schedule_inventory():
    return [dict(process=index,**check_schedule(list(sequence(index)))) for index in range(7)]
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
    return dict(ratio=math.exp(statistics.mean(logs)),lower=quantile(math.floor(.05/(2*55*4)*7**7)),upper=quantile(math.ceil((1-.05/(2*55*4))*7**7)-1),process_logs=logs)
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
def text_section(path):
    data=path.read_bytes();pe=struct.unpack_from('<I',data,0x3c)[0];table=pe+24+struct.unpack_from('<H',data,pe+20)[0]
    for i in range(struct.unpack_from('<H',data,pe+6)[0]):
        at=table+40*i
        if data[at:at+8].split(b'\0')[0]==b'.text':
            size,offset=struct.unpack_from('<II',data,at+16);return data[offset:offset+size]
    raise ValueError('Missing executable text')

def adoption_failures(calibrated,families):
    failures=[]
    if not calibrated:failures.append('A/A qualification')
    for comparison,aggregate,limit in [('candidate/a','all',.98),('candidate/a','decode',.95),('candidate/rust','all',1.10)]:
        if families[comparison]['aggregates'][aggregate]['upper']>limit:failures.append(comparison+' '+aggregate)
    failures.extend('candidate/a '+row['name'] for row in families['candidate/a']['cases'] if row['upper']>1.05)
    return failures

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
    mode='check' if checking else 'time';recorded_output=recorded_inputs.parent/(f'check-{index}.bin' if checking else f'{index}.bin')
    command=[str(recorded_inputs/'host.exe'),*[str(recorded_inputs/(s+'.dll')) for s in SIDES],str(recorded_inputs/'inputs.bin'),str(index),mode,str(recorded_output)]
    require((launch['index'],launch['command'],launch['exit_code'])==(index,command,0),'Actual native invocation')
    begin,end=(datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']);require(begin<end and launch['elapsed_seconds']>0,'Actual process interval')
    actual_inputs=path.parent/'inputs';images={s:image(actual_inputs/(s+'.dll')) for s in SIDES};host=image(actual_inputs/'host.exe')[0]
    open_stream=gzip.open if path.suffix=='.gz' else Path.open
    times={};durations=[];total=0;short=[];observed=[]
    with open_stream(path,'rb') as stream:
        require(stream.read(8)==STREAM_MAGIC,'Native binary magic');size=struct.unpack('<I',stream.read(4))[0];require(0<size<100000,'Metadata length');meta=json.loads(stream.read(size))
        require((meta['Carrier'],meta['Mode'],meta['ProcessIndex'],meta['LoadOrder'],meta['Warmups'],meta['Samples'])==('Native',mode,index,ORDERS[index%7],0 if checking else 2,12),'Native process policy')
        require(meta['PID']==launch['pid'] and meta['TID']>0,'Actual process identity')
        created=meta['ProcessCreationFileTime']/10000000-11644473600;require(begin.timestamp()-.2<=created<=end.timestamp(),'Actual process creation')
        require(meta['AffinityMask']==4 and meta['PreviousAffinityMask']&4==4 and meta['ClrModuleHandles']==[0,0,0] and meta['Frequency']>0 and meta['StartQpc']>0,'Native carrier, affinity and QPC')
        require(meta['Host']==command[0] and meta['HostBase']>0 and any(a<=meta['LoopEntry']-meta['HostBase']<b for a,b in host),'Actual native batch address')
        require(len(meta['Modules'])==4 and len({m['Base'] for m in meta['Modules']})==4 and meta['RingSlots']==64,'Four actual modules and64reusedslots')
        for side,module in zip(SIDES,meta['Modules']):require(module['Name']==side and module['Base']>0 and module['Path']==str(recorded_inputs/(side+'.dll')) and [p-module['Base'] for p in module['Exports']]==[images[side][1][n] for n in ['decode','encode']],'Actual export addresses')
        last=meta['StartQpc']
        for case,sample,side in sequence(index):
            ci,si,ki,count,start,finish,tc,pc,first_cpu,last_cpu=ROW.unpack(stream.read(ROW.size));c=cases()[case];calls=128 if checking else c['calls']
            require((ci,si,ki,count)==(case,sample,side,calls),'Exact sample order and count')
            observed.append((ci,si,ki))
            require(last<=start<finish and tc>=0 and pc>=0 and first_cpu==last_cpu==2,'Pinned sample clocks');last=finish
            n=struct.unpack('<I',stream.read(4))[0];require(0<n<=count,'RLE run count');runs=[RUN.unpack(stream.read(RUN.size)) for _ in range(n)]
            expected=(c['result'],c['written'],c['error'],0)
            require(sum(r[4] for r in runs)==count and all(r[4]>0 and r[:4]==expected for r in runs) and all(a[:4]!=b[:4] for a,b in zip(runs,runs[1:])),'Every scalar tuple and complete output/guard/source comparison')
            total+=count;seconds=(finish-start)/meta['Frequency'];times[case,sample,side]=seconds;durations.append(seconds*1000)
            if not checking and seconds*1000<1:short.append(dict(process=index,name=c['name'],sample=sample,side=SIDES[side],ms=seconds*1000))
        require(stream.read(8)==b'UTFBFEND','Native footer');rows,finish=struct.unpack('<Iq',stream.read(12))
        require(rows==2400 and finish>=last and not stream.read(1),'Complete actual result inventory')
    return dict(meta=meta,times=times,total=total,durations=durations,short=short,schedule=check_schedule(observed))
def prepare(study,candidate,output):
    output.mkdir(parents=True,exist_ok=False);source=output/'source';source.mkdir();shutil.copytree(study,output/'prepared');shutil.copytree(candidate,output/'candidate-prepared')
    for name in ['hot_timing.py','hot_host.rs','test_hot_timing.py','hot_controls.py','hot_diagnostics.py','test_hot_diagnostics.py','study.py','test_study.py','timing.py','test_timing.py']:shutil.copy2(Path(__file__).with_name(name),source/name)
    command(output,[sys.executable,'-B','-X','utf8',output/'prepared/source/study.py','verify',output/'prepared'],'correctness')
    command(output,[sys.executable,'-B','-X','utf8',output/'candidate-prepared/source/study.py','verify',output/'candidate-prepared'],'candidate-correctness')
    save(output/'versions.json',dict(rust=subprocess.check_output(['rustc','-vV'],text=True),python=sys.version,machine=platform.uname()._asdict()))
    command(output,['rustc',source/'hot_host.rs','--edition=2024','--test','-C','opt-level=3','-C','target-cpu=x86-64','-o',output/'unit-tests.exe'],'unit-build')
    command(output,[output/'unit-tests.exe'],'unit-tests')
    inputs=output/'inputs';inputs.mkdir()
    command(output,['rustc',source/'hot_host.rs','--edition=2024','-C','opt-level=3','-C','panic=abort','-C','codegen-units=1','-C','target-cpu=x86-64','-o',inputs/'host.exe'],'host-build')
    for side,name in [('a','sharpest-o2.dll'),('b','sharpest-o2.dll'),('rust','rust_o2.dll')]:shutil.copy2(output/'prepared'/name,inputs/(side+'.dll'))
    shutil.copy2(output/'candidate-prepared/sharpest-o2.dll',inputs/'candidate.dll')
    (inputs/'inputs.bin').write_bytes(bundle());check_input_names(p.name for p in inputs.iterdir())
    save(output/'plan.json',dict(policy=policy(),cases=cases(),schedule=schedule_inventory(),recorded_directory=str(output),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    for index in range(7):
        path=output/f'check-{index}.bin';launch=invoke(inputs,index,'check',path);parse_process(path,launch,inputs,index,True)
    save(output/'manifest.json',inventory(output))
def verify_protocol(output):
    check_inventory(output)
    require(sha(output/'source/hot_timing.py')==sha(Path(__file__)),'Exact hot-reuse verifier; older protocols use their own scripts')
    require(sha(Path(__file__).with_name('hot_host.rs'))==sha(output/'source/hot_host.rs'),'Unchanged frozen native host source')
    require(sha(output/'source/study.py')==sha(output/'prepared/source/study.py'),'Exact independent build verifier')
    spec=importlib.util.spec_from_file_location('caller_buffer_build',output/'source/study.py');build=importlib.util.module_from_spec(spec);spec.loader.exec_module(build)
    contract=build.verify_build(output/'prepared');require(contract==read(output/'prepared/build-contract.json'),'Same-build pre/post IR provenance')
    require(all(contract['policy'][key]==value for key,value in policy()['target'].items()),'Explicit common compilation-unit target')
    require(sha(output/'source/study.py')==sha(output/'candidate-prepared/source/study.py'),'Exact candidate build verifier')
    candidate_contract=build.verify_build(output/'candidate-prepared')
    require(candidate_contract==read(output/'candidate-prepared/build-contract.json'),'Same-build candidate contract')
    require(contract['variant']=='baseline' and candidate_contract['variant']=='ascii-prefix','Explicit baseline and candidate roles')
    for name in ['Api.sp','Utf8.sp','UtfTranscoder.sp','NativeLlvm.cs','reference.rs']:
        require(sha(output/'prepared/source'/name)==sha(output/'candidate-prepared/source'/name),'Shared exact build source '+name)
    for name in ['cli','compiler_sha256','driver_sha256']:
        require(read(output/'prepared/versions.json')[name]==read(output/'candidate-prepared/versions.json')[name],'Same actual compiler '+name)
    require(text_section(output/'prepared/rust_o2.dll')==text_section(output/'candidate-prepared/rust_o2.dll'),'Unchanged Rust executable text')
    plan=read(output/'plan.json');require(plan['policy']==policy() and plan['cases']==cases(),'Fixed policy and complete independent oracle')
    require(plan['schedule']==schedule_inventory(),'Fixed complete balanced schedule')
    inputs=output/'inputs';require((inputs/'inputs.bin').read_bytes()==bundle(),'All independent complete inputs and expected arrays')
    require((inputs/'a.dll').read_bytes()==(inputs/'b.dll').read_bytes()==(output/'prepared/sharpest-o2.dll').read_bytes(),'Same complete Sharpest DLL bytes in A/A roles')
    require((inputs/'candidate.dll').read_bytes()==(output/'candidate-prepared/sharpest-o2.dll').read_bytes(),'Fixed actual candidate DLL')
    require((inputs/'rust.dll').read_bytes()==(output/'prepared/rust_o2.dll').read_bytes(),'Fixed actual Rust DLL')
    require(read(output/'unit-tests.command.json')['exit_code']==0 and '5 passed; 0 failed' in (output/'unit-tests.log').read_text(encoding='utf-8'),'Five actual native host tests')
    checked=[parse_process(output/f'check-{i}.bin',read(output/f'check-{i}.launch.json'),Path(plan['recorded_directory'])/'inputs',i,True) for i in range(7)]
    require(len({row['meta']['PID'] for row in checked})==7,'Seven actual native check processes')
    require([dict(process=i,**row['schedule']) for i,row in enumerate(checked)]==plan['schedule'],'Actual complete native check schedule')
    return dict(manifest_sha256=sha(output/'manifest.json'),native_check_calls=sum(row['total'] for row in checked),native_check_windows=sum(len(row['times']) for row in checked),correctness=read(output/'correctness.log'),candidate_correctness=read(output/'candidate-correctness.log'))
def run(protocol,output):
    qualified=verify_protocol(protocol)
    output.mkdir(parents=True,exist_ok=False);shutil.copytree(protocol,output/'protocol');shutil.copytree(protocol/'inputs',output/'inputs')
    snapshot(output,'environment-before')
    save(output/'plan.json',dict(policy=policy(),cases=cases(),schedule=schedule_inventory(),recorded_directory=str(output),frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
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
    for a,b in [('b','a'),('candidate','a'),('candidate','rust'),('a','rust')]:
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
    require(plan['schedule']==schedule_inventory(),'Fixed complete balanced schedule')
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
    adoption=adoption_failures(calibrated,families)
    return dict(policy=policy(),calibrated=calibrated,calibration_failures=failures,calibration_excludes_one=excludes,short_windows=short,
        adoption_passed=not adoption,adoption_failures=adoption,
        rust_case_gaps=[r['name'] for r in families['candidate/rust']['cases'] if r['upper']>1.25],families=families,
        timed_scalar_comparisons=sum(r['total'] for r in results),final_output_slots_compared=len(durations)*64,timed_windows=len(durations),process_metadata=[r['meta'] for r in results],
        environment=dict(before=before,after=after),manifest_sha256=sha(output/'manifest.json'),
        verification=dict(recorded_source_sha256=sha(output/'protocol/source/hot_timing.py'),active_source_sha256=sha(Path(__file__)),revision=4),
        batch_ms=dict(min=min(durations),median=statistics.median(durations),max=max(durations)))
if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','run','verify','verify-protocol']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==3,'prepare <baseline-study> <candidate-study> <new-directory>');prepare(*paths)
    elif args.action=='run':require(len(paths)==2,'run <protocol> <new-directory>');run(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps((verify if args.action=='verify' else verify_protocol)(paths[0]),indent=2))
