"""Read-only ten-role diagnostics; preserve every original window and runtime gate."""
import argparse,collections,math,shutil,statistics,struct,sys
from pathlib import Path
sys.dont_write_bytecode=True
import study as S
HERE=Path(__file__).resolve().parent
M=S.load('section_diagnostic_protocol',HERE/'section-timing.py')
D=S.load('section_diagnostic_accounting',HERE/'diagnose.py')
G=M.G
require,sha,read,save=S.require,S.sha,S.read,S.save
CROSS=[path+'-candidate/'+ref for path in ['scalar','batch'] for ref in ['parent','layout','internal']]
EXTRA=[G.PREFIX+n for n in ['section-diagnose.py','test_section_diagnose.py','diagnose.py']]


def sources(kind):return sorted(set(M.source_names(kind)+EXTRA))


def raw_rows(path,index,parsed):
    """Recover raw positions only after complete canonical stream validation."""
    rows=[]
    with path.open('rb') as f:
        require(G.exact(f,8)==b'SCANB279','Diagnostic ten-role format');meta=G.object_record(f)
        require(parsed['index']==index and parsed['identity']==[meta['PID'],meta['Creation']] and
                parsed['profile']=='guarded' and parsed['settings_restored'] and not meta['Testing'],
                'Same validated formal process')
        require(parsed['windows']==len(parsed['rows'])==14400,'Complete validated formal population')
        for ordinal,wanted in enumerate(M.sequence(index)):
            case,sample,mode,side,calls,start,end,tc,pc,first,last=M.ROW.unpack(G.exact(f,M.ROW.size));c=S.cases()[wanted[0]]
            require((case,sample,mode,side)==wanted and calls==c['calls'],'Exact diagnostic order and budget')
            require(struct.unpack('<I',G.exact(f,4))[0]==1 and struct.unpack('<iI',G.exact(f,8))==(c['expected'],calls),'Every diagnostic result')
            require(struct.unpack('<8i',G.exact(f,32))==(0x5A5A5A5A,)*8,'Every diagnostic guard')
            before,after=G.object_record(f),G.object_record(f)
            row=dict(case=case,sample=sample,mode=mode,side=side,calls=calls,
                **G.accounting(start,end,before,after,meta['Frequency']),seconds=(end-start)/meta['Frequency'])
            require(row==parsed['rows'][ordinal] and start<end and first==last==2 and
                    (tc,pc)==(row['thread_ticks'],row['process_ticks']),'Exact validated clocks and accounting')
            rows.append(dict(row,process=index,ordinal=ordinal,name=c['name'],role=side,position=ordinal%10,
                begin_qpc=start,end_qpc=end,thread_ms=tc/10000,process_ms=pc/10000,
                before_qpc=before['qpc'],after_qpc=after['qpc']))
        require(G.exact(f,8)==b'ENDSB279','Diagnostic ten-role footer')
        count,finish,mask=struct.unpack('<IqQ',G.exact(f,20));restored=G.object_record(f)
        require(count==len(rows) and restored['qpc'][1]<=finish and mask==meta['PreviousAffinity'] and
                restored['settings']==meta['Execution']['Original']['settings'] and not f.read(1),'Diagnostic restoration and EOF')
    return dict(index=index,meta=meta,rows=rows)


def reference(row):
    return {k:row[k] for k in ['process','ordinal','sample','mode','role','position','begin_qpc','end_qpc',
        'seconds','wall_ms','thread_ticks','process_ticks','signed_wall_minus_thread_ms','raw_cycle_delta','before_qpc','after_qpc']}


