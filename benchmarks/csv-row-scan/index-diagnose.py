"""Read-only diagnosis of a frozen CSV batch and its original code archive; no new timing."""
import argparse,hashlib,importlib.util,json,math,re,statistics,struct,sys
from collections import Counter
from pathlib import Path
sys.dont_write_bytecode=True
ROOT=Path(__file__).resolve().parents[2]


def require(value,message):
    if not value:raise ValueError(message)


def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module


def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def pinned(folder,digest):
    require(sha(folder/'manifest.json')==digest,'Explicit original manifest')
    actual={p.relative_to(folder).as_posix():sha(p) for p in folder.rglob('*') if p.is_file() and p!=folder/'manifest.json'}
    require(actual==read(folder/'manifest.json'),'Complete evidence inventory before importing frozen code')
def exact(f,n):
    data=f.read(n);require(len(data)==n,'Complete raw record');return data
def obj(f):
    n=struct.unpack('<I',exact(f,4))[0];require(0<n<100000,'Bounded snapshot');return json.loads(exact(f,n))


def spread(values):
    require(values and all(math.isfinite(v) for v in values),'Nonempty finite observations')
    return dict(count=len(values),minimum=min(values),median=statistics.median(values),maximum=max(values))


def windows(path,saved):
    """The complete frozen verifier runs first; retain raw clocks omitted from its summary."""
    rows=[]
    with path.open('rb') as f:
        require(exact(f,8)==b'CSVID290','Original format');meta=obj(f)
        for ordinal,expected in enumerate(saved['rows']):
            case,sample,side,calls,start,end,tc,pc,first,last=struct.unpack('<4i4q2I',exact(f,56))
            require((case,sample,side,calls)==tuple(expected[k] for k in ['case','sample','side','calls']),'Exact verified window inventory')
            runs=struct.unpack('<I',exact(f,4))[0];require(runs==1,'Canonical full actual output')
            value,count=struct.unpack('<iI',exact(f,8));require(count==calls,'Complete actual output count')
            require(struct.unpack('<8i',exact(f,32))==(0x5A5A5A5A,)*8,'All eight guards')
            before,after=obj(f),obj(f);frequency=meta['Frequency']
            require(first==last==2 and start<end and before['qpc'][1]<=start<end<=after['qpc'][0],'Observed CPU and complete bracket')
            thread=sum(after['thread_times'][i]-before['thread_times'][i] for i in [2,3]);process=sum(after['process_times'][i]-before['process_times'][i] for i in [2,3])
            wall=(end-start)*1000/frequency
            measured=dict(wall_ms=wall,observation_ms=(after['qpc'][1]-before['qpc'][0])*1000/frequency,
                thread_ticks=thread,process_ticks=process,signed_wall_minus_thread_ms=wall-thread/10000,
                raw_cycle_delta=after['cycles']-before['cycles'])
            require((tc,pc)==(thread,process) and all(expected[k]==v for k,v in measured.items()),'Every original accounting field')
            rows.append(dict(ordinal=ordinal,case=case,sample=sample,side=side,calls=calls,value=value,start=start,end=end,
                before_qpc=before['qpc'],after_qpc=after['qpc'],**measured))
        require(exact(f,8)==b'ENDID290','Original success footer');count,finish,mask=struct.unpack('<IqQ',exact(f,20));restored=obj(f)
        require(count==len(rows) and mask==meta['PreviousAffinity'] and restored['settings']==meta['Execution']['Original']['settings'] and
                restored['qpc'][1]<=finish and not f.read(1),'Complete original stream and restoration')
    return meta,rows


def pair(numerator,denominator,frequency):
    require(len(numerator)==len(denominator)==2 and frequency>0,'Two complete mirrored observations')
    logs=[math.log(n['wall_ms'])-math.log(d['wall_ms']) for n,d in zip(numerator,denominator)]
    return dict(logs=logs,paired_log=statistics.mean(logs),mirror_split_log=(logs[0]-logs[1])/2,
        numerator_ordinals=[r['ordinal'] for r in numerator],denominator_ordinals=[r['ordinal'] for r in denominator],
        start_lag_ms=[(n['start']-d['start'])*1000/frequency for n,d in zip(numerator,denominator)])


COMPARISONS={'parent-aa':(1,0),'candidate-aa':(3,2),'rust-aa':(5,4),'candidate/parent':(2,0),
             'candidate/rust':(2,4),'parent/rust':(0,4)}


