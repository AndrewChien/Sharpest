"""Read-only control diagnosis; restore the complete pinned historical archive first."""
import argparse
from collections import defaultdict
import importlib.util
import json
import math
from pathlib import Path
import statistics
import sys

import sequence_length_range_blocks_diagnose as D

need, read, digest = D.need, D.read, D.digest
FEATURES = ['process_log_range', 'central_local_log_range', 'central_observer_over_wall',
    'central_preceding_gap_over_wall', 'central_role_phase_log_residual']


def describe(values):
    values = sorted(values)
    need(values and all(math.isfinite(v) for v in values), 'Finite nonempty descriptive population')
    return dict(count=len(values), minimum=values[0], median=statistics.median(values),
        p90=values[math.ceil(.9*len(values))-1], maximum=values[-1])


def association(x, y):
    need(len(x) == len(y) and len(x) > 1 and all(math.isfinite(v) for v in x+y), 'Paired finite descriptive population')
    a, b = statistics.mean(x), statistics.mean(y)
    xx, yy = sum((v-a)**2 for v in x), sum((v-b)**2 for v in y)
    return None if xx == 0 or yy == 0 else sum((u-a)*(v-b) for u, v in zip(x, y))/math.sqrt(xx*yy)


def pinned_auditor(root, pin):
    manifest = root/'manifest.json'
    need(digest(manifest) == pin, 'Explicit independent auditor manifest before import')
    files = read(manifest)
    expected = ['late_read_cse_control_audit.py', 'sequence_length_range_blocks_audit.py',
        'sequence_length_range_audit.py', 'test_late_read_cse_control_audit.py']
    need(set(files) == {'eng/candidates/'+n for n in expected} and
        all(digest(root/name) == value for name, value in files.items()), 'Every frozen independent auditor source before import')
    keys = ['sequence_length_range_audit', 'sequence_length_range_blocks_audit', 'late_read_cse_control_audit']
    previous = {k: sys.modules[k] for k in keys if k in sys.modules}
    try:
        for key in keys:
            spec = importlib.util.spec_from_file_location(key, root/'eng/candidates'/(key+'.py'))
            module = importlib.util.module_from_spec(spec)
            sys.modules[key] = module
            spec.loader.exec_module(module)
        return module
    finally:
        for key in keys:
            sys.modules.pop(key, None)
        sys.modules.update(previous)