def cell(rows,comparison):
    require(comparison in M.COMPARISONS,'Known original comparison')
    nm,ns,dm,ds=M.COMPARISONS[comparison]
    require(nm==dm and len(rows)==40 and len({(r['process'],r['case']) for r in rows})==1,'Complete same-mode diagnostic cell')
    indexed={(r['sample'],r['mode'],r['role']):r for r in rows}
    require(len(indexed)==40 and set(indexed)=={(s,m,r) for s in range(20) for m,r in [(nm,ns),(dm,ds)]},'Every original comparison window')
    mirrors=[]
    for j in range(10):
        n0,d0,n1,d1=[indexed[s,m,r] for s,m,r in [(2*j,nm,ns),(2*j,dm,ds),(2*j+1,nm,ns),(2*j+1,dm,ds)]]
        require(n0['position']+n1['position']==d0['position']+d1['position']==9 and
                (n0['ordinal']<d0['ordinal'])!=(n1['ordinal']<d1['ordinal']),'Exact original ten-role mirror')
        log=(math.log(n0['seconds'])-math.log(d0['seconds'])+math.log(n1['seconds'])-math.log(d1['seconds']))/2
        mirrors.append(dict(pair=j,log_ratio=log,ratio=math.exp(log),first=dict(numerator=reference(n0),denominator=reference(d0)),
            second=dict(numerator=reference(n1),denominator=reference(d1))))
    middle=sorted(mirrors,key=lambda r:(r['log_ratio'],r['pair']))[4:6];log=statistics.median(r['log_ratio'] for r in mirrors)
    return dict(process=rows[0]['process'],case=rows[0]['case'],comparison=comparison,log_ratio=log,ratio=math.exp(log),
        central_mirror_pairs=[r['pair'] for r in middle],central_pairs=middle,mirrors=mirrors)


def endpoint_cells(comparison,name):
    mode=0 if comparison.startswith('scalar-') else 1;module=M.MODULES.index(comparison.split('-')[1])
    cases=range(36) if name=='all' else [next(i for i,c in enumerate(S.cases()) if c['name']==name)]
    return [f'{i}/{case}/{mode}/{module}' for i in range(7) for case in cases]


def summarize(processes,original):
    aa={};cross={};pairs=[];rows=[r for p in processes for r in p['rows']];between=[]
    require([p['index'] for p in processes]==list(range(7)) and len(rows)==100800,'All seven formal processes and windows')
    names=[n for n in M.COMPARISONS if n.endswith('-aa')]+CROSS
    for p in processes:
        groups=collections.defaultdict(list)
        for r in p['rows']:groups[r['case'],r['mode'],r['role']].append(r)
        for comparison in names:
            nm,ns,dm,ds=M.COMPARISONS[comparison]
            for case,c in enumerate(S.cases()):
                own=groups[case,nm,ns]+groups[case,dm,ds];value=cell(own,comparison)
                require(value['log_ratio']==original['families'][comparison]['cases'][case]['process_logs'][p['index']],
                    'Exact original process statistic')
                if comparison.endswith('-aa'):
                    aa[f"{p['index']}/{case}/{nm}/{ds//2}"]=value
                    indexed={(r['sample'],r['role']):r for r in own}
                    pairs.extend(dict(process=p['index'],case=case,name=c['name'],mode=nm,module=ds//2,
                        **D.pair(indexed[s,ds],indexed[s,ns],p['meta']['Frequency'])) for s in range(20))
                else:cross[f"{p['index']}/{comparison}/{c['name']}"]=value
        between.extend((b['begin_qpc']-a['end_qpc'])*1000/p['meta']['Frequency'] for a,b in zip(p['rows'],p['rows'][1:]))
    require(len(aa)==2520 and len(pairs)==50400 and len(cross)==1512,'Complete A/A and six cross-implementation families')
    gaps=[]
    for mode in range(2):
        for distance in range(1,10):
            own=[r for r in pairs if r['mode']==mode and r['slot_gap']==distance]
            gaps.append(dict(mode=mode,slot_gap=distance,absolute_log_difference=D.distribution([abs(r['log_b_over_a']) for r in own]),
                start_gap_ms=D.distribution([r['start_gap_ms'] for r in own])))
    failed=original['qualification']['aa_failed'];lengths=collections.Counter(S.cases()[r['case']]['length'] for r in rows)
    return dict(kind='offline-ten-role-diagnostic-only',candidate_kind=original['policy'].get('candidate_kind','section'),
        eligible=False,adopted=False,new_sampling=False,performance_acceptance=False,
        original_qualification=original['qualification'],original_candidate_runtime_gate=original['candidate_runtime_gate'],
        original_parent_case_regressions=original['parent_case_regressions'],original_layout_case_regressions=original['layout_case_regressions'],
        original_rust_outliers=original['rust_over_1_25'],original_logical_results=original['logical_results'],
        exact_original_endpoints=len(M.COMPARISONS)*37,exact_original_process_aa_statistics=len(aa),aa_cells=aa,cross_comparison_cells=cross,
        failed_endpoint_cells=[dict(**r,cells=endpoint_cells(r['comparison'],r['name'])) for r in failed],
        failure_counts_by_family=dict(collections.Counter(r['comparison'] for r in failed)),
        failure_counts_by_length={str(n):v for n,v in sorted(D.failure_lengths(failed).items())},
        formal_windows_by_length={str(n):v for n,v in sorted(lengths.items())},
        process_accounting=[dict(index=p['index'],pid=p['meta']['PID'],creation=p['meta']['Creation'],**D.accounting(p['rows'])) for p in processes],
        all_accounting=D.accounting(rows),window_gaps_ms=D.distribution(between),aa_start_gaps_ms=D.distribution([r['start_gap_ms'] for r in pairs]),
        between_aa_windows_ms=D.distribution([r['between_pair_windows_ms'] for r in pairs]),aa_slot_gaps=gaps,
        raw_cycles=D.distribution([r['raw_cycle_delta'] for r in rows]),observation_ms=D.distribution([r['observation_ms'] for r in rows]),
        timed_snapshots=original['timed_snapshots'],all_settings_restored=original['all_settings_restored'],
        descriptive_rules='All original windows retained. Nearest-rank quantiles; ordinary medians. Central two of ten mirrored log ratios '
            'selected by (log,pair-index), not unique causal contributors. Every A/A pair and six complete cross families retain raw references.',
        limitations='No native execution, new sampling, outlier removal, wall/CPU/cycle correction, alternative gates or causal attribution. '
            'Wider CPU snapshots and active-setting readbacks do not prove uninterrupted execution or explain scheduler/frequency/cache/allocator causes. '
            'No new compiler, resource, full-language, Rust/GC speed, process memory or build-speed acceptance.')


