"""Offline eight-role scan diagnostics. Never runs native code or grants qualification."""
import argparse,collections,importlib.util,json,math,shutil,statistics,struct,sys
from pathlib import Path
sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
spec=importlib.util.spec_from_file_location('scan_candidate_protocol',HERE/'candidate-timing.py');T=importlib.util.module_from_spec(spec);spec.loader.exec_module(T)
S=T.S
require,sha,read,save=S.require,S.sha,S.read,S.save


def distribution(values):
    values=sorted(values);require(values and all(math.isfinite(v) for v in values),'Nonempty finite distribution')
    # Nearest-rank descriptive quantiles; median is the ordinary central mean.
    return dict(count=len(values),minimum=values[0],median=statistics.median(values),
        p95=values[math.ceil(.95*len(values))-1],p99=values[math.ceil(.99*len(values))-1],maximum=values[-1])


def accounting(rows):
    require(rows,'Nonempty window group')
    return dict(windows=len(rows),wall_ms=sum(r['wall_ms'] for r in rows),thread_ms=sum(r['thread_ms'] for r in rows),
        process_ms=sum(r['process_ms'] for r in rows),signed_wall_minus_thread_ms=sum(r['signed_wall_minus_thread_ms'] for r in rows),
        negative_wall_minus_thread=sum(r['signed_wall_minus_thread_ms']<0 for r in rows),
        thread_filetime_gcd=math.gcd(*(r['thread_ticks'] for r in rows)),process_filetime_gcd=math.gcd(*(r['process_ticks'] for r in rows)),
        wall_distribution_ms=distribution([r['wall_ms'] for r in rows]),
        signed_difference_distribution_ms=distribution([r['signed_wall_minus_thread_ms'] for r in rows]))


def raw_rows(path,index,parsed):
    """Extract accounting only after the canonical parser has validated a stream."""
    def exact(f,n):
        data=f.read(n);require(len(data)==n,'Complete diagnostic binary field');return data
    rows=[]
    with path.open('rb') as f:
        require(exact(f,8)==b'SCANB271','Diagnostic format');size=struct.unpack('<I',exact(f,4))[0]
        require(0<size<100000,'Bounded diagnostic metadata');meta=json.loads(exact(f,size));require(meta==parsed['meta'],'Same independently validated metadata')
        for ordinal,wanted in enumerate(T.sequence(index)):
            case,sample,mode,role,calls,start,end,thread,process,first,last=T.ROW.unpack(exact(f,T.ROW.size))
            require((case,sample,mode,role)==wanted,'Diagnostic exact order');c=S.cases()[case]
            require(calls==c['calls'],'Diagnostic exact budget')
            seconds=(end-start)/meta['Frequency'];require(seconds==parsed['times'][wanted] and seconds>0 and min(thread,process)>=0 and first==last==2,'Diagnostic validated clocks')
            count=struct.unpack('<I',exact(f,4))[0];require(count==1,'Diagnostic canonical actual result stream')
            require(struct.unpack('<iI',exact(f,8))==(c['expected'],calls),'Diagnostic every result')
            require(struct.unpack('<8i',exact(f,32))==(0x5A5A5A5A,)*8,'Diagnostic every guard')
            rows.append(dict(process=index,ordinal=ordinal,case=case,name=c['name'],sample=sample,mode=mode,role=role,
                position=ordinal%8,begin_qpc=start,end_qpc=end,seconds=seconds,wall_ms=seconds*1000,
                thread_ticks=thread,process_ticks=process,thread_ms=thread/10000,process_ms=process/10000,
                signed_wall_minus_thread_ms=seconds*1000-thread/10000))
        require(exact(f,8)==b'ENDSB271','Diagnostic footer');count,finish,restored=struct.unpack('<IqQ',exact(f,20))
        require(count==len(rows)==len(parsed['times']) and rows[-1]['end_qpc']<=finish and restored==meta['PreviousAffinity'] and not f.read(1),'Diagnostic complete stream')
    return rows