def raw_work(process, launch):
    rows, frequency = process['rows'], process['metadata']['Frequency']
    need(len(rows) == 25920 and frequency > 0 and launch['frequency'] == frequency, 'Complete original raw process and frequency')
    need([r['ordinal'] for r in rows] == list(range(25920)), 'Every raw ordinal once in execution order')
    tiles = defaultdict(list)
    for r in rows:
        need(r['case'] in range(60) and r['sample'] in range(12) and r['block'] in range(6) and r['side'] in range(6) and
            r['position'] == r['ordinal'] % 6 and r['calls'] > 0, 'Legal original raw work coordinates')
        tiles[r['case'], r['sample'], r['block']].append(r)
    need(len(tiles) == 4320, 'Every same-input six-role tile')
    residual, spreads = {}, {}
    for key, tile in tiles.items():
        need(len(tile) == 6 and {r['side'] for r in tile} == set(range(6)) and
            {r['position'] for r in tile} == set(range(6)) and len({r['calls'] for r in tile}) == 1 and
            all(r['finish'] > r['start'] for r in tile), 'Six unique same-budget positive roles and positions')
        logs = [math.log(r['finish']-r['start'])-math.log(r['calls']) for r in tile]
        middle = statistics.median(logs)
        spreads[key] = max(logs)-min(logs)
        residual.update({r['ordinal']: log-middle for r, log in zip(tile, logs)})
    metrics, previous = {}, None
    for r in rows:
        b0, b1 = r['before_qpc']
        a0, a1 = r['after_qpc']
        need(b0 <= b1 <= r['start'] < r['finish'] <= a0 <= a1 and
            (previous is None or previous <= b0), 'Monotonic original snapshot and timed-window brackets')
        metrics[r['ordinal']] = dict(wall_ticks=r['finish']-r['start'],
            before_snapshot_ticks=b1-b0, before_gap_ticks=r['start']-b1,
            after_gap_ticks=a0-r['finish'], after_snapshot_ticks=a1-a0,
            observer_ticks=(a1-b0)-(r['finish']-r['start']), preceding_gap_ticks=0 if previous is None else b0-previous,
            local_log_residual=residual[r['ordinal']], local_log_range=spreads[r['case'], r['sample'], r['block']])
        previous = a1
    totals = {key: sum(m[key] for m in metrics.values()) for key in [
        'wall_ticks', 'before_snapshot_ticks', 'before_gap_ticks', 'after_gap_ticks',
        'after_snapshot_ticks', 'observer_ticks', 'preceding_gap_ticks']}
    span = rows[-1]['after_qpc'][1]-rows[0]['before_qpc'][0]
    outer = launch['qpc_after']-launch['qpc_before']
    need(totals['wall_ticks']+totals['observer_ticks']+totals['preceding_gap_ticks'] == span and
        launch['qpc_before'] <= rows[0]['before_qpc'][0] <= rows[-1]['after_qpc'][1] <= launch['qpc_after'],
        'Exact integer timeline conservation inside the original launch')
    groups = {}
    for field in ['side', 'position', 'block']:
        groups[field] = []
        for value in range(6):
            selected = [metrics[r['ordinal']] for r in rows if r[field] == value]
            wall = sum(r['wall_ticks'] for r in selected)
            groups[field].append(dict(value=value, rows=len(selected),
                local_log_residual=describe([r['local_log_residual'] for r in selected]),
                observer_over_wall=sum(r['observer_ticks'] for r in selected)/wall,
                preceding_gap_over_wall=sum(r['preceding_gap_ticks'] for r in selected)/wall))
    summary = dict(frequency=frequency, raw_rows=len(rows), tiles=len(tiles), **totals,
        covered_ticks=span, launch_ticks=outer, outside_covered_ticks=outer-span,
        wall_fraction_of_covered=totals['wall_ticks']/span,
        observer_fraction_of_covered=totals['observer_ticks']/span,
        preceding_gap_fraction_of_covered=totals['preceding_gap_ticks']/span,
        local_log_range=describe(list(spreads.values())), groups=groups)
    return summary, metrics


