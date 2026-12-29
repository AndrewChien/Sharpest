"""One prospective guarded eight-role batch; old qualification and candidate gates unchanged."""
import argparse,datetime,importlib.util,json,math,os,shutil,statistics,sys
from pathlib import Path
sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
spec=importlib.util.spec_from_file_location('scan_guarded',HERE/'guarded.py');G=importlib.util.module_from_spec(spec);spec.loader.exec_module(G)
T,S,O=G.T,G.S,G.O
require,sha,read,save=G.require,G.sha,G.read,G.save
EXTRA=[G.PREFIX+n for n in ['guarded-timing.py','test_guarded_timing.py']]


def policy(kind='thread'):
    G.source_names(kind)
    value=dict(revision=1,profile='guarded',base=T.policy(),format='SCANB273',footer='ENDSB273',
        processes=7,checking='Seven fresh guarded check processes and one actual wrong-expected refusal before timing; same frozen carrier and DLL bytes as the pinned fourteen-process preflight with 42 passing companion controls.',
        qualification='All original eight A/A families and 1ms minimum windows; all 24 comparisons, original bootstrap and candidate/parent/two-Rust gates. No filtering, correction, adaptive budgets or retry.',
        observations='Every raw per-window execution snapshot validated by guarded.py. CPU covers a wider bracket; signed differences and cycles remain observations, never corrections or exclusion criteria.',
        acceptance='Runtime gate only. No automatic compiler adoption, whole-language, GC, whole-process memory or build-time acceptance; old failed protocols remain valid for their original batches.')
    if kind=='store':value['candidate_kind']='store'
    return value


def parser_contract(before,after):
    """The old preflight parser remains exact at its default check entry points."""
    if before==after:return
    changes=[
        ('def parse(path,launch,recorded,index,profile,checking=True,pe=None):','def parse(path,launch,recorded,index,profile,checking=True,pe=None,output_name=None):'),
        ("recorded/filename(index,profile),profile)","recorded/(output_name or filename(index,profile)),profile)"),
        ("            row=accounting(start,finish,before,after,meta['Frequency'])", "            row=accounting(start,finish,before,after,meta['Frequency'])\n            if not checking:row['seconds']=(finish-start)/meta['Frequency']"),
        ("def invoke(inputs,index,profile,path,negative=False):", "def invoke(inputs,index,profile,path,negative=False,mode='check'):"),
        ("args=arguments(inputs,index,'check',path,profile,negative);", "args=arguments(inputs,index,mode,path,profile,negative);")]
    for old,new in changes:
        require(before.count(old)==1,'Single declared parser extension');before=before.replace(old,new)
    require(before==after,'Only output filename, explicit mode and exact formal seconds extend the preflight parser')


def prepare(preflight,folder,digest):
    require(os.name=='nt','Native Windows timing');G.verify(preflight,digest)
    old=preflight/'prepared';origin=read(preflight/'plan.json');G.prepared(old,origin['prepared_sha256'],False)
    kind=read(old/'plan.json').get('candidate_kind','thread');names=G.source_names(kind)
    parser_contract((old/'source'/G.PREFIX/'guarded.py').read_text(encoding='utf-8'),(HERE/'guarded.py').read_text(encoding='utf-8'))
    for n in names:
        if n not in [G.HELPER,G.PREFIX+'guarded.py']:require(sha(S.ROOT/n)==sha(old/'source'/n),'Unchanged native carrier and protocol dependencies')
    folder.mkdir(parents=True,exist_ok=False);shutil.copytree(old,folder/'carrier');shutil.copytree(old/'source',folder/'source')
    for n in [G.PREFIX+'guarded.py']+EXTRA:shutil.copy2(S.ROOT/n,folder/'source'/n)
    save(folder/'plan.json',dict(policy=policy(kind),preflight=str(preflight),preflight_sha256=digest,
        carrier_sha256=origin['prepared_sha256'],sources=G.source_map(folder/'source'),
        input_sha256=T.T.input_inventory(old/'inputs'),schedules=[T.schedule_check(list(T.sequence(i))) for i in range(7)]))
    save(folder/'manifest.json',S.inventory(folder));prepared(folder,sha(folder/'manifest.json'))
    print('prepared_manifest_sha256',sha(folder/'manifest.json'),flush=True)


