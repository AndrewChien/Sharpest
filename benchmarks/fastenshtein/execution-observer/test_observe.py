import copy
import datetime
import json
from pathlib import Path
import tempfile
import unittest

import observe as O


def fixture(profile='guarded', mode='busy'):
    utc = datetime.datetime(2026, 12, 29, tzinfo=datetime.timezone.utc)
    created = int((utc.timestamp()+11644473600)*10000000)+100000
    launch = dict(pid=77, started_utc=utc.isoformat(), completed_utc=(utc+datetime.timedelta(seconds=1)).isoformat())
    expected = dict(index=0, profile=profile, mode=mode)
    desired = dict(class_=O.PROFILES[profile][0], relative_priority=O.PROFILES[profile][1], boost_disabled=1,
                   affinity=dict(mask=4, group=0, reserved=[0, 0, 0]), process_mask=15, system_mask=15, groups=1)
    desired['class'] = desired.pop('class_')
    original = copy.deepcopy(desired)
    original.update({'class': 0x20, 'relative_priority': 0, 'boost_disabled': 0})
    original['affinity']['mask'] = 15
    checksum = 1
    for _ in range(3*256):
        checksum = (checksum*6364136223846793005+1) % 2**64

    def row(tid, worker=False):
        first = copy.deepcopy(original)
        if worker:
            first['class'] = desired['class']
            first['affinity']['mask'] = 4
        ticks = [12, 14, 25, 300030, 300040] if worker else [1, 10, 20, 300021, 300100]
        cpu = 1500000 if worker or mode == 'competition' else (1000000 if mode == 'sleep' else 3000000)
        snaps = {}
        for i, phase in enumerate(O.PHASES):
            config = copy.deepcopy(first if phase in ['original', 'restored'] else desired)
            snaps[phase] = dict(qpc=[ticks[i], ticks[i]+1], pid=77, tid=tid,
                                processor=[0, 2 if config['affinity']['mask'] == 4 else (3 if i == 0 else 0)],
                                settings=config, cycles=[1, 2, 3, 2000, 2001][i],
                                thread_times=[created+tid, 0, 0, 0 if i < 3 else cpu],
                                process_times=[created, 0, 0, 0 if i < 3 else 3000000])
        return dict(**snaps, steps=3, checksum=checksum)
    value = dict(format='FSEX247A', frequency=1000000, duration_ms=300,
                 sleep_ms=200 if mode == 'sleep' else 0, main=row(88),
                 worker=row(99, True) if mode == 'competition' else None, **expected)
    return value, expected, launch


