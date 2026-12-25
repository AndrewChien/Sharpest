"""Independently replay reusable-module outputs, Rust checker statuses and full compiler gate."""
import argparse
from collections import Counter
import gzip
import hashlib
import json
from pathlib import Path
import runpy
import struct
import xml.etree.ElementTree as ET

REFERENCE=runpy.run_path(str(Path(__file__).with_name('verify-fastenshtein.py')))


def require(condition,message):
    if not condition: raise ValueError(message)


def sha(data):
    return hashlib.sha256(data).hexdigest().upper()


def verify(root,worktree=False,overlay=None):
    overlay=overlay or {}
    def raw(name): return overlay.get(name,(root/name).read_bytes())
    def load(name): return json.loads(raw(name).decode('utf-8-sig'))
    origin=load('provenance.json')
    require(origin['PrimaryBaseline']=='Rust' and origin['FreshFullCompilerRegression'] is True,'wrong acceptance scope')
    require(all(origin[key] is False for key in ('FullAcceptance','TimingMeasured','ProcessMemoryMeasured')),'overstated acceptance')
    for name,value in origin['SourceSHA256'].items():
        require(sha(raw('sources/'+name))==value,'source differs: '+name)
        if worktree: require(sha(Path(name).read_bytes())==value,'worktree differs: '+name)
    for name,value in origin['Images'].items():
        require(sha(raw(name))==value,'image differs: '+name)
    require(sha(raw('verification/prior.trx'))==origin['PriorTrxSHA256'],'prior gate differs')
    # The independent generator covers all 65,536 code units, including unpaired surrogates.
    data=gzip.decompress(raw('records/csharp.bin.gz'))
    statuses=gzip.decompress(raw('records/native-status.bin.gz'))
    offset=count=0
    for a,b in REFERENCE['inputs']():
        encoded=struct.pack('<i'+'H'*len(a),len(a),*a)+struct.pack('<i'+'H'*len(b),len(b),*b)
        require(data[offset:offset+len(encoded)]==encoded,'input corpus differs at '+str(count))
        offset+=len(encoded)
        expected=REFERENCE['oracle'](a,b)
        values=struct.unpack_from('<10i',data,offset); offset+=40
        require(values==(len(a),*([expected,0,len(a)]*3)),'original CSharp scalar differs at '+str(count))
        require(statuses[16*count:16*(count+1)]==bytes(16),'native checker differs at '+str(count))
        count+=1
    require(count==262864 and offset==len(data) and len(statuses)==16*count,'trailing or truncated corpus')
    calibration=load('calibration.json')
    require(calibration==dict(WrongExpected=[2]*4,Inputs=count,Configurations=['sharpest-dev','rust-dev','sharpest-release','rust-release'],Rounds=3),'calibration differs')
    gate=load('verification/inputs.json')
    require(gate['Before']==gate['After'] and len(gate['Before'])>600,'gate inputs changed or incomplete')
    for name,value in gate['Before'].items():
        if name in origin['SourceSHA256']: require(origin['SourceSHA256'][name]==value,'gate/source differs')
        else:
            target='verification/Sharpest.Compiler.Tests.dll' if name.endswith('/Sharpest.Compiler.Tests.dll') else 'compiler/'+Path(name).name
            require(sha(raw(target))==value,'gate assembly differs: '+name)
    def results(name):
        elements=[e for e in ET.fromstring(raw(name)).iter() if e.tag.endswith('UnitTestResult')]
        require(elements and all(e.attrib['outcome']=='Passed' for e in elements),'failed or empty TRX: '+name)
        return Counter(e.attrib['testName'] for e in elements)
    full=results('verification/sharpest.trx')
    prior=results('verification/prior.trx')
    require(not prior-full,'prior tests missing')
    focused=results('verification/owned-reusable-final.trx')
    require(not focused-full,'focused tests differ from fresh full gate')
    log=raw('verification/verify.log').decode('utf-8-sig')
    require(log.count('已生成 ')==30 and '验证通过：构建、回归套件与原生示例。' in log,'native example gate incomplete')
    require('fastenshtein-reusable.exe' in log,'reusable example missing')
    heap=runpy.run_path(str(Path(__file__).with_name('reusable-fastenshtein-heap.py')))['verify'](root,raw,require)
    if (root/'archive.json').exists() and not overlay:
        manifest=load('archive.json')
        actual={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file() and p.name!='archive.json'}
        require(set(manifest['Files'])==actual,'archive file set differs')
        for name,value in manifest['Files'].items(): require(sha(raw(name))==value,'archive differs: '+name)
    return dict(PrimaryBaseline='Rust',FullAcceptance=False,TimingMeasured=False,ProcessMemoryMeasured=False,
        FreshFullCompilerRegression=True,HeapObservation=heap,Inputs=count,CSharpScalarOutputs=10*count,
        NativeCheckerOutcomes=4*count,NativeDistanceChecksInsideWrapper=4*count*9,
        FullTests=full.total(),PriorTests=prior.total(),NewTests=(full-prior).total(),FocusedTests=focused.total(),
        NativeExamples=30,GateInputs=len(gate['Before']),SourceFingerprints=len(origin['SourceSHA256']),ImageFingerprints=len(origin['Images']))


