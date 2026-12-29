import datetime
import io
import json
from pathlib import Path
import struct
import tempfile
import unittest

import diagnose as D


def fixture():
    cases = [dict(Calls=48, Expected=i) for i in range(46)]
    recorded = Path('C:/fixed-test')
    start = datetime.datetime(2026, 12, 29, tzinfo=datetime.timezone.utc)
    launch = dict(pid=77, started_utc=start.isoformat(), completed_utc=(start + datetime.timedelta(hours=1)).isoformat())
    meta = dict(Carrier='Native', Mode='smoke', ProcessIndex=0, Warmups=1, Samples=1, Epochs=1,
                SamplesPerEpoch=1, ChunksPerSide=48, PID=77, TID=88,
                ProcessCreationFileTime=int((start.timestamp() + 11644473600) * 10000000),
                AffinityMask=4, PreviousAffinityMask=15, ClrModuleHandles=[0]*3, Frequency=1000000,
                StartQpc=1, OutputCapacity=48, OutputBuffers=[0x100000+i*0x10000 for i in range(5)],
                Host=str(recorded/'inputs/host.exe'), HostBase=0x400000, LoopEntry=0x401010)
    em = dict(Epoch=0, LoadOrder=list(range(5)), StartQpc=2, Modules=[
        dict(Name=s, Base=D.C.PE.BASES[i], Export=D.C.PE.BASES[i]+0x1000,
             Path=str(D.C.fixed_path(recorded/'inputs', i, s))) for i, s in enumerate(D.C.SIDES)])
    out = io.BytesIO()
    positions = {}
    def rec(value):
        raw = json.dumps(value).encode()
        out.write(struct.pack('<I', len(raw))+raw)
    out.write(b'FSCH245A')
    positions['meta'] = out.tell()
    rec(meta)
    positions['epoch'] = out.tell()
    rec(em)
    tick = 2
    for ci, (case, sample) in enumerate(D.C.groups(0, 1)):
        chunks = D.C.chunks(0, case, sample, 48)
        duration = sum(3+100+side for side, _, _, _ in chunks)
        if ci == 0:
            positions['group'] = out.tell()
        out.write(D.C.GROUP.pack(case, sample, tick, tick+duration, duration*10+10000, duration*10+10000, 2, 2))
        if ci == 0:
            positions['chunk'] = out.tell()
        for side, offset, count, slot in chunks:
            out.write(D.C.CHUNK.pack(side, offset, count, slot, 3, 100+side))
        if ci == 0:
            positions['output'] = out.tell()
        for _ in range(5):
            out.write(struct.pack('<IiI', 1, cases[case]['Expected'], 48))
        tick += duration
    positions['closure'] = out.tell()
    rec(dict(Epoch=0, CompletedQpc=tick, UnloadedHandles=[0]*5, ClrModuleHandles=[0]*3))
    positions['footer'] = out.tell()
    out.write(b'FSCHEND!'+struct.pack('<IIq', 46, 11040, tick))
    return out.getvalue(), positions, cases, recorded, launch