class ObserverTests(unittest.TestCase):
    def check_rejected(self, change, mode='busy'):
        value, expected, launch = fixture(mode=mode)
        change(value)
        with self.assertRaises((ValueError, KeyError, TypeError)):
            O.validate(value, expected, launch)

    def test_all_profiles_and_controls(self):
        for profile in O.PROFILES:
            for mode in ['busy', 'sleep', 'competition']:
                with self.subTest(profile=profile, mode=mode):
                    result = O.validate(*fixture(profile, mode))
                    self.assertEqual([], result['failures'])
                    self.assertEqual(mode == 'competition', result['worker'] is not None)

    def test_schedule_complete_rotating_and_prospective(self):
        expected = {(i, p, m) for i in range(7) for p in O.PROFILES for m in ['busy', 'sleep', 'competition']}
        rows = O.schedule()
        self.assertEqual(42, len(rows))
        self.assertEqual(expected, {(r['index'], r['profile'], r['mode']) for r in rows})
        self.assertEqual(['busy', 'sleep', 'competition', 'sleep', 'competition', 'busy', 'competition', 'busy', 'sleep'],
                         [r['mode'] for i in range(3) for r in rows if r['index'] == i and r['profile'] == 'normal'])
        self.assertFalse(O.policy()['compiler_qualification'])

    def test_wrong_actual_settings_rejected(self):
        for key, wrong in [('class', 0x20), ('relative_priority', 0), ('boost_disabled', 0)]:
            with self.subTest(key=key):
                self.check_rejected(lambda x: x['main']['start']['settings'].update({key: wrong}))

    def test_wrong_affinity_group_processor_and_reserved_rejected(self):
        for key, wrong in [('mask', 8), ('group', 1), ('reserved', [1, 0, 0])]:
            with self.subTest(key=key):
                self.check_rejected(lambda x: x['main']['applied']['settings']['affinity'].update({key: wrong}))
        self.check_rejected(lambda x: x['main']['end'].update(processor=[0, 3]))
        self.check_rejected(lambda x: x['main']['original']['settings'].update(groups=2))

    def test_incomplete_configuration_restore_rejected(self):
        self.check_rejected(lambda x: x['main']['restored']['settings'].update(boost_disabled=1))
        self.check_rejected(lambda x: x['main']['restored']['settings']['affinity'].update(mask=4))

    def test_wrong_pid_tid_creation_rejected(self):
        self.check_rejected(lambda x: x['main']['end'].update(pid=79))
        self.check_rejected(lambda x: x['main']['end'].update(tid=89))
        self.check_rejected(lambda x: x['main']['end']['thread_times'].__setitem__(0, 0))

    def test_decreasing_qpc_counters_and_cycles_rejected(self):
        self.check_rejected(lambda x: x['main']['start'].update(qpc=[9, 10]))
        self.check_rejected(lambda x: x['main']['restored']['thread_times'].__setitem__(3, 0))
        self.check_rejected(lambda x: x['main']['restored'].update(cycles=1))

    def test_checksum_and_empty_work_rejected(self):
        self.check_rejected(lambda x: x['main'].update(checksum=0))
        self.check_rejected(lambda x: x['main'].update(steps=0))

    def test_missing_and_undeclared_worker_rejected(self):
        self.check_rejected(lambda x: x.update(worker={}))
        self.check_rejected(lambda x: x.update(worker=None), mode='competition')

    def test_worker_identity_and_cross_thread_order_rejected(self):
        def duplicate_tid(x):
            for phase in O.PHASES:
                x['worker'][phase]['tid'] = 88
        self.check_rejected(duplicate_tid, mode='competition')
        self.check_rejected(lambda x: x['worker']['applied'].update(qpc=[21, 22]), mode='competition')
        self.check_rejected(lambda x: x['worker']['restored'].update(qpc=[300110, 300111]), mode='competition')

    def test_sleep_control_failure_retained(self):
        value, expected, launch = fixture(mode='sleep')
        for phase in ['end', 'restored']:
            value['main'][phase]['thread_times'][3] = 2500000
        result = O.validate(value, expected, launch)
        self.assertEqual(1, len(result['failures']))
        self.assertAlmostEqual(50, result['main']['signed_wall_minus_thread_ms'])

    def test_competition_control_failure_retained(self):
        value, expected, launch = fixture(mode='competition')
        for phase in ['end', 'restored']:
            value['worker'][phase]['thread_times'][3] = 400000
        result = O.validate(value, expected, launch)
        self.assertEqual(1, len(result['failures']))
        self.assertEqual(40, result['worker']['thread_ms'])

    def test_signed_negative_accounting_not_clamped(self):
        value, expected, launch = fixture()
        for phase in ['end', 'restored']:
            value['main'][phase]['thread_times'][3] = 3156250
        result = O.validate(value, expected, launch)
        self.assertEqual(-15.625, result['main']['signed_wall_minus_thread_ms'])
        self.assertEqual([], result['failures'])

    def test_pinned_inventory_checks_every_byte_and_member(self):
        with tempfile.TemporaryDirectory() as name:
            folder = Path(name)
            (folder/'input').write_bytes(b'original')
            O.save(folder/'manifest.json', O.inventory(folder))
            digest = O.sha(folder/'manifest.json')
            O.pinned(folder, digest)
            (folder/'input').write_bytes(b'changed')
            with self.assertRaises(ValueError):
                O.pinned(folder, digest)
            (folder/'input').write_bytes(b'original')
            (folder/'extra').write_bytes(b'extra')
            with self.assertRaises(ValueError):
                O.pinned(folder, digest)
            with self.assertRaises(ValueError):
                O.pinned(folder, '0'*64)

    def test_manifest_path_escape_rejected(self):
        for member in ['../input', '/input', 'C:/input', 'sub\\input']:
            with self.subTest(member=member), tempfile.TemporaryDirectory() as name:
                folder = Path(name)
                O.save(folder/'manifest.json', {member: '0'*64})
                with self.assertRaises(ValueError):
                    O.pinned(folder, O.sha(folder/'manifest.json'))

    def test_live_exit_time_is_retained_without_interpretation(self):
        value, expected, launch = fixture(mode='competition')
        for role in ['main', 'worker']:
            for i, phase in enumerate(O.PHASES):
                value[role][phase]['thread_times'][1] = 2**64-1-i
                value[role][phase]['process_times'][1] = i+17
        original = copy.deepcopy(value)
        self.assertEqual([], O.validate(value, expected, launch)['failures'])
        self.assertEqual(original, value)

    def test_raw_filetime_must_fit_u64(self):
        for wrong in [-1, 2**64]:
            with self.subTest(wrong=wrong):
                self.check_rejected(lambda x: x['main']['start']['thread_times'].__setitem__(1, wrong))

    def test_readonly_replay_pins_original_sources_while_execution_requires_current(self):
        with tempfile.TemporaryDirectory() as name:
            folder = Path(name)
            (folder/'source').mkdir()
            for member in O.SOURCES:
                (folder/'source'/member).write_bytes(b'frozen historical input')
            digests = {n: O.sha(folder/'source'/n) for n in O.SOURCES}
            O.save(folder/'plan.json', dict(policy=O.policy(), sources=digests))
            O.save(folder/'manifest.json', O.inventory(folder))
            digest = O.sha(folder/'manifest.json')
            O.prepared(folder, digest, match_current=False)
            with self.assertRaises(ValueError):
                O.prepared(folder, digest)
            (folder/'source/execution.rs').write_bytes(b'changed')
            with self.assertRaises(ValueError):
                O.prepared(folder, digest, match_current=False)

    def test_exact_record_fields_reject_omission_and_insertion(self):
        self.check_rejected(lambda x: x['main']['start'].pop('cycles'))
        self.check_rejected(lambda x: x.update(qualified=True))


if __name__ == '__main__':
    unittest.main()
