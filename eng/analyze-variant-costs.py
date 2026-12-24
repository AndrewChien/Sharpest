"""Check every output and compare variant tasks directly with Rust."""
import argparse,base64,gzip,hashlib,itertools,json,math,random,statistics,struct
from pathlib import Path

CASES={(name,n):8192 if n==257 else 128 for name,n in itertools.product(['fields','niche','both','embedded'],[257,65536])}


def oracle(name,n,seed):
    if n<0:return -1
    # Affine sum modulo 65536 with periodically replaced missing values.
    modulus=8 if name=='niche' else 16
    factor,offset=(3,1) if name=='niche' else (18,22)
    total=factor*(n*seed+17*n*(n-1)//2)+offset*n
    first=(-seed)%modulus
    count=max(0,(n-1-first)//modulus+1)
    missing=count*(seed+17*first)+17*modulus*count*(count-1)//2
    return (total+(31-offset)*count-factor*missing)%65536


def analyze(root):
    sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest().upper()
    medians={};checked=0;pids=set();frequency=set()
    for index,impl in itertools.product(range(7),['Sharpest','Rust']):
        data=json.loads(gzip.decompress((root/f'process-sampling/{index}-{impl}.json.gz').read_bytes()))
        assert data['PrimaryBaseline']=='Rust' and data['FullAcceptance'] is False
        assert data['Implementation']==impl and data['ProcessIndex']==index
        assert data['BinarySHA256']==sha(root/f'native/{impl.lower()}.dll')
        assert data['PID'] not in pids;pids.add(data['PID'])
        assert data['Warmups']==10 and data['SamplesPerCase']==15 and data['HostArchitecture']=='X64'
        assert isinstance(data['StopwatchFrequency'],int) and data['StopwatchFrequency']>0
        frequency.add(data['StopwatchFrequency'])
        pending={(name,n,i) for name,n in CASES for i in range(15)};times={}
        for sample in data['Samples']:
            key=sample['Export'],sample['Rounds'],sample['Index']
            assert key in pending;pending.remove(key)
            assert sample['Seed']==7+13*sample['Index'] and sample['Calls']==CASES[key[:2]]
            raw=base64.b64decode(sample['OutputsLittleEndianBase64'],validate=True)
            assert len(raw)==4*sample['Calls']
            expected=oracle(key[0],key[1],sample['Seed'])
            assert all(value[0]==expected for value in struct.iter_unpack('<i',raw)),(impl,index,key)
            assert isinstance(sample['ElapsedTicks'],int) and sample['ElapsedTicks']>0
            times.setdefault(key[:2],[]).append(sample['ElapsedTicks']*1000/data['StopwatchFrequency'])
            checked+=sample['Calls']
        assert not pending
        for key,values in times.items():medians[(impl,index,*key)]=statistics.median(values)
    assert len(frequency)==1
    order=json.loads((root/'process-sampling/order.json').read_text(encoding='utf-8-sig'))
    assert order==[{'ProcessIndex':i,'Implementation':impl} for i in range(7)
                   for impl in (['Sharpest','Rust'] if i%2==0 else ['Rust','Sharpest'])]
    rng=random.Random(452771)
    resamples=[[rng.randrange(7) for _ in range(7)] for _ in range(20000)]
    rows=[]
    for (name,n),calls in CASES.items():
        logs=[math.log(medians[('Sharpest',i,name,n)]/medians[('Rust',i,name,n)]) for i in range(7)]
        values=sorted(math.exp(sum(logs[j] for j in sample)/7) for sample in resamples)
        rows.append({'Export':name,'Rounds':n,'CallsPerBatch':calls,
            'ProcessMediansMs':{impl:[medians[(impl,i,name,n)] for i in range(7)] for impl in ['Sharpest','Rust']},
            'SharpestOverRust':{'GeometricMeanPairedProcessRatio':math.exp(statistics.mean(logs)),
                'BonferroniOneSided95Lower':values[math.floor(0.05/8*len(values))],
                'BonferroniOneSided95Upper':values[math.ceil((1-0.05/8)*len(values))-1]}})
    return {'PrimaryBaseline':'Rust','FullAcceptance':False,'IndependentProcesses':14,'CheckedTimedOutputs':checked,
        'Statistics':'7 chronological pairs, implementation order alternates; 15 samples/case/process; 20000 seeded paired process bootstrap resamples; one-sided 95% bounds Bonferroni-adjusted for 8 comparisons. Fixed calls per batch. FFI and output capture are inside timing; startup, loading, warmup, checking, encoding and IO are outside. Exploratory on this host; no process-memory claim.',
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
