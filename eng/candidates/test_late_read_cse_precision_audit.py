"""Portable independent precision-audit models; no archived or target execution."""
import copy
import datetime
import json
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

import late_read_cse_precision_audit as Q


def obj(value):
    raw = Q.encoded(value)
    return struct.pack('<I', len(raw))+raw


def pe(path):
    return [(100, 1000)], {name: 100+10*i for i, name in enumerate(['prefix', 'grow', 'full', 'spare', 'entries'])}


def stream(folder, checking):
    inputs = folder/'prepared/inputs'
    inputs.mkdir(parents=True)
    for name in ['host.exe', 'rust-lists.dll', 'rust-arrays.dll']:
        (inputs/name).write_bytes(b'Portable PE model only')
    for name, payload in zip(['inputs.bin', 'wrong.bin'], Q.bundles()):
        (inputs/name).write_bytes(payload)
    settings = dict(process_mask=255, system_mask=255, groups=[0], affinity=dict(mask=4, group=0, reserved=[0, 0, 0]),
        relative_priority=0, boost_disabled=1, **{'class': 0x20})
    applied_settings = dict(settings, relative_priority=2, **{'class': 0x8000})
    creation = int((datetime.datetime(2026, 12, 31, tzinfo=datetime.timezone.utc).timestamp()+11644473600)*10**7)

    def snapshot(tick, cycles, original=False):
        return dict(qpc=[tick, tick+1], pid=10, tid=11, processor=[0, 2], settings=copy.deepcopy(settings if original else applied_settings),
            thread_times=[creation, 0, 0, 0], process_times=[creation, 0, 0, 0], cycles=cycles)

    original, applied = snapshot(90, 0, True), snapshot(100, 1)
    pair = [dict(Base=10000, Path=str(inputs/'rust-lists.dll'), Exports=[10100, 10110]),
        dict(Base=20000, Path=str(inputs/'rust-arrays.dll'), Exports=[20120, 20130, 20140])]
    m = dict(Carrier='Native', Index=6, Testing=checking, Warmups=0 if checking else 2, Samples=2 if checking else 12, Blocks=6,
        LoadOrder=[5, 4, 3, 2, 1, 0], Clr=[0, 0, 0], Affinity=4, CalibrationMultiplier=8, OutputBytes=544 if checking else 8388640,
        PID=10, TID=11, Creation=creation, Frequency=10**7, Start=110, PreviousAffinity=4, Host=str(inputs/'host.exe'), HostBase=30000,
        Loop=30100, Output=40000, Modules=[copy.deepcopy(pair) for _ in range(6)],
        Execution=dict(Profile='guarded', Original=original, Applied=applied))
    name = 'check-6-guarded.bin' if checking else 'time-6.bin'
    path = folder/name
    rows, records, result_count = Q.tasks(), [], 0
    with path.open('wb') as f:
        f.write(b'SEQP0315'+obj(m))
        offset = f.tell()
        for ordinal, (ci, sample, block, side) in enumerate(Q.B.schedule(6, checking)):
            total = 128 if checking else rows[ci]['calls']
            quotient, remainder = divmod(total, 6)
            calls = quotient+((block+1)*remainder//6-block*remainder//6)
            tick = 200+ordinal*20020
            start, finish = tick+2, tick+20002
            f.write(struct.pack('<5i4q2I', ci, sample, block, side, calls, start, finish, 0, 0, 2, 2))
            f.write(struct.pack('<IiI8i', 1, rows[ci]['expected'], calls, *([0x5A5A5A5A]*8)))
            before, after = snapshot(tick, ordinal*2+2), snapshot(tick+20003, ordinal*2+3)
            f.write(obj(before)+obj(after))
            records.append(dict(ordinal=ordinal, position=ordinal % 6, case=ci, sample=sample, block=block, side=side, calls=calls,
                start=start, finish=finish, before_qpc=before['qpc'], after_qpc=after['qpc'], wall_ms=2.0,
                observation_ms=2.0004, thread_ticks=0, process_ticks=0, signed_wall_minus_thread_ms=2.0, raw_cycle_delta=1))
            result_count += calls
        tick = 200+len(records)*20020
        footer = f.tell()
        f.write(b'ENDP0315'+struct.pack('<IqQ', len(records), tick+2, 4)+obj(snapshot(tick, 60000, True)))
    launch = dict(index=6, profile='guarded', command=Q.C.arguments(folder, name, 'rust', 6, 'guarded', checking), exit_code=0, pid=10,
        started_utc='2026-12-31T00:00:00+00:00', completed_utc='2026-12-31T00:02:00+00:00', elapsed_seconds=120,
        qpc_before=1, qpc_after=10**9, frequency=10**7,
        inputs_before={p.name: Q.digest(p) for p in inputs.iterdir()}, inputs_after={p.name: Q.digest(p) for p in inputs.iterdir()})
    path.with_suffix('.launch.json').write_text(json.dumps(launch), encoding='utf-8')
    times = Q.B.logical(records, rows, checking, 10**7)
    stages = [dict(stage=j, per_role_seconds=[sum(r['finish']-r['start'] for r in records if r['sample']//2 == j and r['side'] == k)/10**7
        for k in range(6)]) for j in range(1 if checking else 6)]
    saved = dict(index=6, profile='guarded', identity=[10, creation], metadata=m, slices=len(records), logical_windows=len(times),
        results=result_count, snapshots=2*len(records)+3, rows=records, stages=stages)
    return path, saved, offset, footer


class IndependentPrecisionTests(unittest.TestCase):
    def test_exact_inputs_preserve_all_tasks_and_scale_logical_calls_before_blocks(self):
        rows = Q.tasks()
        self.assertEqual(len(rows), 60)
        normal, wrong = Q.bundles()
        self.assertEqual(len(normal), 1204)
        self.assertEqual([i for i, (a, b) in enumerate(zip(normal, wrong)) if a != b], [20])
        for original, row in zip(Q.A.cases(), rows):
            self.assertEqual(row, dict(original, calls=8*original['calls']))
            q, r = divmod(row['calls'], 6)
            portions = [q+((b+1)*r//6-b*r//6) for b in range(6)]
            self.assertEqual(sum(portions), row['calls'])
            self.assertGreater(min(portions), 0)
        self.assertEqual((max(c['calls'] for c in rows)+8)*4, 8388640)

    def test_complete_check_and_formal_binary_use_real_snapshot_contract(self):
        for checking in [True, False]:
            with tempfile.TemporaryDirectory() as tmp, patch.object(Q.A, 'pe', side_effect=pe):
                folder = Path(tmp)
                path, saved, _, _ = stream(folder, checking)
                parsed, times = Q.binary(folder, folder, path.name, 'rust', 6, checking, Q.tasks(), saved)
                self.assertEqual(parsed, saved)
                self.assertEqual((parsed['slices'], len(times)), (4320, 720) if checking else (25920, 4320))
                self.assertEqual(parsed['results'], 92160 if checking else 4776652224)

    def test_raw_format_budget_output_export_footer_and_trailing_corruption_refused(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(Q.A, 'pe', side_effect=pe):
            folder = Path(tmp)
            path, saved, row, footer = stream(folder, True)
            raw = path.read_bytes()
            broken = [b'SEQC0311'+raw[8:], raw[:footer]+b'ENDC0311'+raw[footer+8:], raw[:-1], raw+b'x']
            for delta in [0, 16, 64, 72]:
                changed = bytearray(raw)
                changed[row+delta] ^= 1
                broken.append(changed)
            meta = copy.deepcopy(saved['metadata'])
            for pair in meta['Modules']:
                pair[0]['Exports'][0] += 1
            broken.append(b'SEQP0315'+obj(meta)+raw[row:])
            for i, data in enumerate(broken):
                path.write_bytes(data)
                with self.subTest(i=i), self.assertRaises(ValueError):
                    Q.binary(folder, folder, path.name, 'rust', 6, True, Q.tasks(), saved)

    def test_fixed_protocol_values_and_report_discrete_types_are_exact(self):
        Q.exact_value(dict(x=8, ok=False), dict(ok=False, x=8), 'same')
        for wrong in [dict(x=8.0, ok=False), dict(x=8, ok=0), dict(x=8)]:
            with self.assertRaises(ValueError):
                Q.exact_value(wrong, dict(x=8, ok=False), 'type')
        with tempfile.TemporaryDirectory() as tmp, patch.object(Q.A, 'pe', side_effect=pe):
            folder = Path(tmp)
            path, saved, row, _ = stream(folder, True)
            raw = path.read_bytes()
            for field, value in [('CalibrationMultiplier', 8.0), ('Testing', 1), ('OutputBytes', 8388640), ('Warmups', 2)]:
                meta = dict(saved['metadata'], **{field: value})
                path.write_bytes(b'SEQP0315'+obj(meta)+raw[row:])
                with self.subTest(field=field), self.assertRaises(ValueError):
                    Q.binary(folder, folder, path.name, 'rust', 6, True, Q.tasks(), saved)

    def test_all_implementations_and_all_three_failure_classes_block_calibration(self):
        groups = {impl: dict(interval_failures=[], short_slices=[], short_windows=[]) for impl in Q.C.IMPLEMENTATIONS}
        self.assertTrue(Q.outcome(groups))
        for impl in groups:
            for field in groups[impl]:
                altered = copy.deepcopy(groups)
                altered[impl][field] = [dict(reason='kept')]
                self.assertFalse(Q.outcome(altered))
        del groups['rust']
        with self.assertRaises(ValueError):
            Q.outcome(groups)

    def test_original_twelve_families_keep_early_late_reversal_and_all_endpoints(self):
        times = [{(ci, sample, role): (pi+1)*(ci+1)*(1.07 if role == 1 and sample < 6 else 1/1.07 if role == 1 else 1)
            for ci in range(60) for sample in range(12) for role in range(6)} for pi in range(7)]
        families, failed = Q.C.families(times, Q.tasks())
        self.assertEqual(len(families), 12)
        self.assertEqual(sum(len(f['cases'])+1 for f in families.values()), 732)
        self.assertEqual({f['comparison'] for f in failed}, {'role-1/role-0:early', 'role-1/role-0:late'})
        self.assertEqual(len(failed), 122)

    def test_wrong_protocol_commit_refused_before_any_archive_access(self):
        with patch.object(Q.A, 'inventory', side_effect=AssertionError('must not inspect archive')):
            with self.assertRaises(ValueError):
                Q.audit(Path('missing'), '0'*64, '0'*40)

    def test_independent_import_never_imports_main_tools_executes_loads_or_writes(self):
        code = '''
import os, runpy, sys
sys.dont_write_bytecode = True
def audit(event, args):
    if event in {'ctypes.dlopen', 'subprocess.Popen', 'os.system'}:
        raise RuntimeError('Unexpected execution: '+event)
    if event == 'open':
        mode, flags = args[1:3]
        if (isinstance(mode, str) and any(c in mode for c in 'wax+')) or flags & (os.O_WRONLY|os.O_RDWR|os.O_CREAT|os.O_TRUNC|os.O_APPEND):
            raise RuntimeError('Unexpected write')
sys.addaudithook(audit)
sys.path.insert(0, SOURCE)
runpy.run_path(PATH)
for name in ['late_read_cse_precision', 'late_read_cse_precision_read', 'late_read_cse_precision_plan', 'late_read_cse_control', 'late_read_cse_timing']:
    if name in sys.modules:
        raise RuntimeError('Unexpected main-tool dependency: '+name)
print('read-only independent import passed')
'''.replace('SOURCE', repr(str(Path(Q.__file__).parent))).replace('PATH', repr(Q.__file__))
        result = subprocess.run([sys.executable, '-B', '-X', 'utf8', '-c', code], capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(result.stdout.strip(), 'read-only independent import passed')


if __name__ == '__main__':
    unittest.main()
