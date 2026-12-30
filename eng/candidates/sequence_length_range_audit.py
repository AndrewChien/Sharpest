"""Independent standard-library replay of sequence range timings; never runs a tool or target."""
import argparse,datetime,hashlib,itertools,json,math,statistics,struct
from pathlib import Path


def need(condition,message):
    if not condition:raise ValueError(message)


def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def digest(path):return hashlib.sha256(path.read_bytes()).hexdigest()


def inventory(folder,pin):
    need(digest(folder/'manifest.json')==pin,'Pinned archive manifest')
    actual={p.relative_to(folder).as_posix():digest(p) for p in folder.rglob('*') if p.is_file() and p!=folder/'manifest.json'}
    need(actual==read(folder/'manifest.json'),'Every archived file and exact inventory')


def exact(f,n):
    data=f.read(n);need(len(data)==n,'Truncated record');return data


def obj(f):
    n=struct.unpack('<I',exact(f,4))[0];need(0<n<100000,'Bounded object');return json.loads(exact(f,n))


def permutation(n,state):
    items=list(range(n))
    for stop in range(n,1,-1):
        state=(state*1664525+1013904223)%2**32;at=state*stop//2**32;items[stop-1],items[at]=items[at],items[stop-1]
    return items,state


def cases():
    rows=[]
    for export,name in enumerate(['prefix','grow','full','spare','entries']):
        for count in [0,1,2,17,257,4096]:
            for seed in [0,15]:
                n=count if export in [1,2] else min(count,seed%16)
                if export in [1,4]:
                    total=sum((seed+17*i)%65536+3*((seed+17*i+1)%65536)+(seed+17*i+2)%65536 for i in range(n))
                else:
                    total=sum((i+1)*((seed+17*i)%65536) for i in range(n))
                value=(512*total+83+n)%65536
                rows.append(dict(name=f'{name}-{count}-{seed}',export=export,count=count,seed=seed,
                                 calls=max(64,262144//(n+1)),expected=value))
    return rows


def schedule(index,checking):
    state=0x2940AA10+index
    for pair in range(1 if checking else 6):
        cases,state=permutation(60,state)
        for case in cases:
            labels,other=permutation(6,(0x2940AA10+60*index+case)^0x9E3779B9);rotations,other=permutation(6,other)
            for j in range(pair+1):other=(other*1664525+1013904223)%2**32
            roles=[labels[(v+rotations[pair])%6] for v in [0,1,5,2,4,3]]
            if other>=2**31:roles.reverse()
            for sample,sides in [(2*pair,roles),(2*pair+1,list(reversed(roles)))]:
                for side in sides:yield case,sample,side


def pe(path):
    b=path.read_bytes();u16=lambda at:struct.unpack_from('<H',b,at)[0];u32=lambda at:struct.unpack_from('<I',b,at)[0]
    at=u32(0x3c);need(b[at:at+4]==b'PE\0\0' and u16(at+24)==0x20b,'PE32+ image')
    table=at+24+u16(at+20);sections=[]
    for i in range(u16(at+6)):
        p=table+i*40;sections.append((u32(p+12),u32(p+8),u32(p+20),u32(p+16),u32(p+36)))
    code=[(v,v+n) for v,n,_,_,flags in sections if flags&0x20000000]
    def offset(rva):
        for v,n,p,s,_ in sections:
            if v<=rva<v+max(n,s):return p+rva-v
        raise ValueError('Unmapped RVA')
    exports={};directory=u32(at+24+112)
    if directory:
        p=offset(directory);functions,names,ordinals=[offset(u32(p+d)) for d in [28,32,36]]
        for i in range(u32(p+24)):
            name=offset(u32(names+i*4));text=b[name:b.index(0,name)].decode('ascii')
            exports[text]=u32(functions+4*u16(ordinals+i*2))
    return code,exports


def snapshot(s,original,previous,launch,profile=None,applied=None):
    need(set(s)=={'qpc','pid','tid','processor','settings','thread_times','process_times','cycles'},'Complete snapshot')
    need(s['pid']==original['pid']==launch['pid']>0 and s['tid']==original['tid']>0,'Actual process/thread')
    need(launch['qpc_before']<=s['qpc'][0]<=s['qpc'][1]<=launch['qpc_after'] and
         (previous is None or previous['qpc'][1]<=s['qpc'][0]),'External and inter-snapshot ordering')
    a=s['settings'];need(all(a[k]==original['settings'][k] for k in ['process_mask','system_mask','groups']),'Process affinity unchanged')
    need(s['processor'][0]==0 and 0<=s['processor'][1]<64 and a['affinity']['mask']&(1<<s['processor'][1]),'Allowed actual processor')
    start,end=[datetime.datetime.fromisoformat(launch[k]).timestamp() for k in ['started_utc','completed_utc']]
    for field in ['thread_times','process_times']:
        values=s[field];need(len(values)==4 and all(isinstance(v,int) and 0<=v<2**64 for v in values),'Full raw FILETIME')
        need(values[0]==original[field][0] and start-.2<=values[0]/1e7-11644473600<=end,'Actual creation')
        if previous:need(all(values[i]>=previous[field][i] for i in [2,3]),'CPU monotonicity')
    need(isinstance(s['cycles'],int) and s['cycles']>=0 and (previous is None or s['cycles']>=previous['cycles']),'Raw cycles')
    if profile:
        need(a==applied['settings'] and (a['class'],a['relative_priority'],a['boost_disabled'])==({'normal':0x20,'guarded':0x8000}[profile],0 if profile=='normal' else 2,1) and
             a['affinity']==dict(mask=4,group=0,reserved=[0,0,0]) and s['processor']==[0,2],'Actual applied profile and CPU2')


def binary(folder,name,index,profile,checking,rows,saved):
    launch=read(folder/(Path(name).stem+'.launch.json'));root=Path(read(folder/'plan.json')['recorded_directory']);inputs=folder/'prepared/inputs'
    files=[n+'-'+family+'.dll' for n in ['parent','candidate','rust'] for _ in range(2) for family in ['lists','arrays']]
    need(launch['command']==list(map(str,[root/'prepared/inputs/host.exe',*[root/'prepared/inputs'/n for n in files],
         root/'prepared/inputs/inputs.bin',index,'check' if checking else 'time',root/name,profile])) and launch['exit_code']==0,'Actual invocation')
    need(launch['index']==index and launch['profile']==profile and launch['inputs_before']==launch['inputs_after']==
         {p.name:digest(p) for p in inputs.iterdir() if p.is_file()},'Launch identity and input hashes')
    times={};records=[];total=0;ident=None
    with (folder/name).open('rb') as f:
        need(exact(f,8)==b'SEQR0294','Binary header');m=obj(f);load=[(index+j)%6 for j in range(6)] if index<6 else [5,4,3,2,1,0]
        need([m[k] for k in ['Carrier','Index','Testing','Warmups','Samples','LoadOrder','Clr','Affinity']]==
             ['Native',index,checking,0 if checking else 2,2 if checking else 12,load,[0,0,0],4],'Native protocol')
        original,applied=m['Execution']['Original'],m['Execution']['Applied']
        need(m['Execution']['Profile']==profile and m['PID']==launch['pid']==original['pid'] and m['TID']==original['tid'] and
             m['Creation']==original['process_times'][0] and m['Frequency']==launch['frequency']>0 and m['PreviousAffinity']==original['settings']['affinity']['mask'],'Metadata identity')
        snapshot(original,original,None,launch);snapshot(applied,original,original,launch,profile,applied)
        need(applied['qpc'][1]<=m['Start']<=launch['qpc_after'],'Applied-before-start');ident=(m['PID'],m['Creation'])
        need(m['Host']==launch['command'][0] and m['HostBase']>0 and any(a<=m['Loop']-m['HostBase']<b for a,b in pe(inputs/'host.exe')[0]),'Actual loop code address')
        need(len(m['Modules'])==6 and all(len(pair)==2 for pair in m['Modules']) and
             len({p['Base'] for pair in m['Modules'] for p in pair})==6 and m['Output']>0 and m['Output']%4==0,'Six roles and actual libraries')
        for side,pair in enumerate(m['Modules']):
            if side%2:need(pair==m['Modules'][side-1],'A/A same paths,bases,addresses')
            for family,module in enumerate(pair):
                code,exports=pe(inputs/files[2*side+family]);names=['prefix','grow'] if family==0 else ['full','spare','entries']
                need(module['Base']>0 and module['Path']==str(root/'prepared/inputs'/files[2*side+family]) and
                     [v-module['Base'] for v in module['Exports']]==[exports[n] for n in names] and
                     all(any(a<=v-module['Base']<b for a,b in code) for v in module['Exports']),'Exact loaded exports')
        previous=applied;last=m['Start']
        for case,sample,side in schedule(index,checking):
            c=rows[case];r=struct.unpack('<4i4q2I',exact(f,56));ci,si,ki,calls,start,finish,tc,pc,first,endcpu=r
            need((ci,si,ki,calls)==(case,sample,side,128 if checking else c['calls']),'Entire schedule and budget')
            need(last<=start<=finish<=launch['qpc_after'] and (checking or start<finish) and first==endcpu==2,'Pinned ordered window')
            need(struct.unpack('<IiI',exact(f,12))==(1,c['expected'],calls) and struct.unpack('<8i',exact(f,32))==(0x5A5A5A5A,)*8,'Every actual output and all guards')
            before,after=obj(f),obj(f);snapshot(before,original,previous,launch,profile,applied);snapshot(after,original,before,launch,profile,applied)
            need(last<=before['qpc'][0]<=before['qpc'][1]<=start<=finish<=after['qpc'][0],'Observations bracket QPC window')
            thread=sum(after['thread_times'][i]-before['thread_times'][i] for i in [2,3]);process=sum(after['process_times'][i]-before['process_times'][i] for i in [2,3])
            need((tc,pc)==(thread,process),'Raw CPU deltas');wall=(finish-start)*1000/m['Frequency']
            records.append(dict(case=case,sample=sample,side=side,calls=calls,wall_ms=wall,
                observation_ms=(after['qpc'][1]-before['qpc'][0])*1000/m['Frequency'],thread_ticks=thread,process_ticks=process,
                signed_wall_minus_thread_ms=wall-thread/10000,raw_cycle_delta=after['cycles']-before['cycles']))
            times[case,sample,side]=(finish-start)/m['Frequency'];total+=calls;previous=after;last=finish
        need(exact(f,8)==b'ENDR0294','Success footer');count,finish,mask=struct.unpack('<IqQ',exact(f,20));restored=obj(f)
        snapshot(restored,original,previous,launch)
        need(count==len(times) and mask==m['PreviousAffinity'] and last<=restored['qpc'][0]<=restored['qpc'][1]<=finish<=launch['qpc_after'] and
             restored['settings']==original['settings'] and not f.read(1),'Complete EOF and actual restoration')
    need(saved['rows']==records and saved['windows']==len(records) and saved['results']==total and saved['identity']==list(ident) and
         saved['snapshots']==2*len(records)+3,'Entire reported raw-window reconstruction')
    return times,ident


def interval(logs):
    # Enumerate nondecreasing ordered resamples; multinomial multiplicity retains
    # all7^7 ordered samples, using a construction independent of the timing tool.
    distribution=[]
    for indices in itertools.combinations_with_replacement(range(7),7):
        counts=[indices.count(i) for i in range(7)];weight=5040//math.prod(math.factorial(n) for n in counts)
        distribution.append((math.exp(sum(counts[i]*logs[i] for i in range(7))/7),weight))
    need(len(distribution)==1716 and sum(n for _,n in distribution)==823543,'Exact resample mass')
    distribution.sort();tail=.05/732;limits=[math.floor(tail*823543),math.ceil((1-tail)*823543)-1];out=[]
    for limit in limits:
        count=0
        for v,n in distribution:
            count+=n
            if count>limit:out.append(v);break
    return math.exp(statistics.mean(logs)),*out


def audit(folder,pin):
    inventory(folder,pin);plan=read(folder/'plan.json');report=read(folder/'report.json');rows=read(folder/'prepared/cases.json')
    need(plan['phase'] in ['preflight','time'] and plan['policy']['format']=='SEQR0294' and
         plan['policy']['processes']==7 and plan['policy']['samples']==12 and plan['policy']['warmups']==2,'Fixed native protocol')
    need(plan['policy']['cases']==60 and plan['policy']['endpoints_per_family']==61 and plan['policy']['comparison_families']==6,'Fixed366endpoints')
    inventory(folder/'prepared',plan['prepared_sha256'])
    need(len(rows)==60 and len({c['name'] for c in rows})==60,'All case identities')
    expected=cases()
    need(rows==expected,'All independent task identities,formulas and fixed budgets')
    payload=struct.pack('<i',60)+b''.join(struct.pack('<5i',*[c[k] for k in ['export','count','seed','calls','expected']]) for c in expected)
    need(payload==(folder/'prepared/inputs/inputs.bin').read_bytes(),'Exact full binary input')
    checking=[(i,p) for i in range(7) for p in (['normal','guarded'] if i%2==0 else ['guarded','normal'])] if plan['phase']=='preflight' else [(i,'guarded') for i in range(7)]
    identities=set()
    for (i,p),saved in zip(checking,report['checks']):
        _,identity=binary(folder,f'check-{i}-{p}.bin',i,p,True,rows,saved);need(identity not in identities,'Fresh independent process');identities.add(identity)
    need(len(checking)==len(report['checks']),'Complete checking inventory')
    need(report['check_windows']==len(checking)*720 and report['check_results']==len(checking)*720*128 and
         report['check_processes']==len(checking) and report['all_settings_restored'],'Complete reported check totals')
    if plan['phase']=='preflight':return dict(phase='preflight',processes=len(checking),windows=len(checking)*720)
    prior=audit(folder/'preflight',plan['preflight_sha256']);need(prior['phase']=='preflight','Preflight prerequisite')
    need(set(report['families'])=={'parent-aa','candidate-aa','rust-aa','candidate/parent','candidate/rust','parent/rust'},'Exactly six statistical families')
    processes=[];short=[]
    for i,saved in enumerate(report['processes']):
        p,identity=binary(folder,f'time-{i}.bin',i,'guarded',False,rows,saved);need(identity not in identities,'Fresh formal process');identities.add(identity);processes.append(p)
        short += [(i,k) for k,v in p.items() if v<.001]
    need(report['windows']==7*4320 and report['snapshots']==7*(2*4320+3) and
         report['results']==sum(c['calls'] for c in rows)*12*6*7,'Complete formal totals')
    need(len(processes)==7,'Seven formal processes');comparisons={'parent-aa':(1,0),'candidate-aa':(3,2),'rust-aa':(5,4),'candidate/parent':(2,0),'candidate/rust':(2,4),'parent/rust':(0,4)}
    aa=[];regressions=[];big={};aggregate={}
    for name,(num,den) in comparisons.items():
        matrix=[]
        for p in processes:
            matrix.append([statistics.median([statistics.mean([math.log(p[c,s,num])-math.log(p[c,s,den]) for s in [2*j,2*j+1]]) for j in range(6)]) for c in range(60)])
        logs=[[p[c] for p in matrix] for c in range(60)]+[[statistics.mean(p) for p in matrix]]
        family=report['families'][name]
        need(len(family['cases'])==60 and [r['name'] for r in family['cases']]==[r['name'] for r in rows],'All named statistical endpoints')
        expected=family['cases']+[family['all']];big[name]=[]
        for ci,(values,saved) in enumerate(zip(logs,expected)):
            ratio,lower,upper=interval(values)
            need(len(saved['process_logs'])==7 and all(math.isclose(a,b,rel_tol=1e-13,abs_tol=1e-15) for a,b in zip(values,saved['process_logs'])) and
                 all(math.isclose(a,saved[k],rel_tol=1e-13,abs_tol=1e-15) for a,k in zip([ratio,lower,upper],['ratio','lower','upper'])),'Independent paired statistics and weighted intervals')
            if name.endswith('-aa') and (lower<1/1.03 or upper>1.03):aa.append((name,ci))
            if name=='candidate/parent' and ci<60 and upper>1.05:regressions.append(ci)
            if name.endswith('/rust') and ci<60 and upper>1.25:big[name].append(ci)
            if ci==60:aggregate[name]=(ratio,lower,upper)
    qualified=not aa and not short;rust_gate=aggregate['candidate/rust'][2]<=1.10;parent_gate=aggregate['candidate/parent'][2]<=1 and not regressions
    v=report['verdict'];need((v['qualified'],v['diagnostic_rust_gate'],v['diagnostic_parent_gate'],v['candidate_gate'])==
         (qualified,rust_gate,parent_gate,qualified and rust_gate and parent_gate) and len(aa)==len(v['aa_failed']) and len(short)==len(v['short_windows']) and
         [rows[i]['name'] for i in regressions]==[r['name'] for r in v['parent_regressions']] and not v['adopted'],'All qualification and protection decisions')
    need([(name,rows[ci]['name'] if ci<60 else 'all') for name,ci in aa]==
         [(row['comparison'],row['name']) for row in v['aa_failed']],'All named qualification failures')
    need([(i,rows[key[0]]['name'],key[1],['parent-a','parent-b','candidate-a','candidate-b','rust-a','rust-b'][key[2]]) for i,key in short]==
         [(r['process'],r['name'],r['sample'],r['side']) for r in v['short_windows']],'All named short windows')
    for name in ['parent/rust','candidate/rust']:need([rows[i]['name'] for i in big[name]]==[r['name'] for r in v['rust_case_exceedances'][name]],'All large Rust ratios disclosed')
    return dict(phase='time',processes=7,windows=7*4320,endpoints=366,qualified=qualified,aa_failed=len(aa),short_windows=len(short),
                parent_regressions=len(regressions),candidate_gate=v['candidate_gate'],aggregate=aggregate)


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('folder',type=Path);p.add_argument('--manifest-sha256',required=True);a=p.parse_args()
    print(json.dumps(audit(a.folder.resolve(),a.manifest_sha256),ensure_ascii=False,indent=2))