def diagnose_times(processes,cases,frozen):
    require(len(processes)==7 and len(cases)==32,'Whole original seven-process32case scope')
    output={};alternatives={}
    for name,(num,den) in COMPARISONS.items():
        case_rows=[]
        for ci,c in enumerate(cases):
            pairs=[];process_logs=[]
            for pi,(meta,rows) in enumerate(processes):
                indexed={(r['case'],r['sample'],r['side']):r for r in rows}
                records=[dict(process=pi,pair=j,**pair([indexed[ci,s,num] for s in [2*j,2*j+1]],
                    [indexed[ci,s,den] for s in [2*j,2*j+1]],meta['Frequency'])) for j in range(6)]
                pairs+=records;process_logs.append(statistics.median(r['paired_log'] for r in records))
            expected=frozen['families'][name]['cases'][ci]
            require(all(math.isclose(a,b,abs_tol=1e-14) for a,b in zip(process_logs,expected['process_logs'])),'All original process medians retained')
            require(math.isclose(math.exp(statistics.mean(process_logs)),expected['ratio'],rel_tol=1e-13),'Original point estimate retained')
            case_rows.append(dict(name=c['name'],process_ratios=[math.exp(v) for v in process_logs],
                process_slower=sum(v>0 for v in process_logs),paired=spread([math.exp(p['paired_log']) for p in pairs]),
                single=spread([math.exp(v) for p in pairs for v in p['logs']]),paired_slower=sum(p['paired_log']>0 for p in pairs),
                mirrors_opposite=sum(p['logs'][0]*p['logs'][1]<0 for p in pairs),
                absolute_mirror_split_log=spread([abs(p['mirror_split_log']) for p in pairs]),pairs=pairs))
        output[name]=case_rows
    # Descriptive B-role replication is reported for every case, never substituted
    # for the original A-role test, its intervals, or its failed qualification.
    for name,(num,den) in {k:v for k,v in COMPARISONS.items() if '/' in k}.items():
        rows=[]
        for ci,c in enumerate(cases):
            logs=[]
            for meta,observations in processes:
                ix={(r['case'],r['sample'],r['side']):r for r in observations}
                logs.append(statistics.median(pair([ix[ci,s,num+1] for s in [2*j,2*j+1]],
                    [ix[ci,s,den+1] for s in [2*j,2*j+1]],meta['Frequency'])['paired_log'] for j in range(6)))
            rows.append(dict(name=c['name'],ratio=math.exp(statistics.mean(logs)),process_ratios=[math.exp(v) for v in logs]))
        alternatives[name]=rows
    all_rows=[r for _,rows in processes for r in rows]
    accounting={k:spread([r[k] for r in all_rows]) for k in ['wall_ms','observation_ms','thread_ticks','process_ticks','signed_wall_minus_thread_ms','raw_cycle_delta']}
    accounting.update(thread_tick_gcd=math.gcd(*(r['thread_ticks'] for r in all_rows)),zero_thread_windows=sum(r['thread_ticks']==0 for r in all_rows),
        negative_signed_gap_windows=sum(r['signed_wall_minus_thread_ms']<0 for r in all_rows),
        observation_overhead_ms=spread([r['observation_ms']-r['wall_ms'] for r in all_rows]))
    return dict(original=output,b_role_descriptive_only=alternatives,accounting=accounting,
        addresses=[dict(process=i,pid=m['PID'],creation=m['Creation'],host=m['HostBase'],modules=m['Modules'][::2]) for i,(m,_) in enumerate(processes)])


def coff(path):
    data=path.read_bytes();machine,count,_,table,number,optional,_=struct.unpack_from('<HHIIIHH',data)
    require(machine==0x8664 and optional==0 and table+number*18+4<=len(data),'Complete ordinary AMD64 COFF')
    strings=table+number*18;symbols={};functions=[];index=0
    while index<number:
        at=table+index*18;raw=data[at:at+8]
        name=data[strings+struct.unpack_from('<I',raw,4)[0]:].split(b'\0',1)[0].decode('utf-8') if raw[:4]==bytes(4) else raw.rstrip(b'\0').decode('utf-8')
        value,section,kind,storage,aux=struct.unpack_from('<IhHBB',data,at+8);symbols[index]=name
        if kind==32 and section>0:functions.append((section,value,name))
        index+=1+aux
    require(index==number,'Complete symbol auxiliary records');sections=[]
    for index in range(count):
        at=20+index*40;name=data[at:at+8].rstrip(b'\0').decode('ascii');size,raw,relocs=struct.unpack_from('<III',data,at+16)
        n=struct.unpack_from('<H',data,at+32)[0];flags=struct.unpack_from('<I',data,at+36)[0]
        if not flags&0x20:continue
        require(name=='.text' and not flags&0x1000000 and raw+size<=len(data),'One complete ordinary text section')
        entries=[];code=data[raw:raw+size]
        for j in range(n):
            offset,symbol,kind=struct.unpack_from('<IIH',data,relocs+10*j)
            require(kind==4 and offset+4<=len(code) and symbol in symbols,'Known complete REL32 relocation')
            entries.append(dict(offset=offset,symbol=symbols[symbol],kind=kind,addend=struct.unpack_from('<i',code,offset)[0]))
        sections.append(dict(code=code,relocations=entries,functions=sorted((v,n) for s,v,n in functions if s==index+1)))
    require(len(sections)==1,'Exactly one object code section');return sections[0]


