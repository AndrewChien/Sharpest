"""Read-only diagnosis of the failed fixed-budget calibration.

Restore the complete pinned round316 archive before historical use. Portable
models do not require archived results. Never compiles, executes or resamples.
"""
import argparse
import importlib.util
import json
import math
from pathlib import Path
import statistics
import sys

import late_read_cse_control_diagnose as D

need, read, digest = D.need, D.read, D.digest
BATCH_PIN = '59a8c25f4749a22c8b7855be06804eb1f458a3987852b5f35366f52fbc1331d2'
AUDITOR_PIN = '75d7799c5308de268d38b2a518dee35821741d6da1769bdce0e281b0c1de1f8a'
AUDITOR_MODULES = ['sequence_length_range_audit', 'sequence_length_range_blocks_audit',
    'late_read_cse_control_audit', 'late_read_cse_precision_audit']


def pinned_auditor(root, pin):
    need(digest(root/'manifest.json') == pin, 'Precision auditor manifest before import')
    files = read(root/'manifest.json')
    need(set(files) == {n+'.py' for n in AUDITOR_MODULES}|{'test_late_read_cse_precision_audit.py'} and
        all(digest(root/name) == value for name, value in files.items()), 'Every precision auditor source before import')
    previous = {key: sys.modules[key] for key in AUDITOR_MODULES if key in sys.modules}
    try:
        for key in AUDITOR_MODULES:
            spec = importlib.util.spec_from_file_location(key, root/(key+'.py'))
            module = importlib.util.module_from_spec(spec)
            sys.modules[key] = module
            spec.loader.exec_module(module)
        return module
    finally:
        for key in AUDITOR_MODULES:
            sys.modules.pop(key, None)
        sys.modules.update(previous)


def phase_pattern(full, early, late):
    return dict(full_failed=D.D.failed(full), early_failed=D.D.failed(early), late_failed=D.D.failed(late),
        phase_pattern='both' if D.D.failed(early) and D.D.failed(late) else
            'early' if D.D.failed(early) else 'late' if D.D.failed(late) else 'neither')


def case_profiles(processes, original, cases, definitions):
    need(len(processes) == 7 and len(cases) == 60 and len(definitions) == 12, 'Fixed complete precision diagnosis scope')
    indices = [{(r['case'], r['sample'], r['block'], r['side']): r for r in p['rows']} for p in processes]
    profiles = []
    for ci, case in enumerate(cases):
        comparisons, all_windows = [], []
        for name, num, den, stages in definitions[:6]:
            need(stages == list(range(6)), 'Original full-range precision comparison')
            saved = original['families'][name]['cases'][ci]
            need(saved['name'] == case['name'], 'Original precision task identity')
            cells = []
            for pi, p in enumerate(processes):
                rows = [indices[pi][ci, s, b, k] for s in range(12) for b in range(6) for k in [num, den]]
                cell = D.D.cell(rows, num, den, p['metadata']['Frequency'])
                need(math.isclose(cell['log'], saved['process_logs'][pi], rel_tol=1e-13, abs_tol=1e-15),
                    'Every full precision process log preserved')
                pairs = []
                for pair in cell['pairs']:
                    pairs.append({key: pair[key] for key in ['stage', 'numerator_ticks', 'denominator_ticks', 'logs',
                        'paired_log', 'mirror_split_log']})
                cells.append(dict(process=pi, pairs=pairs, full_log=cell['log'],
                    early_log=D.D.central(cell['pairs'], [0, 1, 2])['log'],
                    late_log=D.D.central(cell['pairs'], [3, 4, 5])['log']))
            row = dict(comparison=name, original=saved, failed=D.D.failed(saved), cells=cells,
                process_log_range=max(saved['process_logs'])-min(saved['process_logs']),
                within_process_stage_log_range=D.describe([max(p['paired_log'] for p in c['pairs'])-
                    min(p['paired_log'] for p in c['pairs']) for c in cells]),
                absolute_mirror_split_log=D.describe([abs(p['mirror_split_log']) for c in cells for p in c['pairs']]))
            if name+':early' in original['families']:
                early, late = [original['families'][name+':'+phase]['cases'][ci] for phase in ['early', 'late']]
                for phase, saved_phase in [('early', early), ('late', late)]:
                    need(saved_phase['name'] == case['name'] and all(math.isclose(c[phase+'_log'], value,
                        rel_tol=1e-13, abs_tol=1e-15) for c, value in zip(cells, saved_phase['process_logs'])),
                        'Every original precision phase process log preserved')
                row.update(phase_pattern(saved, early, late), early_original=early, late_original=late,
                    opposite_phase_processes=[c['process'] for c in cells if c['early_log']*c['late_log'] < 0])
            comparisons.append(row)
        for pi, p in enumerate(processes):
            frequency = p['metadata']['Frequency']
            for sample in range(12):
                for side in range(6):
                    rows = [indices[pi][ci, sample, b, side] for b in range(6)]
                    need(sum(r['calls'] for r in rows) == case['calls'], 'Every complete eightfold precision logical window')
                    all_windows.append(sum(r['finish']-r['start'] for r in rows)*1000/frequency)
        flags = [dict(comparison=name, failed=D.D.failed(original['families'][name]['cases'][ci]))
            for name, _, _, _ in definitions]
        profiles.append(dict(case=case, original_failures=sum(r['failed'] for r in flags), endpoint_flags=flags,
            logical_window_ms=D.describe(all_windows), comparisons=comparisons))
    return profiles


