import unittest
from unittest.mock import patch
import protocol

class ProspectiveProtocolTests(unittest.TestCase):
    def report(self,qualified=True,failures=None,kind='formal'):
        return dict(kind=kind,qualified=qualified,qualification_failures=[] if qualified else ['control'],protection_failures=failures or [])
    def test_measurement_qualification_does_not_waive_candidate_failures(self):
        row=protocol.state('candidate',self.report(failures=['parent']))
        self.assertFalse(row['timing_passed']);self.assertEqual(['parent'],row['acceptance_failures']);self.assertFalse(row['eligible'])
    def test_baseline_diagnostics_are_retained_without_mislabeling_adoption(self):
        row=protocol.state('qualification',self.report(failures=['old-baseline']))
        self.assertTrue(row['eligible']);self.assertFalse(row['timing_passed']);self.assertEqual(['old-baseline'],row['baseline_protection_failures'])
    def test_smoke_and_failed_controls_never_qualify_or_accept(self):
        for outer in ['smoke','qualification','candidate']:
            for inner in [self.report(kind='smoke'),self.report(qualified=False)]:
                row=protocol.state(outer,inner);self.assertFalse(row['eligible']);self.assertFalse(row['timing_passed'])
    def test_passing_timing_is_not_a_full_adoption_claim(self):
        self.assertNotIn('accepted',protocol.state('candidate',self.report()))
        self.assertTrue(protocol.state('candidate',self.report())['timing_passed'])
        self.assertFalse(protocol.state('qualification',self.report())['timing_passed'])
    def test_failed_qualification_blocks_rebuild_before_filesystem_output(self):
        with patch.object(protocol,'verify',return_value={'eligible':False}),patch.object(protocol.shutil,'copytree') as copy:
            with self.assertRaises(ValueError):protocol.rebuild(None,None,None)
            copy.assert_not_called()
    def test_failed_qualification_blocks_candidate_before_filesystem_output(self):
        with patch.object(protocol,'verify',return_value={'eligible':False}),patch.object(protocol,'freeze') as freeze:
            with self.assertRaises(ValueError):protocol.candidate(None,None,None)
            freeze.assert_not_called()
    def test_wrong_prepared_inputs_block_candidate_before_output_or_sampling(self):
        with patch.object(protocol,'verify',return_value={'eligible':True}),patch.object(protocol,'candidate_inputs',side_effect=ValueError('wrong prepared')),patch.object(protocol,'freeze') as freeze,patch.object(protocol.CSV,'measure') as measure:
            with self.assertRaises(ValueError):protocol.candidate(None,None,None)
            freeze.assert_not_called();measure.assert_not_called()
    def test_actual_carrier_is_private_and_keeps_fixed_geometry_and_bounds(self):
        policy=protocol.CSV.policy();old=protocol.ORIGINAL_POLICY()
        for key in ['roles','processes','samples','warmups','affinity_cpu','cases','family','chunks_per_side','unit_budget','empty_calls','load_orders','aggregates','statistic','scheduling','qualification']:
            self.assertEqual(old[key],policy[key],key)
        self.assertEqual(240,policy['revision']);self.assertEqual(239,old['revision'])
        self.assertEqual(protocol.SOURCES,protocol.CSV.SOURCES)
    def test_all_original_guards_still_reject_every_endpoint(self):
        times=[{(c,s,k):100*([1,1,1.11,1][k]) for c in range(28) for s in range(12) for k in range(4)} for _ in range(7)]
        report=protocol.CSV.analyze(times,5)
        self.assertTrue(report['qualified']);self.assertEqual(31,len([f for f in report['protection_failures'] if f['comparison']=='after/rust']))
        self.assertEqual(31,len([f for f in report['protection_failures'] if f['comparison']=='after/before']))

if __name__=='__main__':unittest.main()