def endpoints(processes, original, metrics, definitions, phase_work):
    need(len(processes) == len(metrics) == len(phase_work['processes']) == 7, 'Seven complete process feature populations')
    indices = [{(r['case'], r['sample'], r['block'], r['side']): r for r in p['rows']} for p in processes]
    output = []
    for name, num, den, stages in definitions:
        family = original['families'][name]
        for ci, saved in enumerate(family['cases']):
            cells, features = [], defaultdict(list)
            for pi, p in enumerate(processes):
                rows = [indices[pi][ci, s, b, k] for s in range(12) for b in range(6) for k in [num, den]]
                full = D.cell(rows, num, den, p['metadata']['Frequency'])
                central = D.central(full['pairs'], stages)
                need(math.isclose(central['log'], saved['process_logs'][pi], rel_tol=1e-13, abs_tol=1e-15),
                    'Every original full/phase process log retained')
                selected = [r for r in rows if r['sample']//2 in central['central_stages']]
                ms = [metrics[pi][r['ordinal']] for r in selected]
                wall = sum(r['wall_ticks'] for r in ms)
                phase = phase_work['processes'][pi]['stages']
                residual = max(abs(math.log(phase[j]['descriptive_residuals'][num])-math.log(phase[j]['descriptive_residuals'][den]))
                    for j in central['central_stages'])
                values = dict(central_local_log_range=statistics.median(r['local_log_range'] for r in ms),
                    central_observer_over_wall=sum(r['observer_ticks'] for r in ms)/wall,
                    central_preceding_gap_over_wall=sum(r['preceding_gap_ticks'] for r in ms)/wall,
                    central_role_phase_log_residual=residual)
                for key, value in values.items():
                    features[key].append(value)
                cells.append(dict(process=pi, central_stages=central['central_stages'], original_log=central['log'],
                    ordinals=sorted(r['ordinal'] for r in selected), **values))
            width = math.log(saved['upper'])-math.log(saved['lower'])
            output.append(dict(comparison=name, case=ci, original=saved, failed=D.failed(saved), log_interval_width=width,
                features=dict(process_log_range=max(saved['process_logs'])-min(saved['process_logs']),
                    **{k: statistics.median(v) for k, v in features.items()}), cells=cells))
        output.append(dict(comparison=name, case=None, original=dict(name='all', **family['all']),
            failed=D.failed(family['all']), log_interval_width=math.log(family['all']['upper'])-math.log(family['all']['lower']),
            features=None, cells=None))
    need(len(output) == 732, 'All 732 original task and aggregate endpoints')
    need([(r['comparison'], r['original']['name']) for r in output if r['failed']] ==
        [(r['comparison'], r['name']) for r in original['interval_failures']], 'All original interval failures retained in order')
    return output


def summarize(rows):
    cases = [r for r in rows if r['case'] is not None]
    result = []
    scopes = [('all', cases)]+[(name, [r for r in cases if r['comparison'] == name]) for name in dict.fromkeys(r['comparison'] for r in cases)]
    for name, selected in scopes:
        groups = {}
        for label, group in [('passed', [r for r in selected if not r['failed']]), ('failed', [r for r in selected if r['failed']])]:
            groups[label] = dict(count=len(group), description={k: describe([r['log_interval_width'] if k == 'log_interval_width' else r['features'][k] for r in group])
                for k in ['log_interval_width']+FEATURES} if group else None)
        result.append(dict(comparison=name, groups=groups,
            descriptive_width_associations={k: association([r['log_interval_width'] for r in selected], [r['features'][k] for r in selected]) for k in FEATURES}))
    return result


def analyze(folder, pin, auditor_root, auditor_pin, commit):
    audit = pinned_auditor(auditor_root, auditor_pin)
    checked = audit.audit(folder, pin, commit)
    original = read(folder/'report.json')
    output = {}
    for impl in audit.IMPLEMENTATIONS:
        group = original['implementations'][impl]
        summaries, metrics = [], []
        for i, p in enumerate(group['processes']):
            summary, raw = raw_work(p, read(folder/impl/f'time-{i}.launch.json'))
            summaries.append(dict(process=i, source_stream_sha256=digest(folder/impl/f'time-{i}.bin'), **summary))
            metrics.append(raw)
        rows = endpoints(group['processes'], group['diagnostic'], metrics, audit.definitions(), group['diagnostic']['phase_work'])
        output[impl] = dict(raw_processes=summaries, endpoints=rows, summaries=summarize(rows))
    audit.A.inventory(folder, pin)
    need(digest(auditor_root/'manifest.json') == auditor_pin and
        all(digest(auditor_root/name) == value for name, value in read(auditor_root/'manifest.json').items()), 'Frozen auditor identities unchanged')
    return dict(batch_manifest_sha256=pin, original_report_sha256=digest(folder/'report.json'),
        auditor_manifest_sha256=auditor_pin, protocol_commit=commit, independent_audit=checked, implementations=output,
        original_endpoints=2196, original_raw_rows=544320, candidate_gate=False, adopted=False, production_change=False,
        limitations='Descriptive associations only; endpoints share cases, stages and raw rows, so coefficients are not independent evidence, causal tests or p-values. '
            'Local residuals subtract the median log ticks/call of all six same-input same-budget roles; never used to correct clocks or qualification. '
            'Observer brackets include snapshot calls and untimed edges. Preceding gaps include encoding, validation, buffer fill, I/O and other work; no causal attribution. '
            'Aggregate endpoints retain original intervals without inventing aggregate central blocks. No deletion, retries, new native execution, semantic provenance transfer, memory, GC or compilation-speed acceptance.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder', type=Path)
    parser.add_argument('--manifest-sha256', required=True)
    parser.add_argument('--auditor-root', required=True, type=Path)
    parser.add_argument('--auditor-manifest-sha256', required=True)
    parser.add_argument('--protocol-commit', required=True)
    args = parser.parse_args()
    print(json.dumps(analyze(args.folder.resolve(), args.manifest_sha256, args.auditor_root.resolve(),
        args.auditor_manifest_sha256, args.protocol_commit), ensure_ascii=False, indent=2))
