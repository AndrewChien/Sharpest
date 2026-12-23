"""Verify every sampled output and compare independent processes; Rust is primary."""
import argparse,hashlib,itertools,json,math,random,statistics
from pathlib import Path

def analyze(root):
    sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest().upper()
    summary=json.loads((root/'summary.json').read_text(encoding='utf-8-sig'))
    oracle=lambda n,s:(s*n*(n+1)//2+17*n*(n-1)*(n+1)//3)&65535
    medians={}; checked=0; pids=set()
    for i,implementation in itertools.product(range(7),['Sharpest','Rust','Before']):
        file=root/'process-sampling'/f'{i}-{implementation}.json'
        data=json.loads(file.read_text(encoding='utf-8-sig'))
        binary=root/('before/sharpest.dll' if implementation=='Before' else 'native/'+implementation.lower()+'.dll')
        assert data['PrimaryBaseline']=='Rust' and data['FullAcceptance'] is False
        assert data['BinarySHA256']==sha(binary)
        assert data['ProcessIndex']==i and data['Implementation']==implementation
        assert data['CallsPerBatch']==32 and data['Warmups']==10
        assert data['PID'] not in pids; pids.add(data['PID'])
        cases=set(itertools.product(['grow','shrink'],[257,65536],range(15)))
        values={}
        for item in data['Samples']:
            key=(item['Export'],item['Count'],item['Index']); assert key in cases; cases.remove(key)
            assert item['Seed']==7+item['Index']*13
            assert len(item['Outputs'])==32 and all(x==oracle(item['Count'],item['Seed']) for x in item['Outputs'])
            assert math.isfinite(item['Milliseconds']) and item['Milliseconds']>0
            values.setdefault(key[:2],[]).append(item['Milliseconds']);checked+=32
        assert not cases
        for key,times in values.items(): medians[(implementation,i,*key)]=statistics.median(times)
    rng=random.Random(93851)
    resamples=[[rng.randrange(7) for _ in range(7)] for _ in range(20000)]
    results=[]
    for export,n in itertools.product(['grow','shrink'],[257,65536]):
        row={'Export':export,'Count':n}
        for impl in ['Sharpest','Rust','Before']:
            row[impl+'MedianBatchMs']=statistics.median(medians[(impl,i,export,n)] for i in range(7))
        for base in ['Rust','Before']:
            logs=[math.log(medians[('Sharpest',i,export,n)]/medians[(base,i,export,n)]) for i in range(7)]
            distribution=sorted(math.exp(sum(logs[j] for j in sample)/7) for sample in resamples)
            row['SharpestOver'+base]={'GeometricMeanPairedProcessRatio':math.exp(statistics.mean(logs)),
                'BonferroniOneSided95Upper':distribution[math.ceil(0.99375*len(distribution))-1]}
        results.append(row)
    return {'PrimaryBaseline':'Rust','FullAcceptance':False,'IndependentProcesses':21,'CheckedTimedOutputs':checked,
        'Statistics':'7 chronological process blocks, 15 samples/case/process, 32 calls/batch; geometric mean paired process median ratios; 20000 seeded bootstrap resamples, 8-comparison Bonferroni one-sided upper; exploratory on this host only.',
        'Results':results,'Files':{p.name:sha(p) for p in (root/'process-sampling').iterdir() if p.is_file() and p.name!='analysis.json'}}

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path);p.add_argument('--save',action='store_true');a=p.parse_args()
    result=analyze(a.directory.resolve());text=json.dumps(result,indent=2)
    if a.save:
        with (a.directory/'process-sampling/analysis.json').open('x',encoding='utf-8') as f:f.write(text+'\n')
    print(text)