def grouped_profiles(profiles):
    need(len(profiles) == 60 and len({p['case']['name'] for p in profiles}) == 60, 'Every unique precision task profile')
    output = []
    for field in ['export', 'count', 'seed']:
        for value in sorted({p['case'][field] for p in profiles}):
            selected = [p for p in profiles if p['case'][field] == value]
            flags = [r for p in selected for r in p['endpoint_flags']]
            failures = [r for r in flags if r['failed']]
            output.append(dict(field=field, value=value, tasks=len(selected), task_endpoints=len(flags),
                interval_failures=len(failures), full_failures=sum(':' not in r['comparison'] for r in failures),
                early_failures=sum(r['comparison'].endswith(':early') for r in failures),
                late_failures=sum(r['comparison'].endswith(':late') for r in failures),
                tasks_with_failure=sum(p['original_failures'] > 0 for p in selected)))
    return output


def analyze(folder, pin, auditor_root, auditor_pin, commit):
    need(pin == BATCH_PIN and auditor_pin == AUDITOR_PIN, 'Only the complete fixed calibration and its submitted auditor')
    audit = pinned_auditor(auditor_root, auditor_pin)
    checked = audit.audit(folder, pin, commit)
    original = read(folder/'report.json')
    cases, definitions = audit.tasks(), audit.C.definitions()
    output = {}
    for impl in audit.C.IMPLEMENTATIONS:
        group = original['implementations'][impl]
        summaries, metrics = [], []
        for i, p in enumerate(group['processes']):
            summary, raw = D.raw_work(p, read(folder/impl/f'time-{i}.launch.json'))
            summaries.append(dict(process=i, source_stream_sha256=digest(folder/impl/f'time-{i}.bin'), **summary))
            metrics.append(raw)
        rows = D.endpoints(group['processes'], group['diagnostic'], metrics, definitions, group['diagnostic']['phase_work'])
        profiles = case_profiles(group['processes'], group['diagnostic'], cases, definitions)
        need(sum(p['original_failures'] for p in profiles)+sum(r['failed'] for r in rows if r['case'] is None) ==
            checked['implementations'][impl]['interval_failures'], 'All precision failures in task profiles')
        output[impl] = dict(raw_processes=summaries, endpoints=rows, summaries=D.summarize(rows),
            case_profiles=profiles, groups=grouped_profiles(profiles))
    audit.A.inventory(folder, pin)
    need(digest(auditor_root/'manifest.json') == auditor_pin and
        all(digest(auditor_root/name) == value for name, value in read(auditor_root/'manifest.json').items()),
        'Frozen precision auditor unchanged after diagnosis')
    return dict(batch_manifest_sha256=pin, auditor_manifest_sha256=auditor_pin, protocol_commit=commit,
        original_report_sha256=digest(folder/'report.json'), independent_audit=checked, implementations=output,
        original_endpoints=2196, original_raw_rows=544320, task_profiles=180, full_comparison_cells=7560,
        stage_pairs=45360, candidate_gate=False, adopted=False, production_change=False,
        limitations='Descriptive only. Original failed intervals and all raw data retained; no corrections, exclusions, '
            'new native execution, timing, power claim or qualification transfer. Grouped counts share original tasks, '
            'phases and observations. Within-process ranges and between-process ranges are different populations, '
            'not variance components. Observer brackets and preceding gaps do not identify causal overhead. '
            'No cross-implementation speed ratio, whole-language, process-memory, GC or compilation-speed acceptance.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder', type=Path)
    parser.add_argument('--manifest-sha256', required=True)
    parser.add_argument('--auditor-root', type=Path, required=True)
    parser.add_argument('--auditor-manifest-sha256', required=True)
    parser.add_argument('--protocol-commit', required=True)
    args = parser.parse_args()
    print(json.dumps(analyze(args.folder.resolve(), args.manifest_sha256, args.auditor_root.resolve(),
        args.auditor_manifest_sha256, args.protocol_commit), ensure_ascii=False, indent=2))