def pair(a,b,frequency):
    require((a['process'],a['case'],a['sample'],a['mode'])==(b['process'],b['case'],b['sample'],b['mode']) and b['role']==a['role']+1 and a['role']%2==0,'Same A/A stratum')
    require(0<frequency and a['ordinal']!=b['ordinal'] and a['position']!=b['position'],'Distinct positive-clock A/A windows')
    early,late=sorted([a,b],key=lambda r:r['ordinal']);order=1 if b is late else -1
    require(early['end_qpc']<=late['begin_qpc'],'Nonoverlapping A/A windows')
    log=math.log(b['seconds'])-math.log(a['seconds'])
    return dict(sample=a['sample'],a_ordinal=a['ordinal'],b_ordinal=b['ordinal'],a_position=a['position'],b_position=b['position'],
        slot_gap=abs(a['position']-b['position']),b_after_a=order==1,log_b_over_a=log,log_late_over_early=log*order,
        start_gap_ms=(late['begin_qpc']-early['begin_qpc'])*1000/frequency,
        between_pair_windows_ms=(late['begin_qpc']-early['end_qpc'])*1000/frequency,
        a_wall_ms=a['wall_ms'],b_wall_ms=b['wall_ms'],a_thread_ms=a['thread_ms'],b_thread_ms=b['thread_ms'])