class DiagnosticTests(unittest.TestCase):
    def setUp(self):
        self.data, self.at, self.cases, self.recorded, self.launch = fixture()

    def parse(self, data=None, launch=None):
        return D.parse_process(io.BytesIO(self.data if data is None else data), 0,
                               self.launch if launch is None else launch, self.cases, self.recorded,
                               {s:dict(RVA=0x1000) for s in D.C.SIDES}, [(0x1000, 0x2000)], smoke=True)

    def patch_record(self, name, mutate):
        at = self.at[name]
        size = struct.unpack_from('<I', self.data, at)[0]
        value = json.loads(self.data[at+4:at+4+size])
        mutate(value)
        raw = json.dumps(value).encode()
        return self.data[:at]+struct.pack('<I', len(raw))+raw+self.data[at+4+size:]

    def test_complete_record_and_all_signed_cpu_differences_retained(self):
        result = self.parse()
        self.assertEqual((46, 11040, 11040), (len(result['rows']), result['chunks'], result['outputs']))
        self.assertEqual({(c,0,s) for c in range(46) for s in range(5)}, set(result['times']))
        self.assertTrue(all(r['wall_minus_thread_ms'] < 0 for r in result['rows']))
        for row in result['rows']:
            self.assertAlmostEqual(-1, row['wall_minus_thread_ms'])
            for side, role in enumerate(row['roles']):
                self.assertAlmostEqual(48*(100+side)/1000, role['service_ms'])
                self.assertAlmostEqual((100+side)/1000, role['median_chunk_ms'])
                self.assertAlmostEqual(1/48, role['largest_chunk_share'])

    def test_long_chunks_remain_in_original_wall_service_sum(self):
        chunks = [dict(side=s, ticks=100, ordinal=i*5+s, buffer=s) for i in range(48) for s in range(5)]
        chunks[0]['ticks'] = 100000
        row = D.summarize_group(0,0,0,0,1,1+sum(x['ticks'] for x in chunks),100,100,1000000,chunks)
        self.assertAlmostEqual(104.7, row['roles'][0]['service_ms'])
        self.assertAlmostEqual(.1, row['roles'][0]['median_chunk_ms'])
        self.assertGreater(row['roles'][0]['largest_chunk_share'], .95)

    def test_wrong_pid_and_affinity_rejected(self):
        for key, value in [('PID', 99), ('AffinityMask', 8), ('ClrModuleHandles', [1,0,0])]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                self.parse(self.patch_record('meta', lambda x:x.update({key:value})))

    def test_changed_base_and_export_together_rejected(self):
        def mutate(x):
            x['Modules'][0]['Base'] += 65536
            x['Modules'][0]['Export'] += 65536
        with self.assertRaisesRegex(ValueError, 'fixed module'):
            self.parse(self.patch_record('epoch', mutate))

    def test_wrong_loading_order_and_unload_rejected(self):
        for name, change in [('epoch',dict(LoadOrder=[1,0,2,3,4])), ('closure',dict(UnloadedHandles=[1,0,0,0,0]))]:
            with self.subTest(name=name), self.assertRaises(ValueError):
                self.parse(self.patch_record(name, lambda x:x.update(change)))

    def test_aliasing_output_buffers_rejected(self):
        with self.assertRaisesRegex(ValueError, 'disjoint buffers'):
            self.parse(self.patch_record('meta', lambda x:x['OutputBuffers'].__setitem__(1,x['OutputBuffers'][0])))

    def test_changed_chunk_order_gap_and_duration_rejected(self):
        for offset, fmt, value in [(0,'<i',99),(16,'<q',-1),(24,'<q',0),(24,'<q',999)]:
            data = bytearray(self.data)
            struct.pack_into(fmt, data, self.at['chunk']+offset, value)
            with self.subTest(offset=offset,value=value), self.assertRaises(ValueError):
                self.parse(data)

    def test_wrong_complete_output_and_missing_call_rejected(self):
        for offset, fmt, value in [(4,'<i',999),(8,'<I',47),(0,'<I',0)]:
            data = bytearray(self.data)
            struct.pack_into(fmt, data, self.at['output']+offset, value)
            with self.subTest(offset=offset), self.assertRaises(ValueError):
                self.parse(data)

    def test_truncation_footer_and_trailing_bytes_rejected(self):
        for data in [self.data[:3], self.data[:-1], self.data+b'x', self.data[:self.at['footer']]+b'BADEND!!'+self.data[self.at['footer']+8:]]:
            with self.subTest(size=len(data)), self.assertRaises(ValueError):
                self.parse(data)

    def test_pinned_archive_checks_bytes_members_and_digest(self):
        with tempfile.TemporaryDirectory() as name:
            folder=Path(name)
            (folder/'input').write_bytes(b'original')
            manifest={'input':D.sha(folder/'input')}
            (folder/'manifest.json').write_text(json.dumps(manifest))
            digest=D.sha(folder/'manifest.json')
            self.assertEqual(manifest, D.archive_inventory(folder,digest))
            (folder/'input').write_bytes(b'changed')
            with self.assertRaises(ValueError):D.archive_inventory(folder,digest)
            (folder/'input').write_bytes(b'original')
            (folder/'extra').write_bytes(b'extra')
            with self.assertRaises(ValueError):D.archive_inventory(folder,digest)
            with self.assertRaises(ValueError):D.archive_inventory(folder,'0'*64)

    def test_archive_path_escape_rejected_before_member_read(self):
        for key in ['../input','/input','C:/input','sub\\input']:
            with self.subTest(key=key), tempfile.TemporaryDirectory() as name:
                folder=Path(name)
                (folder/'manifest.json').write_text(json.dumps({key:'0'*64}))
                with self.assertRaises(ValueError):D.archive_inventory(folder,D.sha(folder/'manifest.json'))

    def test_accounting_keeps_all_windows_and_negative_differences(self):
        rows=[dict(wall_ms=10,thread_ms=12,process_ms=12,wall_minus_thread_ms=-2),
              dict(wall_ms=20,thread_ms=4,process_ms=4,wall_minus_thread_ms=16)]
        self.assertEqual(dict(groups=2,wall_ms=30,thread_ms=16,process_ms=16,signed_wall_minus_thread_ms=14),D.accounting(rows))


if __name__ == '__main__':
    unittest.main()