def damage_checks(root):
    cases=[]
    def changed(name,mutate):
        value=json.loads((root/name).read_text(encoding='utf-8-sig')); mutate(value)
        return json.dumps(value).encode()
    data=bytearray(gzip.decompress((root/'records/csharp.bin.gz').read_bytes()))
    data[8:12]=struct.pack('<i',1)
    cases.append(('wrong CSharp scalar','records/csharp.bin.gz',gzip.compress(data)))
    cases.append(('truncated CSharp','records/csharp.bin.gz',gzip.compress(data[:8])))
    data=bytearray(gzip.decompress((root/'records/native-status.bin.gz').read_bytes())); data[0]=1
    cases.append(('wrong native outcome','records/native-status.bin.gz',gzip.compress(data)))
    cases.append(('truncated native','records/native-status.bin.gz',gzip.compress(data[:-16])))
    cases.append(('calibration','calibration.json',changed('calibration.json',lambda d:d['WrongExpected'].__setitem__(0,0))))
    cases.append(('gate after','verification/inputs.json',changed('verification/inputs.json',lambda d:d['After'].clear())))
    cases.append(('failed gate','verification/sharpest.trx',(root/'verification/sharpest.trx').read_bytes().replace(b'outcome="Passed"',b'outcome="Failed"',1)))
    cases.append(('source','sources/modules/Fastenshtein/ReusableLevenshtein.sp',b'wrong source'))
    cases.append(('binary','native/release/sharpest.dll',b'wrong binary'))
    cases.append(('scope','provenance.json',changed('provenance.json',lambda d:d.__setitem__('FullAcceptance',True))))
    for label,field in [('allocation count','Allocations'),('payload','TotalRequestedBytes'),('leak','RemainingBlocks')]:
        cases.append(('heap '+label,'heap/sharpest.json',changed('heap/sharpest.json',lambda d,key=field:d['Rows'][0]['Heap'].__setitem__(key,1))))
    cases.append(('heap calibration','heap/sharpest.json',changed('heap/sharpest.json',lambda d:d['Rows'][0]['Calibration'].__setitem__('AllocationHistogram',{}))))
    cases.append(('heap wrong expected','heap/sharpest.json',changed('heap/sharpest.json',lambda d:d['Rows'][0].__setitem__('WrongExpected',0))))
    cases.append(('heap input','heap/inputs.bin',b'wrong input'))
    rejected=[]
    for label,name,value in cases:
        try: verify(root,overlay={name:value})
        except (ValueError,struct.error,ET.ParseError): rejected.append(label)
        else: raise ValueError('corruption accepted: '+label)
    return rejected


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('archive',type=Path)
    parser.add_argument('--worktree',action='store_true')
    parser.add_argument('--damage-checks',action='store_true')
    args=parser.parse_args()
    result=verify(args.archive,args.worktree)
    if args.damage_checks: result['RejectedCorruptions']=damage_checks(args.archive)
    print(json.dumps(result,ensure_ascii=False,indent=2))