def prepared(folder,digest,match_current=True):
    O.pinned(folder,digest);plan=read(folder/'plan.json')
    kind=plan['policy'].get('candidate_kind','thread');names=G.source_names(kind)
    require(plan['policy']==policy(kind) and set(plan['sources'])==set(names+EXTRA) and
            plan['sources']==G.source_map(folder/'source'),'Complete frozen guarded timing protocol')
    if match_current:require(all(sha(S.ROOT/n)==plan['sources'][n] for n in names+EXTRA if n!=G.HELPER),'Exact current timing sources before execution')
    require(plan['schedules']==[T.schedule_check(list(T.sequence(i))) for i in range(7)],'Unchanged complete balanced schedules')
    G.prepared(folder/'carrier',plan['carrier_sha256'],False)
    require(kind==read(folder/'carrier/plan.json').get('candidate_kind','thread'),'Same preflighted compiler candidate kind')
    require(plan['input_sha256']==T.T.input_inventory(folder/'carrier/inputs'),'Exact preflighted native input products')
    parser_contract((folder/'carrier/source'/G.PREFIX/'guarded.py').read_text(encoding='utf-8'),(folder/'source'/G.PREFIX/'guarded.py').read_text(encoding='utf-8'))
    require(all(sha(folder/'source'/n)==sha(folder/'carrier/source'/n) for n in names if n!=G.PREFIX+'guarded.py'),'Original native source dependencies retained')
    G.verify(Path(plan['preflight']),plan['preflight_sha256'])
    require(read(Path(plan['preflight'])/'plan.json')['prepared_sha256']==plan['carrier_sha256'],'Linked actual passing preflight carrier')
    return plan


def run(preparation,folder,digest):
    plan=prepared(preparation,digest);folder.mkdir(parents=True,exist_ok=False)
    shutil.copytree(preparation/'carrier',folder/'prepared');shutil.copytree(preparation/'source',folder/'source')
    save(folder/'plan.json',dict(policy=plan['policy'],protocol_directory=str(preparation),protocol_sha256=digest,recorded_directory=str(folder)))
    inputs=folder/'prepared/inputs';T.T.snapshot(folder,'before.json')
    for index in range(7):
        path=folder/G.filename(index,'guarded');launch=G.invoke(inputs,index,'guarded',path);G.parse(path,launch,folder,index,'guarded')
        print('Completed guarded check',index,flush=True)
    G.invoke(inputs,0,'guarded',folder/'wrong.bin',True)
    negative(folder,folder,plan['input_sha256'])
    for index in range(7):
        path=folder/f'{index}.bin';launch=G.invoke(inputs,index,'guarded',path,mode='time')
        G.parse(path,launch,folder,index,'guarded',False,output_name=path.name)
        print('Completed guarded formal process',index,flush=True)
    T.T.snapshot(folder,'after.json');prepared(preparation,digest)
    save(folder/'report.json',analyze(folder));save(folder/'manifest.json',S.inventory(folder))
    print('batch_manifest_sha256',sha(folder/'manifest.json'),flush=True)


def negative(folder,recorded,inventory):
    path=folder/'wrong.bin';launch=read(path.with_suffix('.launch.json'))
    require(launch['command']==G.arguments(recorded/'prepared/inputs',0,'check',recorded/'wrong.bin','guarded',True) and
            launch['profile']=='guarded' and launch['index']==0 and launch['pid']>0 and launch['exit_code']!=0 and
            launch['inputs_before']==launch['inputs_after']==inventory,'Actual wrong-expected native control')
    require('Every logical result must match' in path.with_suffix('.log').read_text(encoding='utf-8',errors='replace') and
            path.exists() and not G.completed_suffix(path.read_bytes()),'Actual wrong result refused without completed footer')


def distribution(values):
    values=sorted(values);require(values and all(math.isfinite(v) for v in values),'Nonempty finite observations')
    return dict(minimum=values[0],median=statistics.median(values),p95=values[math.ceil(.95*len(values))-1],maximum=values[-1])


