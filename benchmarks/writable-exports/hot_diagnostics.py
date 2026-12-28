"""Read-only diagnostics for a complete, matching hot-reuse timing archive.

Usage: hot_diagnostics.py <batch-directory> > <report-outside-the-archive.json>
Runs the existing verifier first. Never launches a native process, filters samples,
changes an acceptance decision, or estimates time lost to preemption.
"""
import argparse,gzip,itertools,json,math,statistics,struct
from collections import Counter
from pathlib import Path
import hot_timing as timing


def read_exact(stream,count):
    data=stream.read(count)
    timing.require(len(data)==count,'Complete diagnostic record')
    return data


def read_windows(batch,index,verified_meta):
    # The full verifier has already checked all scalar runs and native identities.
    # Re-read the additional clock fields without modifying the frozen parser.
    rows=[]
    with gzip.open(batch/f'{index}.bin.gz','rb') as stream:
        timing.require(read_exact(stream,8)==timing.STREAM_MAGIC,'Diagnostic stream magic')
        size=struct.unpack('<I',read_exact(stream,4))[0]
        timing.require(0<size<100000,'Diagnostic metadata length')
        meta=json.loads(read_exact(stream,size))
        timing.require(meta==verified_meta,'Same verified process metadata')
        for ordinal,expected in enumerate(timing.sequence(index)):
            case,sample,side,calls,start,end,thread,process,first,last=timing.ROW.unpack(read_exact(stream,timing.ROW.size))
            timing.require((case,sample,side)==expected and calls==timing.cases()[case]['calls'],'Same verified diagnostic order')
            timing.require(start<end and thread>=0 and process>=0 and first==last==2,'Diagnostic clocks')
            runs=struct.unpack('<I',read_exact(stream,4))[0]
            timing.require(0<runs<=calls,'Diagnostic run count')
            read_exact(stream,runs*timing.RUN.size)
            wall=(end-start)/meta['Frequency']*1000
            rows.append(dict(ordinal=ordinal,case=case,sample=sample,side=side,calls=calls,
                start_qpc=start,end_qpc=end,wall_ms=wall,thread_100ns=thread,process_100ns=process,
                thread_ms=thread/10000,process_ms=process/10000,wall_minus_thread_ms=wall-thread/10000))
        timing.require(read_exact(stream,8)==b'UTFBFEND','Diagnostic footer')
        count,end=struct.unpack('<Iq',read_exact(stream,12))
        timing.require(count==len(rows) and end>=rows[-1]['end_qpc'] and not stream.read(1),'Complete diagnostic inventory')
    return rows


def clocks(rows):
    def counter(field):
        values=[row[field] for row in rows];positive=[v for v in values if v>0]
        return dict(zero_windows=values.count(0),minimum_positive_100ns=min(positive) if positive else None,
            observed_delta_gcd_100ns=math.gcd(*values))
    values=[row['wall_ms'] for row in rows]
    return dict(windows=len(rows),wall_ms=dict(min=min(values),median=statistics.median(values),max=max(values)),
        thread=counter('thread_100ns'),process=counter('process_100ns'),
        negative_wall_minus_thread_windows=sum(row['wall_minus_thread_ms']<0 for row in rows))


def mirror_pairs(rows,frequency):
    timing.require(len(rows)%8==0,'Complete diagnostic mirror pairs')
    pairs=[]
    for at in range(0,len(rows),8):
        group=rows[at:at+8];forward,reverse=group[:4],group[4:]
        case=forward[0]['case'];sample=forward[0]['sample']
        order=[r['side'] for r in forward]
        timing.require(sample%2==0 and sorted(order)==list(range(4)) and
            [r['side'] for r in reverse]==list(reversed(order)) and
            all(r['case']==case and r['sample']==sample for r in forward) and
            all(r['case']==case and r['sample']==sample+1 for r in reverse),'Exact diagnostic mirror grouping')
        timing.require(all(a['end_qpc']<=b['start_qpc'] for a,b in zip(group,group[1:])),'Nonoverlapping diagnostic windows')
        def log_ratio(sample_rows):
            by_side={r['side']:r for r in sample_rows}
            return math.log(by_side[1]['wall_ms']/by_side[0]['wall_ms'])
        first,second=log_ratio(forward),log_ratio(reverse)
        span=(group[-1]['end_qpc']-group[0]['start_qpc'])/frequency*1000
        # Subtract integer QPC ticks, avoiding negative rounding noise for adjacent windows.
        gap=sum(b['start_qpc']-a['end_qpc'] for a,b in zip(group,group[1:]))/frequency*1000
        pairs.append(dict(case=case,pair=sample//2,ordinals=[r['ordinal'] for r in group],
            forward_order=order,forward_b_over_a=math.exp(first),reverse_b_over_a=math.exp(second),
            log_b_over_a=(first+second)/2,b_over_a=math.exp((first+second)/2),
            span_ms=span,timed_ms=sum(r['wall_ms'] for r in group),between_windows_ms=gap))
    return pairs


