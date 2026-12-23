"""Independently verify borrowed iteration against Rust and the saved actual images."""
import argparse
import json
import runpy
from pathlib import Path

shared=runpy.run_path(str(Path(__file__).with_name('verify-ref-local-codegen.py')))
require,sha=shared['require'],shared['sha256']
exports=('integers','mutate','nodes')

def oracle(export,count,seed):
    if count<0: return -1
    if export=='integers':
        return sum((seed+17*i)&65535 for i in range(count))&65535
    if export=='mutate':
        return sum((((3*((seed+17*i)&65535)+((seed-3*i)&65535))&65535)^((seed-3*i)&65535)) for i in range(count//4,count))&65535
    return (sum((i+1)*((seed+17*i)&65535) for i in range(min(count,seed&15)))+count+((seed&65535) if count else 0))&65535


def verify(directory):
    summary=json.loads((directory/'summary.json').read_text(encoding='utf-8-sig'))
    require(summary['PrimaryBaseline']=='Rust' and summary['FullAcceptance'] is False,'wrong acceptance scope')
    for name,digest in summary['SHA256'].items():
        normalized=name.replace(chr(92),'/')
        path=directory/(normalized if normalized=='outputs.json' or normalized.startswith('native/') else 'sources/'+normalized)
        require(sha(path.read_bytes())==digest,f'fingerprint mismatch: {path}')
    outputs=json.loads((directory/'outputs.json').read_text(encoding='utf-8-sig'))
    cases={(implementation,export,count,seed) for implementation in ('Sharpest','Rust') for export in exports
           for count in (-1,0,1,2,31,257,4096) for seed in (-2147483648,-17,0,7,2147483647)}
    require(len(outputs)==summary['ValidatedOutputs']==len(cases),'incomplete output count')
    for item in outputs:
        key=(item['Implementation'],item['Export'],item['Count'],item['Seed'])
        require(key in cases,f'duplicate or unexpected output: {key}')
        cases.remove(key)
        require(item['Actual']==item['Expected']==oracle(*key[1:]),f'wrong output: {key}')
    native=directory/'native'
    images={name:shared['pe_text'](native/(name+'.dll'),exports)[1] for name in ('sharpest','rust')}
    manifest=json.loads((native/'codegen/manifest.json').read_text(encoding='utf-8-sig'))
    require(manifest['PrimaryBaseline']=='Rust','wrong disassembly baseline')
    for item in manifest['Binaries']:
        require(sha((native/(item['Implementation']+'.dll')).read_bytes())==item['SHA256'],'disassembly image mismatch')
    return {'PrimaryBaseline':'Rust','FullAcceptance':False,'VerifiedOutputs':len(outputs),'VerifiedFingerprints':len(summary['SHA256']),
            'Images':images,'OptimizedIR':{'Sharpest':shared['ir_functions'](native/'sharpest.codegen.ll','sharpest_export_',exports),
                                         'Rust':shared['ir_functions'](native/'rust.ll','',exports)},
            'VerifierSHA256':sha(Path(__file__).read_bytes()),'SharedVerifierSHA256':sha(Path(__file__).with_name('verify-ref-local-codegen.py').read_bytes()),
            'Scope':'Borrowed array/list/view iteration with mutable and readonly elements; no timing, process-memory or full language claim.'}

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path)
    parser.add_argument('--save',action='store_true')
    args=parser.parse_args()
    text=json.dumps(verify(args.directory.resolve()),ensure_ascii=False,indent=2)
    if args.save:
        with (args.directory/'codegen-verification.json').open('x',encoding='utf-8') as output: output.write(text+'\n')
    print(text)