def analyze(batch,digest):
    D.pin(batch,digest)
    for name in M.source_names(read(batch/'plan.json')['policy'].get('candidate_kind','section')):
        if name!=G.HELPER:require(sha(S.ROOT/name)==sha(batch/'prepared/source'/name),'Exact original canonical source')
    original=M.verify(batch,digest);recorded=Path(read(batch/'plan.json')['recorded_directory']);processes=[]
    for index in range(7):
        path=batch/f'{index}.bin';launch=read(path.with_suffix('.launch.json'))
        parsed=M.parse(path,launch,recorded,index,'guarded',False);processes.append(raw_rows(path,index,parsed))
    report=summarize(processes,original);report.update(batch_manifest_sha256=digest,canonical_report_sha256=sha(batch/'report.json'))
    D.pin(batch,digest);return report


def run(batch,output,digest):
    report=analyze(batch,digest);kind=report['candidate_kind'];output.mkdir(parents=True,exist_ok=False)
    for name in sources(kind):
        src=batch/'prepared/source'/name if name==G.HELPER else S.ROOT/name
        dest=output/'source'/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(src,dest)
    save(output/'origin.json',dict(batch=str(batch),batch_manifest_sha256=digest,candidate_kind=kind,sources=G.source_map(output/'source')))
    save(output/'report.json',report);save(output/'manifest.json',S.inventory(output));print('diagnostic_manifest_sha256',sha(output/'manifest.json'))


def verify(output,digest):
    D.pin(output,digest);origin=read(output/'origin.json');kind=origin['candidate_kind']
    require(kind==read(Path(origin['batch'])/'plan.json')['policy'].get('candidate_kind','section'),'Original frozen diagnostic candidate kind')
    require(set(origin['sources'])==set(sources(kind)) and origin['sources']==G.source_map(output/'source'),'Complete frozen diagnostic sources')
    for name in sources(kind):
        if name!=G.HELPER:require(sha(S.ROOT/name)==origin['sources'][name],'Exact current diagnostic sources')
    report=analyze(Path(origin['batch']),origin['batch_manifest_sha256'])
    require(report==read(output/'report.json'),'Every diagnostic value exactly reproduced');D.pin(output,digest);return report


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('action',choices=['run','verify']);p.add_argument('paths',nargs='+',type=Path)
    p.add_argument('--manifest-sha256',required=True);a=p.parse_args();paths=[v.resolve() for v in a.paths]
    if a.action=='run':
        require(len(paths)==2,'run <frozen-batch> <new-output> --manifest-sha256 <batch-digest>');run(*paths,a.manifest_sha256)
    else:
        require(len(paths)==1,'verify <diagnostic-output> --manifest-sha256 <diagnostic-digest>');r=verify(paths[0],a.manifest_sha256)
        print('Verified',r['exact_original_endpoints'],'original endpoints;',len(r['aa_cells']),'A/A cells;',len(r['cross_comparison_cells']),'cross cells;',sha(paths[0]/'report.json'))
