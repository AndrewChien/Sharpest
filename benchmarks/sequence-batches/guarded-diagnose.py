"""Offline SCANB273 diagnostics; preserves the original failed runtime gate."""
import argparse,math,shutil,statistics,struct,sys
from pathlib import Path
sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
import study as S
M=S.load('guarded_diagnostic_timing',HERE/'guarded-timing.py')
D=S.load('guarded_diagnostic_base',HERE/'diagnose.py')
G,T=M.G,M.T
require,sha,read,save=S.require,S.sha,S.read,S.save
CROSS=['scalar-candidate/parent','batch-candidate/internal']
EXTRA=[G.PREFIX+n for n in ['guarded-diagnose.py','test_guarded_diagnose.py','diagnose.py','test_diagnose.py','cleanup.py']]


def comparisons(kind='thread'):
    G.source_names(kind)
    return CROSS+(['batch-candidate/parent'] if kind=='guard-store' else [])


def raw_rows(path,index,parsed):
    """Recover positions only after the complete canonical stream validation."""
    rows=[]
    with path.open('rb') as f:
        require(G.exact(f,8)==b'SCANB273','Diagnostic observed format');meta=G.object_record(f)
        require(parsed['index']==index and parsed['identity']==[meta['PID'],meta['Creation']] and
                parsed['profile']=='guarded' and parsed['settings_restored'] and not meta['Testing'],
                'Same validated formal process')
        require(parsed['windows']==len(parsed['rows'])==9216,'Complete validated formal population')
        for ordinal,wanted in enumerate(T.sequence(index)):
            case,sample,mode,side,calls,start,end,thread,process,first,last=T.ROW.unpack(G.exact(f,T.ROW.size));c=S.cases()[wanted[0]]
            require((case,sample,mode,side)==wanted and calls==c['calls'],'Exact diagnostic inventory')
            require(struct.unpack('<I',G.exact(f,4))[0]==1 and struct.unpack('<iI',G.exact(f,8))==(c['expected'],calls),'Every diagnostic result')
            require(struct.unpack('<8i',G.exact(f,32))==(0x5A5A5A5A,)*8,'Every diagnostic guard')
            before,after=G.object_record(f),G.object_record(f)
            row=dict(case=case,sample=sample,mode=mode,side=side,calls=calls,
                **G.accounting(start,end,before,after,meta['Frequency']),seconds=(end-start)/meta['Frequency'])
            require(row==parsed['rows'][ordinal] and start<end and first==last==2 and
                    (thread,process)==(row['thread_ticks'],row['process_ticks']),'Exact validated clocks and accounting')
            rows.append(dict(row,process=index,ordinal=ordinal,name=c['name'],role=side,position=ordinal%8,
                begin_qpc=start,end_qpc=end,thread_ms=thread/10000,process_ms=process/10000,
                before_qpc=before['qpc'],after_qpc=after['qpc']))
        require(G.exact(f,8)==b'ENDSB273','Diagnostic observed footer')
        count,finish,mask=struct.unpack('<IqQ',G.exact(f,20));restored=G.object_record(f)
        require(count==len(rows) and restored['qpc'][1]<=finish and mask==meta['PreviousAffinity'] and
                restored['settings']==meta['Execution']['Original']['settings'] and not f.read(1),'Diagnostic restoration and EOF')
    return dict(index=index,meta=meta,rows=rows)


def reference(row):
    return {k:row[k] for k in ['process','ordinal','sample','mode','role','position','begin_qpc','end_qpc',
        'seconds','wall_ms','thread_ticks','process_ticks','signed_wall_minus_thread_ms','raw_cycle_delta','before_qpc','after_qpc']}


def comparison_cell(rows,comparison,kind='thread'):
    """Keep the exact original statistic and its central raw-window references."""
    require(comparison in comparisons(kind),'Declared diagnostic comparison')
    nm,ns,dm,ds=T.COMPARISONS[comparison]
    require(nm==dm and len(rows)==32 and len({(r['process'],r['case']) for r in rows})==1,'Complete cross-implementation cell')
    indexed={(r['sample'],r['mode'],r['role']):r for r in rows}
    require(set(indexed)=={(s,m,r) for s in range(16) for m,r in [(nm,ns),(dm,ds)]},'Every original comparison window')
    mirrors=[]
    for j in range(8):
        n0,d0,n1,d1=[indexed[s,m,r] for s,m,r in [(2*j,nm,ns),(2*j,dm,ds),(2*j+1,nm,ns),(2*j+1,dm,ds)]]
        require(n0['position']+n1['position']==d0['position']+d1['position']==7 and
                (n0['ordinal']<d0['ordinal'])!=(n1['ordinal']<d1['ordinal']),'Exact original comparison mirror')
        log=(math.log(n0['seconds'])-math.log(d0['seconds'])+math.log(n1['seconds'])-math.log(d1['seconds']))/2
        mirrors.append(dict(pair=j,log_ratio=log,ratio=math.exp(log),
            first=dict(numerator=reference(n0),denominator=reference(d0)),
            second=dict(numerator=reference(n1),denominator=reference(d1))))
    middle=sorted(mirrors,key=lambda r:(r['log_ratio'],r['pair']))[3:5]
    log=statistics.median(r['log_ratio'] for r in mirrors)
    return dict(process=rows[0]['process'],case=rows[0]['case'],comparison=comparison,log_ratio=log,ratio=math.exp(log),
        central_mirror_pairs=[r['pair'] for r in middle],central_pairs=middle,mirrors=mirrors)