def disassembly(text):
    rows=[]
    for line in text.splitlines():
        match=re.fullmatch(r'  ([0-9A-F]{16}): ((?:[0-9A-F]{2} )+) +(.*)',line)
        if match:rows.append(dict(address=int(match[1],16),code=bytes.fromhex(match[2]),asm=' '.join(match[3].split())))
        elif rows and re.fullmatch(r' {20}(?:[0-9A-F]{2} ?)+',line):rows[-1]['code']+=bytes.fromhex(line.strip())
    require(rows and all(rows[i]['address']+len(rows[i]['code'])<=rows[i+1]['address'] for i in range(len(rows)-1)),'Ordered complete instruction records')
    return rows


def normalize(code,relocations,start=0):
    output=bytearray(code);targets=[]
    for r in relocations:
        offset=r['offset']-start
        require(0<=offset<=len(code)-4 and r['kind']==4,'Relocation inside complete function')
        output[offset:offset+4]=bytes(4);targets.append([offset,r['symbol'],r['kind'],r['addend']])
    return output.hex(),targets


def linked_object(folder,name,PE):
    stem=folder/name;object_data=coff(stem.with_suffix('.obj'));image=PE(stem.with_suffix('.dll'))
    section=next(s for s in image.sections if s[0]=='.text');base=section[2];code=object_data['code'];at=image.offset(base)
    linked=image.data[at:at+len(code)];normalized=bytearray(linked);decoded=[]
    function_rvas={label:base+offset for offset,label in object_data['functions']}
    for r in object_data['relocations']:
        target=base+r['offset']+4+struct.unpack_from('<i',linked,r['offset'])[0]-r['addend']
        if r['symbol'] in function_rvas:require(target==function_rvas[r['symbol']],'Actual internal relocation resolves to declared function')
        decoded.append(dict(**r,target_rva=target))
        normalized[r['offset']:r['offset']+4]=code[r['offset']:r['offset']+4]
    require(bytes(normalized)==code,'Every object byte maps to actual linked image except explicit relocations')
    instructions=disassembly((folder/(name+'-object.txt')).read_text(encoding='utf-8'));cursor=0
    for row in instructions:
        require(row['address']==cursor and code[cursor:cursor+len(row['code'])]==row['code'],'Full object disassembly bytes and coverage');cursor+=len(row['code'])
    require(cursor==len(code),'All object code bytes disassembled')
    functions={}
    for i,(start,label) in enumerate(object_data['functions']):
        end=object_data['functions'][i+1][0] if i+1<len(object_data['functions']) else len(code)
        own=[r for r in instructions if start<=r['address']<end];relocs=[r for r in object_data['relocations'] if start<=r['offset']<end]
        normalized,targets=normalize(code[start:end],relocs,start)
        runtime_start,runtime_code=image.function(base+start);require(runtime_start==base+start,'Actual unwind start agrees with object symbol')
        functions[label]=dict(rva=base+start,interval_bytes=end-start,unwind_bytes=len(runtime_code),records=len(own),
            normalized_code=normalized,relocations=targets,
            stack_subtractions=[r['asm'] for r in own if r['asm'].startswith('sub rsp,')],
            stack_operands=dict(sorted(Counter(re.findall(r'\[rsp[^\]]*\]', ' '.join(r['asm'] for r in own))).items())),
            calls=[dict(offset=r['address']-start,instruction=r['asm']) for r in own if r['asm'].startswith('call ')])
    return dict(object_bytes=len(stem.with_suffix('.obj').read_bytes()),linked_text_bytes=section[1],object_text_bytes=len(code),
                decoded_relocations=decoded,functions=functions)


def disabled_path(rows,start):
    """Follow this workload's fixed prologue/cmp/conditional branch, stopping at ret."""
    indexed={r['address']:r for r in rows};pc=start;path=[];branched=False
    for _ in range(16):
        require(pc in indexed,'Disabled path instruction exists');r=indexed[pc];path.append(dict(address=pc,bytes=r['code'].hex(),instruction=r['asm']))
        op=r['asm'].split(' ',1)[0]
        if op=='ret':break
        if op in ['jne','jnz']:
            require(not branched,'Single disabled-option branch');pc=int(r['asm'].split()[-1],16);branched=True
        else:
            require(op in ['push','sub','cmp','xor','add','pop'],'Recognized fixed disabled-option path');pc+=len(r['code'])
    require(path[-1]['instruction']=='ret' and branched,'Complete disabled-option return')
    return dict(records=len(path),bytes=sum(len(bytes.fromhex(r['bytes'])) for r in path),path=path)