def cell(rows,frequency):
    require(len(rows)==32 and len({(r['process'],r['case'],r['mode'],r['role']//2) for r in rows})==1,'One complete process/case/mode/module cell')
    indexed={(r['sample'],r['role']%2):r for r in rows}
    require(set(indexed)=={(s,r) for s in range(16) for r in range(2)},'All sixteen A/A pairs')
    pairs=[pair(indexed[s,0],indexed[s,1],frequency) for s in range(16)];mirrors=[]
    for j in range(8):
        first,second=pairs[2*j:2*j+2]
        require(first['b_after_a']!=second['b_after_a'] and first['a_position']+second['a_position']==7 and first['b_position']+second['b_position']==7,'Exact A/A position reversal')
        # Keep the original expression's floating-point evaluation order.
        log=(math.log(indexed[2*j,1]['seconds'])-math.log(indexed[2*j,0]['seconds'])+
            math.log(indexed[2*j+1,1]['seconds'])-math.log(indexed[2*j+1,0]['seconds']))/2
        mirrors.append(dict(pair=j,log_b_over_a=log,ratio_b_over_a=math.exp(log),first=first,second=second))
    ordered=sorted(mirrors,key=lambda r:(r['log_b_over_a'],r['pair']));middle=ordered[3:5]
    log=statistics.median(r['log_b_over_a'] for r in mirrors);r=rows[0]
    return dict(process=r['process'],case=r['case'],name=r['name'],mode=r['mode'],module=r['role']//2,
        log_b_over_a=log,ratio_b_over_a=math.exp(log),central_mirror_pairs=[m['pair'] for m in middle],
        central_pairs=middle,mirror_logs=[m['log_b_over_a'] for m in mirrors]),pairs


def endpoint_cells(comparison,name):
    mode=0 if comparison.startswith('scalar-') else 1
    module=T.MODULES.index(comparison.split('-')[1]);cases=range(36) if name=='all' else [next(i for i,c in enumerate(S.cases()) if c['name']==name)]
    return [f'{i}/{case}/{mode}/{module}' for i in range(7) for case in cases]


def failure_lengths(failed):
    lengths={c['name']:c['length'] for c in S.cases()}
    require(all(r['name']=='all' or r['name'] in lengths for r in failed),'Known original failure endpoints')
    return collections.Counter(lengths[r['name']] for r in failed if r['name']!='all')


def summarize(processes,original):
    all_rows=[r for p in processes for r in p['rows']];cells={};pairs=[];between=[];positions=collections.defaultdict(list);case_groups=collections.defaultdict(list)
    for p in processes:
        groups=collections.defaultdict(list)
        for r in p['rows']:groups[r['case'],r['mode'],r['role']//2].append(r);case_groups[r['case'],r['mode']].append(r)
        for (case,mode,module),rows in groups.items():
            result,own=cell(rows,p['meta']['Frequency']);key=f"{result['process']}/{case}/{mode}/{module}";cells[key]=result
            comparison=['scalar','batch'][mode]+'-'+T.MODULES[module]+'-aa'
            require(result['log_b_over_a']==original['families'][comparison]['cases'][case]['process_logs'][p['index']],'Every original process A/A statistic unchanged')
            baseline=statistics.median(r['wall_ms'] for r in rows)
            for r in rows:positions[mode,r['position']].append(r['wall_ms']/baseline)
            pairs.extend(dict(process=p['index'],case=case,name=S.cases()[case]['name'],mode=mode,module=module,**item) for item in own)
        between.extend((b['begin_qpc']-a['end_qpc'])*1000/p['meta']['Frequency'] for a,b in zip(p['rows'],p['rows'][1:]))
    require(len(cells)==2016 and len(pairs)==32256 and len(all_rows)==64512,'All unfiltered formal cells/pairs/windows')
    slot_groups=[]
    for mode in range(2):
        for distance in range(1,8):
            rows=[r for r in pairs if r['mode']==mode and r['slot_gap']==distance]
            slot_groups.append(dict(mode=mode,slot_gap=distance,absolute_log_difference=distribution([abs(r['log_b_over_a']) for r in rows]),
                start_gap_ms=distribution([r['start_gap_ms'] for r in rows])))
    failed=original['qualification']['aa_failed'];by_length=[];length_failures=failure_lengths(failed)
    for n in [0,1,7,17,257,4096]:
        rows=[r for r in all_rows if S.cases()[r['case']]['length']==n]
        by_length.append(dict(length=n,aa_failed=length_failures[n],**accounting(rows)))
    require(sum(row['aa_failed'] for row in by_length)==sum(r['name']!='all' for r in failed),'All original per-case AA failures classified; aggregate retained separately')
    return dict(kind='offline-diagnostic-only',eligible=False,adopted=False,new_sampling=False,performance_acceptance=False,
        original_qualification=original['qualification'],original_candidate_runtime_gate=original['candidate_runtime_gate'],
        original_parent_case_regressions=original['parent_case_regressions'],original_rust_outliers=original['rust_over_1_25'],
        original_logical_results=original['logical_results'],original_precheck_windows=original['check_windows'],original_precheck_results=original['check_results'],
        exact_original_endpoints=len(T.COMPARISONS)*37,exact_original_process_aa_statistics=len(cells),
        process_accounting=[dict(index=p['index'],pid=p['meta']['PID'],creation=p['meta']['Creation'],**accounting(p['rows'])) for p in processes],
        all_accounting=accounting(all_rows),length_accounting=by_length,
        case_mode_accounting=[dict(case=c,name=S.cases()[c]['name'],mode=m,**accounting(rows)) for (c,m),rows in sorted(case_groups.items())],
        window_gaps_ms=distribution(between),aa_start_gaps_ms=distribution([r['start_gap_ms'] for r in pairs]),
        between_aa_windows_ms=distribution([r['between_pair_windows_ms'] for r in pairs]),
        role_position_ratios=[dict(mode=m,position=pos,within_process_case_mode_module_median_ratio=distribution(v)) for (m,pos),v in sorted(positions.items())],
        aa_slot_gaps=slot_groups,aa_cells=cells,
        failed_endpoint_cells=[dict(**r,cells=endpoint_cells(r['comparison'],r['name'])) for r in failed],
        largest_windows=sorted(all_rows,key=lambda r:(-r['wall_ms'],r['process'],r['ordinal']))[:20],
        largest_raw_aa_differences=sorted(pairs,key=lambda r:(-abs(r['log_b_over_a']),r['process'],r['a_ordinal']))[:20],
        descriptive_rules='All formal windows and signed CPU differences retained. Nearest-rank p95/p99; ordinary median. Central two of eight mirror pairs chosen by (log,pair-index), ties are references, not unique causal contributors. Slot/position summaries and within-stratum normalization are descriptive associations only. No outlier removal, wall correction, CPU-derived off-CPU time, resampling, alternative qualification or causal attribution.',
        limitations='Original records lack in-task priority/boost/group-affinity readbacks, bracketed cycle counters and scheduling events. Beginning/ending CPU2 alone does not prove uninterrupted execution. CPU FILETIME units and observed effective steps differ; APIs bracket a wider interval than QPC. Native code/compiler/resource checks are not reexecuted. No Rust/GC/runtime/memory/build-speed acceptance.')


def pin(folder,digest):
    require(len(digest)==64 and all(c in '0123456789abcdef' for c in digest),'Explicit lowercase manifest SHA-256')
    require(sha(folder/'manifest.json')==digest,'Pinned diagnostic input manifest');S.check_inventory(folder)


def analyze(batch,report_folder,batch_sha,report_sha):
    pin(batch,batch_sha);pin(report_folder,report_sha)
    require(sha(HERE/'candidate-timing.py')==sha(report_folder/'source/candidate-timing.py'),'Exact canonical analysis source')
    if batch==report_folder:
        require(sha(HERE/'candidate-timing.py')==sha(batch/'source/candidate-timing.py'),'Original successful analysis source')
    else:
        T.replay_contract(batch);replay=read(report_folder/'replay.json')
        require(Path(replay['recorded_directory'])==batch and replay['recorded_manifest_sha256']==batch_sha,'Exact corrected-report association')
    for name in ['timing.py','study.py','cleanup.py']:
        require(sha(HERE/name)==sha(report_folder/'source'/name)==sha(batch/'source'/name),'Frozen offline verifier dependencies')
    # T.analyze only reads PE/records and calculates statistics. Deliberately do
    # not call T.verify[_replay]/origins, which execute compiler/resource checks.
    original=T.analyze(batch);require(original==read(report_folder/'report.json'),'Every original endpoint/gate exactly recomputed offline')
    plan=read(batch/'plan.json');recorded=Path(plan['recorded_directory'])/'inputs';processes=[]
    for index in range(7):
        path=batch/f'{index}.bin';launch=read(path.with_suffix('.launch.json'));parsed=T.parse(path,launch,recorded,index)
        processes.append(dict(index=index,meta=parsed['meta'],rows=raw_rows(path,index,parsed)))
    report=summarize(processes,original)
    report.update(batch_manifest_sha256=batch_sha,canonical_manifest_sha256=report_sha,canonical_report_sha256=sha(report_folder/'report.json'))
    pin(batch,batch_sha);pin(report_folder,report_sha);return report


def run(batch,canonical,output,batch_sha,canonical_sha):
    report=analyze(batch,canonical,batch_sha,canonical_sha);output.mkdir(parents=True,exist_ok=False);source=output/'source';source.mkdir()
    for name in T.SOURCES+['diagnose.py','test_diagnose.py']:
        original=HERE/name
        if name in ['llvm-helper.py','image-helper.py']:original=canonical/'source'/name
        shutil.copy2(original,source/name)
    save(output/'origin.json',dict(batch=str(batch),canonical=str(canonical),batch_manifest_sha256=batch_sha,canonical_manifest_sha256=canonical_sha,
        source_sha256={p.name:sha(p) for p in source.iterdir()}))
    save(output/'report.json',report);save(output/'manifest.json',S.inventory(output))


def verify(output):
    S.check_inventory(output);origin=read(output/'origin.json');source=output/'source'
    require(set(origin['source_sha256'])==set(T.SOURCES+['diagnose.py','test_diagnose.py']) and origin['source_sha256']=={p.name:sha(p) for p in source.iterdir()},'Full diagnostic source identity')
    for name in ['diagnose.py','candidate-timing.py','timing.py','study.py']:
        require(sha(HERE/name)==sha(source/name),'Exact diagnostic replay verifier')
    report=analyze(Path(origin['batch']),Path(origin['canonical']),origin['batch_manifest_sha256'],origin['canonical_manifest_sha256'])
    require(report==read(output/'report.json'),'Every offline diagnostic exactly recomputed');return report


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify']);parser.add_argument('paths',nargs='+',type=Path)
    parser.add_argument('--batch-sha256');parser.add_argument('--canonical-sha256');args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='run':
        require(len(paths)==3 and args.batch_sha256 and args.canonical_sha256,'run <batch> <canonical> <new-output> --batch-sha256 <sha> --canonical-sha256 <sha>')
        run(*paths,args.batch_sha256,args.canonical_sha256)
    else:
        require(len(paths)==1,'verify <diagnostic-output>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
