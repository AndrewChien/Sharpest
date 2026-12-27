import copy,tempfile,unittest
from pathlib import Path
import study

class ProtocolTests(unittest.TestCase):
    def test_candidate_api_changes_only_the_two_transcoder_routes(self):
        text='Sharpest.Text.UtfTranscoder.TryDecodeUtf8Into(s,d,out w,out e);Sharpest.Text.UtfTranscoder.TryEncodeUtf8Into(s,d,out w,out e);'
        changed=study.candidate_api(text)
        self.assertIn('UtfTranscoderAsciiCandidate.TryDecodeUtf8Into',changed)
        self.assertIn('UtfTranscoderAsciiCandidate.TryEncodeUtf8Into',changed)
        self.assertEqual(changed,text.replace('UtfTranscoder.','UtfTranscoderAsciiCandidate.'))
        for bad in ['',text+text,text.split(';')[0],text.replace('TryEncodeUtf8Into','Other')]:
            with self.assertRaises(ValueError):study.candidate_api(bad)

    def test_candidate_build_contract_requires_explicit_complete_sources(self):
        with tempfile.TemporaryDirectory() as directory:
            folder=Path(directory);source=folder/'source';source.mkdir()
            original='Sharpest.Text.UtfTranscoder.TryDecodeUtf8Into(s,d,out w,out e);Sharpest.Text.UtfTranscoder.TryEncodeUtf8Into(s,d,out w,out e);'
            (source/'Api.sp').write_text(original,encoding='utf-8')
            study.save(folder/'versions.json',dict(variant='baseline'))
            self.assertEqual([p.name for p in study.sharpest_sources(folder)],['Api.sp','Utf8.sp','UtfTranscoder.sp'])
            study.save(folder/'versions.json',dict(variant='ascii-prefix'))
            with self.assertRaises(ValueError):study.sharpest_sources(folder)
            (source/'AsciiPrefixCandidate.sp').write_text('candidate',encoding='utf-8')
            (source/'CandidateApi.sp').write_text(study.candidate_api(original),encoding='utf-8')
            self.assertEqual([p.name for p in study.sharpest_sources(folder)],['CandidateApi.sp','Utf8.sp','UtfTranscoder.sp','AsciiPrefixCandidate.sp'])
            for variant in ['baseline','unknown']:
                study.save(folder/'versions.json',dict(variant=variant))
                with self.assertRaises(ValueError):study.sharpest_sources(folder)
            study.save(folder/'versions.json',dict(variant='ascii-prefix'))
            (source/'CandidateApi.sp').write_text(original,encoding='utf-8')
            with self.assertRaises(ValueError):study.sharpest_sources(folder)

    def test_explicit_cpu_and_backend_feature_contract(self):
        text='target triple = "x86_64-pc-windows-msvc"\nattributes #1 = { "target-cpu"="x86-64" "target-features"="'+study.FEATURES+'" }'
        study.ir_features(text)
        for bad in [text.replace('+sse3','+avx'),text.replace('x86-64','x86-64-v3'),text.replace('+cx16,',''),text.replace('windows','linux')]:
            with self.assertRaises(ValueError):study.ir_features(bad)
        self.assertEqual(study.policy()['backend_features'],study.FEATURES)
        self.assertEqual(study.policy()['rust_features'],'+cmpxchg16b,+sse,+sse2,+sse3')

    def test_strict_oracle_and_capacity_priority(self):
        self.assertEqual(study.oracle(0,bytes.fromhex('41eda080')),(b'',1))
        self.assertEqual(study.oracle(1,bytes.fromhex('410000d8')),(b'',1))
        result=study.expected(dict(kind=0,source='41ff',capacity=0,alias='separate'))
        self.assertEqual((result['result'],result['written'],result['error']),(0,0,1))

    def test_ordered_alias_copyback_and_tail(self):
        case=dict(kind=0,source='41',capacity=4,alias='same');result=study.expected(case)
        self.assertEqual((result['written'],result['error']),(-1,-1))
        self.assertEqual(bytes.fromhex(result['destination'])[16:24],b'A\0'+b'\xa5'*6)
        case['alias']='destination';result=study.expected(case)
        self.assertEqual(bytes.fromhex(result['destination'])[16:24],b'\x01\0\0\0'+b'\xa5'*4)

    def test_complete_comparator_rejects_all_state_and_buffer_damage(self):
        expected=[study.expected(dict(kind=1,source='4100',capacity=4,alias='separate'))]
        for field in ['result','written','error','source','destination']:
            bad=copy.deepcopy(expected)
            if field in ['source','destination']:
                for at in [0,len(bad[0][field])//2,len(bad[0][field])-2]:
                    changed=copy.deepcopy(bad);text=changed[0][field];changed[0][field]=text[:at]+('00' if text[at:at+2]!='00' else 'ff')+text[at+2:]
                    with self.assertRaises(ValueError):study.compare(changed,expected)
            else:
                bad[0][field]+=1
                with self.assertRaises(ValueError):study.compare(bad,expected)

if __name__=='__main__':unittest.main()