def summarize(processes,checks,kind='thread'):
    values=[{tuple(r[k] for k in ['case','sample','mode','side']):r['seconds'] for r in p['rows']} for p in processes]
    require(len(values)==7 and all(len(v)==len(processes[i]['rows'])==9216 and set(v)==set(T.sequence(i)) for i,v in enumerate(values)),'All complete formal windows enter statistics')
    rows=[r for p in processes for r in p['rows']]
    short=[dict(process=i,case=S.cases()[r['case']]['name'],sample=r['sample'],mode=r['mode'],side=T.SIDES[r['side']],ms=r['seconds']*1000) for i,p in enumerate(processes) for r in p['rows'] if r['seconds']*1000<1]
    families=T.summarize(values)
    return dict(policy=policy(kind),performance_acceptance=False,production_change=False,adopted=False,**T.gates(families,short),families=families,
        rust_over_1_25={path+'-'+name+'/'+ref:[r for r in families[path+'-'+name+'/'+ref]['cases'] if r['upper']>1.25] for path in ['scalar','batch'] for name in ['parent','candidate'] for ref in ['rust','internal']},
        timed_windows=len(rows),check_windows=sum(p['windows'] for p in checks),logical_results=sum(p['results'] for p in processes),check_results=sum(p['results'] for p in checks),
        timed_snapshots=sum(p['snapshots'] for p in processes),check_snapshots=sum(p['snapshots'] for p in checks),all_settings_restored=all(p['settings_restored'] for p in processes+checks),
        observed=dict(wall_ms=distribution([r['wall_ms'] for r in rows]),observation_ms=distribution([r['observation_ms'] for r in rows]),
            signed_wall_minus_thread_ms=distribution([r['signed_wall_minus_thread_ms'] for r in rows]),negative_wall_minus_thread=sum(r['signed_wall_minus_thread_ms']<0 for r in rows),
            thread_ticks_gcd=math.gcd(*(r['thread_ticks'] for r in rows)),process_ticks_gcd=math.gcd(*(r['process_ticks'] for r in rows)),
            raw_cycles=distribution([r['raw_cycle_delta'] for r in rows])),
        note='All actual windows and original gates retained. Qualification failure makes every runtime ratio diagnostic; settings and companion controls do not grant qualification. Full compiler/resource identity remains a separate prerequisite. No automatic adoption or whole-language acceptance.')


def analyze(folder):
    plan=read(folder/'plan.json');kind=plan['policy'].get('candidate_kind','thread');require(plan['policy']==policy(kind),'Premeasurement timing policy')
    protocol=Path(plan['protocol_directory']);origin=prepared(protocol,plan['protocol_sha256'],False);recorded=Path(plan['recorded_directory'])
    require(plan['policy']==origin['policy'],'Same frozen timing policy and compiler candidate')
    O.pinned(folder/'prepared',origin['carrier_sha256']);require(G.source_map(folder/'source')==origin['sources'],'Actual frozen timing reader source')
    inventory=T.T.input_inventory(folder/'prepared/inputs');require(inventory==origin['input_sha256'],'Exact actual inputs');negative(folder,recorded,inventory)
    refused=read(folder/'wrong.launch.json');refused_begin,refused_end=[datetime.datetime.fromisoformat(refused[k]) for k in ['started_utc','completed_utc']]
    checks=[];processes=[];identities=set();last=None
    for checking,collection in [(True,checks),(False,processes)]:
        for index in range(7):
            name=G.filename(index,'guarded') if checking else f'{index}.bin';path=folder/name;launch=read(path.with_suffix('.launch.json'))
            require(launch['inputs_before']==launch['inputs_after']==inventory,'Actual pre/post process input hashes')
            begin,end=[datetime.datetime.fromisoformat(launch[k]) for k in ['started_utc','completed_utc']]
            require(last is None or last<=begin,'Sequential actual check and formal process windows');last=end
            if not checking and index==0:
                prior=read((folder/G.filename(6,'guarded')).with_suffix('.launch.json'))
                require(datetime.datetime.fromisoformat(prior['completed_utc'])<=refused_begin<refused_end<=begin,'Wrong-expected control precedes formal sampling')
            parsed=G.parse(path,launch,recorded,index,'guarded',checking,output_name=name);identity=tuple(parsed['identity'])
            require(identity not in identities,'Independent actual native processes');identities.add(identity);collection.append(parsed)
    return summarize(processes,checks,kind)


def verify(folder,digest):
    O.pinned(folder,digest);report=analyze(folder);require(report==read(folder/'report.json'),'Complete frozen sample/statistic/gate replay');O.pinned(folder,digest);return report


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('action',choices=['prepare','run','verify']);p.add_argument('paths',nargs='+',type=Path);p.add_argument('--manifest-sha256',required=True);a=p.parse_args();paths=[v.resolve() for v in a.paths]
    if a.action=='prepare':require(len(paths)==2,'prepare <passing-preflight> <new-protocol> --manifest-sha256 <preflight-digest>');prepare(*paths,a.manifest_sha256)
    elif a.action=='run':require(len(paths)==2,'run <protocol> <new-batch> --manifest-sha256 <protocol-digest>');run(*paths,a.manifest_sha256)
    else:require(len(paths)==1,'verify <batch> --manifest-sha256 <batch-digest>');print(json.dumps(verify(paths[0],a.manifest_sha256),ensure_ascii=False,indent=2))
