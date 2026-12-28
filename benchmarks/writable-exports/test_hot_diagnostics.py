import gzip,json,math,struct,tempfile,unittest
from pathlib import Path
from unittest.mock import patch
import hot_diagnostics as diagnostic
import hot_timing as timing


def group(ratio=1,drift=1,gap=3):
    rows=[];at=100
    # A forward/reverse pair experiences a geometric trend. The mirrored ratio
    # must cancel it rather than taking an arithmetic average of the ratios.
    for ordinal,side in enumerate([0,1,2,3,3,2,1,0]):
        duration=(ratio if side==1 else 1)*10*drift**ordinal
        rows.append(dict(ordinal=ordinal,case=0,sample=ordinal//4,side=side,
            start_qpc=at,end_qpc=at+duration,wall_ms=duration,thread_100ns=0,process_100ns=0,
            wall_minus_thread_ms=duration))
        at+=duration+gap
    return rows


class DiagnosticTests(unittest.TestCase):
    def test_mirroring_cancels_log_trend_without_removing_windows(self):
        rows=group(ratio=2,drift=1.1)
        pair=diagnostic.mirror_pairs(rows,1000)[0]
        self.assertAlmostEqual(pair['b_over_a'],2)
        self.assertNotAlmostEqual((pair['forward_b_over_a']+pair['reverse_b_over_a'])/2,2)
        self.assertEqual(pair['ordinals'],list(range(8)))
        self.assertEqual(pair['between_windows_ms'],21)
        self.assertAlmostEqual(pair['span_ms'],pair['timed_ms']+21)

    def test_order_identity_and_overlapping_windows_are_rejected(self):
        for change in ['side','case','sample','overlap','missing']:
            rows=group()
            if change=='overlap':rows[1]['start_qpc']=rows[0]['start_qpc']
            elif change=='missing':rows.pop()
            else:rows[-1][change]=7
            with self.subTest(change=change),self.assertRaises(ValueError):diagnostic.mirror_pairs(rows,1000)

    def test_coarse_cpu_counters_remain_signed_observations(self):
        rows=group();rows[0].update(thread_100ns=156250,process_100ns=312500,wall_minus_thread_ms=-5.625)
        result=diagnostic.clocks(rows)
        self.assertEqual(result['windows'],8)
        self.assertEqual(result['thread'],dict(zero_windows=7,minimum_positive_100ns=156250,observed_delta_gcd_100ns=156250))
        self.assertEqual(result['process']['minimum_positive_100ns'],312500)
        self.assertEqual(result['negative_wall_minus_thread_windows'],1)
        self.assertEqual(diagnostic.clocks(group())['thread']['minimum_positive_100ns'],None)

    def test_record_extraction_preserves_cpu_fields_and_nonstandard_frequency(self):
        with tempfile.TemporaryDirectory() as name:
            folder=Path(name);meta=dict(Frequency=2000);payload=json.dumps(meta).encode()
            data=bytearray(timing.STREAM_MAGIC+struct.pack('<I',len(payload))+payload)
            for i,(case,sample,side) in enumerate(timing.sequence(0)):
                c=timing.cases()[case]
                data+=timing.ROW.pack(case,sample,side,c['calls'],100+i*4,102+i*4,156250 if i==0 else 0,312500,2,2)
                data+=struct.pack('<I',1)+timing.RUN.pack(c['result'],c['written'],c['error'],0,c['calls'])
            data+=b'UTFBFEND'+struct.pack('<Iq',2400,100+2400*4)
            path=folder/'0.bin.gz';path.write_bytes(gzip.compress(data))
            rows=diagnostic.read_windows(folder,0,meta)
            self.assertEqual(len(rows),2400)
            self.assertEqual((rows[0]['wall_ms'],rows[0]['thread_ms'],rows[0]['process_ms']),(1,15.625,31.25))
            self.assertEqual(rows[0]['wall_minus_thread_ms'],-14.625)
            with self.assertRaises(ValueError):diagnostic.read_windows(folder,0,dict(Frequency=1000))
            for damaged in [data[:-1],data+b'x']:
                path.write_bytes(gzip.compress(damaged))
                with self.assertRaises(ValueError):diagnostic.read_windows(folder,0,meta)

    def test_all_process_case_pairs_and_zero_count_orders_remain_visible(self):
        processes=[];times=[]
        for index in range(7):
            rows=[];one={}
            for ordinal,(case,sample,side) in enumerate(timing.sequence(index)):
                duration=2 if side==1 else 1
                rows.append(dict(ordinal=ordinal,case=case,sample=sample,side=side,
                    start_qpc=10+ordinal*4,end_qpc=10+ordinal*4+duration,wall_ms=duration,
                    thread_100ns=0,process_100ns=0,wall_minus_thread_ms=duration))
                one[case,sample,side]=duration/1000
            processes.append((dict(Frequency=1000,PID=index+1,TID=1,LoadOrder=timing.ORDERS[index],HostBase=1,LoopEntry=2,Modules=[]),rows));times.append(one)
        families=timing.summarize(times)
        verification=dict(manifest_sha256='hash',verification=dict(recorded_source_sha256='source'),
            calibrated=False,adoption_passed=False,adoption_failures=['A/A qualification'],calibration_failures=[],short_windows=[],families=families)
        report=diagnostic.summarize(processes,verification)
        self.assertFalse(report['verified']['adoption_passed'])
        self.assertEqual(report['clocks']['windows'],16800)
        self.assertEqual(len(report['aa_cases']),50)
        self.assertTrue(all(len(c['processes'])==7 and all(len(p['pairs'])==6 for p in c['processes']) for c in report['aa_cases']))
        self.assertEqual(len(report['schedule']['all_forward_orders']),24)
        self.assertEqual(sum(r['count'] for r in report['schedule']['all_forward_orders']),2100)
        self.assertEqual(sum(r['count']==0 for r in report['schedule']['all_forward_orders']),0)
        self.assertEqual(report['schedule']['positions_by_role'],dict.fromkeys(timing.SIDES,[1050]*4))
        self.assertEqual({s:sum(counts) for s,counts in report['schedule']['positions_by_role'].items()},dict.fromkeys(timing.SIDES,4200))
        for c in report['aa_cases']:self.assertTrue(all(math.isclose(p['b_over_a'],2) for p in c['processes']))
        verification['families']['b/a']['cases'][0]['process_logs'][0]=0
        with self.assertRaisesRegex(ValueError,'official per-process estimator'):diagnostic.summarize(processes,verification)

    def test_verifier_failure_prevents_diagnostic_extraction(self):
        with patch.object(timing,'verify',side_effect=ValueError('invalid frozen record')),patch.object(diagnostic,'read_windows') as read:
            with self.assertRaisesRegex(ValueError,'invalid frozen record'):diagnostic.diagnose(Path('unused'))
            read.assert_not_called()


if __name__=='__main__':unittest.main()