def summarize(processes,original):
    report=D.summarize(processes,original);kind=original['policy'].get('candidate_kind','thread');cross={}
    for p in processes:
        for comparison in comparisons(kind):
            nm,ns,dm,ds=T.COMPARISONS[comparison]
            for case,c in enumerate(S.cases()):
                rows=[r for r in p['rows'] if r['case']==case and (r['mode'],r['role']) in [(nm,ns),(dm,ds)]]
                cell=comparison_cell(rows,comparison,kind)
                require(cell['log_ratio']==original['families'][comparison]['cases'][case]['process_logs'][p['index']],
                        'Exact original cross-implementation process statistic')
                cross[f"{p['index']}/{comparison}/{c['name']}"]=cell
    require(len(cross)==len(comparisons(kind))*36*7,'All declared diagnostic families, cases and processes')
    rows=[r for p in processes for r in p['rows']]
    report.update(format='SCANB273',cross_comparison_cells=cross,
        guarded_observations=dict(snapshots=original['timed_snapshots'],all_settings_restored=original['all_settings_restored'],
            raw_cycles=D.distribution([r['raw_cycle_delta'] for r in rows]),observation_ms=D.distribution([r['observation_ms'] for r in rows])),
        limitations='In-task priority/boost/group-affinity snapshots and raw cycle counters are retained and canonically checked. '
            'Snapshots bracket wider intervals than QPC and do not prove uninterrupted execution or identify scheduler/frequency/cache/allocator causes. '
            'No cycle/time conversion, outlier removal, clock correction, new sampling, alternative gates or native execution. '
            'Central pair references explain the original statistic, not causality. Compiler/resource/full-language checks are not rerun; '
            'no Rust/GC/runtime/memory/build-speed acceptance.')
    if kind!='thread':report['candidate_kind']=kind
    return report


def analyze(batch,digest):
    D.pin(batch,digest)
    for name in ['guarded.py','candidate-timing.py','timing.py','study.py']:
        require(sha(HERE/name)==sha(batch/'source'/G.PREFIX/name),'Exact original canonical readers')
    # analyze/prepared/parse only read existing records, PE files and manifests.
    # Do not call any prepare/run/invoke/compiler/resource entry point.
    original=M.verify(batch,digest);recorded=Path(read(batch/'plan.json')['recorded_directory']);processes=[]
    for index in range(7):
        path=batch/f'{index}.bin';launch=read(path.with_suffix('.launch.json'))
        parsed=G.parse(path,launch,recorded,index,'guarded',False,output_name=path.name)
        processes.append(raw_rows(path,index,parsed))
    report=summarize(processes,original)
    report.update(batch_manifest_sha256=digest,canonical_report_sha256=sha(batch/'report.json'))
    D.pin(batch,digest);return report


def sources(kind='thread'):return sorted(set(G.source_names(kind)+M.EXTRA+EXTRA))


def run(batch,output,digest):
    report=analyze(batch,digest);kind=report.get('candidate_kind','thread');output.mkdir(parents=True,exist_ok=False)
    for name in sources(kind):
        src=S.ROOT/name
        if name==G.HELPER:src=batch/'source'/name
        dest=output/'source'/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(src,dest)
    origin=dict(batch=str(batch),batch_manifest_sha256=digest,sources=G.source_map(output/'source'))
    if kind!='thread':origin['candidate_kind']=kind
    save(output/'origin.json',origin)
    save(output/'report.json',report);save(output/'manifest.json',S.inventory(output))


def verify(output):
    S.check_inventory(output);origin=read(output/'origin.json');kind=origin.get('candidate_kind','thread')
    require(kind==read(Path(origin['batch'])/'plan.json')['policy'].get('candidate_kind','thread'),'Original frozen diagnostic candidate kind')
    require(set(origin['sources'])==set(sources(kind)) and origin['sources']==G.source_map(output/'source'),'Complete frozen diagnostic sources')
    for name in sources(kind):
        if name!=G.HELPER:require(sha(S.ROOT/name)==origin['sources'][name],'Exact current diagnostic sources')
    report=analyze(Path(origin['batch']),origin['batch_manifest_sha256'])
    require(report==read(output/'report.json'),'Every diagnostic value exactly reproduced');S.check_inventory(output);return report


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('action',choices=['run','verify']);p.add_argument('paths',nargs='+',type=Path)
    p.add_argument('--manifest-sha256');a=p.parse_args();paths=[v.resolve() for v in a.paths]
    if a.action=='run':
        require(len(paths)==2 and a.manifest_sha256,'run <frozen-batch> <new-output> --manifest-sha256 <batch-digest>');run(*paths,a.manifest_sha256)
    else:
        require(len(paths)==1,'verify <diagnostic-output>');r=verify(paths[0]);print('Verified',r['exact_original_endpoints'],'endpoints;',len(r['cross_comparison_cells']),'cross cells;',sha(paths[0]/'report.json'))