def summarize(processes,verification):
    timing.require(len(processes)==7,'All seven diagnostic processes')
    schedules=Counter();positions={s:[0]*4 for s in timing.SIDES};case_processes=[[] for _ in range(50)];process_reports=[]
    for index,(meta,rows) in enumerate(processes):
        timing.require(len(rows)==2400,'All 2400 diagnostic windows')
        pairs=mirror_pairs(rows,meta['Frequency']);timing.require(len(pairs)==300,'All 300 diagnostic mirror pairs')
        for pair in pairs:schedules[tuple(pair['forward_order'])]+=1
        for r in rows:positions[timing.SIDES[r['side']]][r['ordinal']%4]+=1
        ratios=[]
        for case in range(50):
            selected=[p for p in pairs if p['case']==case]
            timing.require([p['pair'] for p in selected]==list(range(6)),'All six pairs per diagnostic case')
            log=statistics.median(p['log_b_over_a'] for p in selected)
            official=verification['families']['b/a']['cases'][case]
            timing.require(official['name']==timing.cases()[case]['name'] and
                math.isclose(log,official['process_logs'][index],rel_tol=0,abs_tol=1e-12),'Same official per-process estimator')
            ratio=math.exp(log);ratios.append(ratio)
            case_processes[case].append(dict(index=index,b_over_a=ratio,pairs=selected))
        process_reports.append(dict(index=index,pid=meta['PID'],tid=meta['TID'],load_order=meta['LoadOrder'],
            host_base=meta['HostBase'],loop_entry=meta['LoopEntry'],modules=meta['Modules'],
            clocks=clocks(rows),case_process_b_over_a_range=[min(ratios),max(ratios)],
            case_process_ratios_outside_3percent=[timing.cases()[i]['name'] for i,v in enumerate(ratios) if v<1/1.03 or v>1.03],
            windows=rows))
    return dict(revision=1,scope='Diagnostic decomposition of the unchanged official result. No new sampling, rejection rule, filtering, causal attribution or adoption decision.',
        verified=dict(manifest_sha256=verification['manifest_sha256'],timing_source_sha256=verification['verification']['recorded_source_sha256'],
            calibrated=verification['calibrated'],adoption_passed=verification['adoption_passed'],adoption_failures=verification['adoption_failures'],
            calibration_failures=verification['calibration_failures'],short_windows=verification['short_windows']),
        schedule=dict(forward_mirror_pairs=sum(schedules.values()),distinct_forward_orders=len(schedules),
            all_forward_orders=[dict(order=list(order),count=schedules[order]) for order in itertools.permutations(range(4))],
            positions_by_role=positions),
        clocks=clocks([row for _,rows in processes for row in rows]),processes=process_reports,
        aa_aggregates=verification['families']['b/a']['aggregates'],
        aa_cases=[dict(name=timing.cases()[i]['name'],official=verification['families']['b/a']['cases'][i],processes=case_processes[i]) for i in range(50)])


def diagnose(batch):
    verification=timing.verify(batch)
    processes=[(meta,read_windows(batch,index,meta)) for index,meta in enumerate(verification['process_metadata'])]
    result=summarize(processes,verification)
    # Extraction must leave the entire frozen inventory and verifier identity intact.
    timing.check_inventory(batch)
    timing.require(timing.sha(batch/'manifest.json')==verification['manifest_sha256'],'Same diagnostic batch identity')
    result['diagnostic_source_sha256']=timing.sha(Path(__file__))
    return result


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('batch',type=Path)
    args=parser.parse_args();print(json.dumps(diagnose(args.batch.resolve()),ensure_ascii=False,indent=2))
