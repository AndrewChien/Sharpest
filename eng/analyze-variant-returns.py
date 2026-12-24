"""Verify every recorded native output and compare independent process medians."""
import argparse,base64,gzip,hashlib,itertools,json,math,random,statistics,struct
from pathlib import Path

CASES={('fields',257):8192,('fields',65536):128,('owned',257):16,('recursive',257):512}


def oracle(export,rounds,seed):
    if rounds<0:
        return -1
    if export=='fields':
        # Sum the affine contribution, then replace every sixteenth element by 31.
        # All intermediate masks disappear modulo 65536; 17 == 1 modulo 16.
        total=18*(rounds*seed+17*rounds*(rounds-1)//2)+22*rounds
        first=(-seed)%16
        count=max(0,(rounds-1-first)//16+1)
        missing=count*(seed+17*first)+272*count*(count-1)//2
        return (total+9*count-18*missing)%65536
    if export=='recursive':
        # Evaluate an explicit chain, independently of the closed-form host check.
        total=0
        for step in range(rounds):
            input=(seed+17*step)%65536
            chain=list(range(input,input+5+input%4))
            last=chain[-1]+1
            if last%16==0:
                total+=31
            else:
                x=(3*last+1)%65536
                for ancestor in reversed(chain):x=(x+ancestor)%65536
                total+=x+3*((5*last+7)%65536)
        return total%65536
    if export!='owned':
        raise ValueError(export)
    total=0
    for step in range(rounds):
        start=seed+step
        count,fail=3+start%8,(start//16)%16
        total+=31 if fail<count else sum((i+1)*((start+17*i)%65536) for i in range(count))
    return total%65536


def analyze(root):
    sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest().upper()
    medians={};checked=0;pids=set();frequencies=set()
    for i,impl in itertools.product(range(7),['Sharpest','Rust','Before']):
        path=root/'process-sampling'/f'{i}-{impl}.json.gz'
        data=json.loads(gzip.decompress(path.read_bytes()))
        binary=root/('before/sharpest.dll' if impl=='Before' else 'native/'+impl.lower()+'.dll')
        assert data['PrimaryBaseline']=='Rust' and data['FullAcceptance'] is False
        assert data['BinarySHA256']==sha(binary) and data['Implementation']==impl and data['ProcessIndex']==i
        assert data['RecursiveBinarySHA256']==sha(root/'recursive/native'/f'{impl.lower()}.dll')
        assert data['PID'] not in pids;pids.add(data['PID'])
        assert data['Warmups']==10 and data['SamplesPerCase']==15 and data['HostArchitecture']=='X64'
        assert isinstance(data['StopwatchFrequency'],int) and data['StopwatchFrequency']>0
        frequencies.add(data['StopwatchFrequency'])
        cases={(name,n,j) for name,n in CASES for j in range(15)};values={}
        for sample in data['Samples']:
            key=sample['Export'],sample['Rounds'],sample['Index']
            assert key in cases;cases.remove(key)
            assert sample['Seed']==7+sample['Index']*13 and sample['Calls']==CASES[key[:2]]
            raw=base64.b64decode(sample['OutputsLittleEndianBase64'],validate=True)
            assert len(raw)==sample['Calls']*4
            expected=oracle(key[0],key[1],sample['Seed'])
            assert all(value[0]==expected for value in struct.iter_unpack('<i',raw)),(impl,i,key)
            assert isinstance(sample['ElapsedTicks'],int) and sample['ElapsedTicks']>0
            ms=sample['ElapsedTicks']*1000/data['StopwatchFrequency']
            values.setdefault(key[:2],[]).append(ms);checked+=sample['Calls']
        assert not cases
        for key,times in values.items():medians[(impl,i,*key)]=statistics.median(times)
    assert len(frequencies)==1
    order=json.loads((root/'process-sampling/order.json').read_text(encoding='utf-8-sig'))
    orders=[['Sharpest','Rust','Before'],['Rust','Before','Sharpest'],['Before','Sharpest','Rust']]
    assert order==[{'ProcessIndex':i,'Implementation':impl} for i in range(7) for impl in orders[i%3]]
    rng=random.Random(610273)
    resamples=[[rng.randrange(7) for _ in range(7)] for _ in range(20000)]
    rows=[]
    for (name,n),calls in CASES.items():
        row={'Export':name,'Rounds':n,'CallsPerBatch':calls,
             'ProcessMediansMs':{impl:[medians[(impl,i,name,n)] for i in range(7)] for impl in ['Sharpest','Rust','Before']}}
        for baseline in ['Rust','Before']:
            logs=[math.log(medians[('Sharpest',i,name,n)]/medians[(baseline,i,name,n)]) for i in range(7)]
            distribution=sorted(math.exp(sum(logs[j] for j in indices)/7) for indices in resamples)
            row['SharpestOver'+baseline]={'GeometricMeanPairedProcessRatio':math.exp(statistics.mean(logs)),
                'BonferroniOneSided95Upper':distribution[math.ceil((1-0.05/8)*len(distribution))-1],
                'BonferroniOneSided95Lower':distribution[math.floor(0.05/8*len(distribution))]}
        rows.append(row)
    return {'PrimaryBaseline':'Rust','FullAcceptance':False,'IndependentProcesses':21,'CheckedTimedOutputs':checked,
        'Statistics':'7 chronological blocks; 15 samples/case/process; 20000 seeded paired process bootstrap resamples; one-sided 95% bounds Bonferroni-adjusted for 8 comparisons. Exploratory on this host. Batches use fixed calls. FFI and output capture are inside timing; startup, loading, warmup, checking, encoding and IO are outside. Each process loads two DLLs of one implementation. No process-memory claim.',
        'Results':rows,'Files':{p.name:sha(p) for p in (root/'process-sampling').iterdir() if p.is_file() and p.name!='analysis.json'}}


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path)
    parser.add_argument('--save',action='store_true')
    args=parser.parse_args()
    result=analyze(args.directory.resolve())
    text=json.dumps(result,indent=2)
    if args.save:
        with (args.directory/'process-sampling/analysis.json').open('x',encoding='utf-8') as output:output.write(text+'\n')
    print(text)