def diagnose_code(folder):
    PE=load('index_diagnostic_pe',ROOT/'eng/verify-stack-probes.py').PE
    modules={n:linked_object(folder,old,PE) for n,old in [('parent','parent-o2'),('candidate','index-o2')]}
    a,b=[modules[n]['functions'] for n in ['parent','candidate']];require(a.keys()==b.keys(),'Same complete Sharpest function set')
    comparisons={n:dict(normalized_equal=(a[n]['normalized_code'],a[n]['relocations'])==(b[n]['normalized_code'],b[n]['relocations']),
        parent_rva=a[n]['rva'],candidate_rva=b[n]['rva'],interval_delta=b[n]['interval_bytes']-a[n]['interval_bytes']) for n in a}
    disabled={}
    for kind,old in [('parent','parent-o2'),('candidate','index-o2')]:
        image=PE(folder/(old+'.dll'));start=modules[kind]['functions']['s25']['rva']-next(s[2] for s in image.sections if s[0]=='.text')
        disabled[kind]=disabled_path(disassembly((folder/(old+'-object.txt')).read_text(encoding='utf-8')),start)
    # Establish the Rust function from unique actual image bytes AND its unwind
    # boundary; then verify every saved disassembly byte in that function.
    image=PE(folder/'rust-o2.dll');matches=list(re.finditer(re.escape(bytes.fromhex('56574883ec286683793001')),image.data))
    require(len(matches)==1,'Unique actual Rust comment prologue')
    offset=matches[0].start();section=next(s for s in image.sections if s[4]<=offset<s[4]+s[3]);rva=section[2]+offset-section[4]
    start,code=image.function(rva);require(start==rva,'Rust comment actual unwind start')
    image_base=struct.unpack_from('<Q',image.data,image.optional+24)[0]
    own=[r for r in disassembly((folder/'rust-o2-image.txt').read_text(encoding='utf-8')) if image_base+start<=r['address']<image_base+start+len(code)]
    cursor=0
    for row in own:
        require(row['address']==image_base+start+cursor and code[cursor:cursor+len(row['code'])]==row['code'],'Actual complete Rust comment bytes');cursor+=len(row['code'])
    require(cursor==len(code),'Complete Rust unwind code coverage')
    disabled['rust']=disabled_path(own,image_base+start)
    return dict(modules=modules,functions=comparisons,disabled_comment=disabled,rust_comment=dict(rva=rva,unwind_bytes=len(code),records=len(own)),
        limit='Symbol intervals include alignment; stack operand counts are static records, not dynamic spills. Relocation normalization preserves type,target identity and addend. No cycle attribution or speed inference from code size.')


def analyze(batch,code,batch_pin,code_pin):
    # The archived verifier is part of the batch's pinned complete dependency tree.
    pinned(batch,batch_pin);pinned(code,code_pin)
    V=load('index_original_frozen_protocol',batch/'prepared/source/benchmarks/csv-row-scan/index-timing.py')
    verified=V.verify(batch,batch_pin);V.O.pinned(code,code_pin)
    require(verified['phase']=='time' and not verified['verdict']['candidate_gate'],'Original failed candidate scope')
    cases=read(batch/'prepared/cases.json');processes=[windows(batch/f'time-{i}.bin',p) for i,p in enumerate(verified['processes'])]
    for name,old in [('parent','parent-o2'),('candidate','index-o2'),('rust','rust-o2')]:
        require(sha(batch/'prepared/inputs'/(name+'.dll'))==sha(code/(old+'.dll')),'Same actual timed and inspected modules')
    require(all(c['args'][5]==-1 for c in cases[:28]) and all(c['args'][5]==35 for c in cases[28:]),'All original disabled/enabled comment cases retained')
    report=dict(kind='posthoc-full-original-stream-diagnosis',new_timed_processes=0,production_change=False,adopted=False,
        original_verdict=verified['verdict'],windows=16128,cases=32,original_endpoints=198,acceptance_changed=False,
        timing=diagnose_times(processes,cases,verified),code=diagnose_code(code),
        scope='All original windows and six comparison families retained. B-role ratios and mirror splits are descriptive posthoc diagnostics only. No new interval,window filtering,CPU correction,causal slowdown claim,new performance gate or cancellation of original failures.')
    V.O.pinned(batch,batch_pin);V.O.pinned(code,code_pin);return report


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('batch',type=Path);p.add_argument('code',type=Path)
    p.add_argument('--batch-sha256',required=True);p.add_argument('--code-sha256',required=True);a=p.parse_args()
    print(json.dumps(analyze(a.batch.resolve(),a.code.resolve(),a.batch_sha256,a.code_sha256),ensure_ascii=False,indent=2))
