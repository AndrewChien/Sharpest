"""Decode and verify every timed output; compare independent process medians against Rust."""
import argparse,base64,gzip,hashlib,itertools,json,math,random,statistics,struct
from pathlib import Path

CASES={('integers',257):8192,('integers',65536):64,('mutate',257):8192,('mutate',65536):64,('nodes',257):128,('nodes',4096):8}

def oracle(export,count,seed):
    if export=='integers':return sum((seed+17*i)&65535 for i in range(count))&65535
    if export=='mutate':return sum((((3*((seed+17*i)&65535)+((seed-3*i)&65535))&65535)^((seed-3*i)&65535)) for i in range(count//4,count))&65535
    return (sum((i+1)*((seed+17*i)&65535) for i in range(min(count,seed&15)))+count+((seed&65535) if count else 0))&65535

def analyze(root):
    sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest().upper()
    medians={};checked=0;pids=set();frequencies=set()
    for i,impl in itertools.product(range(7),['Sharpest','Rust','BeforeBounds']):
        p=root/'process-sampling'/f'{i}-{impl}.json.gz'
        d=json.loads(gzip.decompress(p.read_bytes()))
        binary=root/('before/sharpest.dll' if impl=='BeforeBounds' else 'native/'+impl.lower()+'.dll')
        assert d['PrimaryBaseline']=='Rust' and d['FullAcceptance'] is False
        assert d['BinarySHA256']==sha(binary) and d['Implementation']==impl and d['ProcessIndex']==i
        assert d['PID'] not in pids;pids.add(d['PID'])
        assert d['Warmups']==10 and d['SamplesPerCase']==15 and d['HostArchitecture']=='X64'
        assert isinstance(d['StopwatchFrequency'],int) and d['StopwatchFrequency']>0
        frequencies.add(d['StopwatchFrequency'])
        cases={(name,n,j) for name,n in CASES for j in range(15)};values={}
        for s in d['Samples']:
            key=(s['Export'],s['Count'],s['Index']);assert key in cases;cases.remove(key)
            assert s['Seed']==7+s['Index']*13 and s['Calls']==CASES[key[:2]]
            raw=base64.b64decode(s['OutputsLittleEndianBase64'],validate=True)
            assert len(raw)==s['Calls']*4
            expected=oracle(key[0],key[1],s['Seed'])
            assert all(value[0]==expected for value in struct.iter_unpack('<i',raw)),(impl,i,key)
            assert isinstance(s['ElapsedTicks'],int) and s['ElapsedTicks']>0
            ms=s['ElapsedTicks']*1000/d['StopwatchFrequency']
            values.setdefault(key[:2],[]).append(ms);checked+=s['Calls']
        assert not cases
        for key,times in values.items():medians[(impl,i,*key)]=statistics.median(times)
    assert len(frequencies)==1
    order=json.loads((root/'process-sampling/order.json').read_text(encoding='utf-8-sig'))
    expected_order=[{'ProcessIndex':i,'Implementation':impl} for i in range(7) for impl in [['Sharpest','Rust','BeforeBounds'],['Rust','BeforeBounds','Sharpest'],['BeforeBounds','Sharpest','Rust']][i%3]]
    assert order==expected_order
    rng=random.Random(412839);resamples=[[rng.randrange(7) for _ in range(7)] for _ in range(20000)];rows=[]
    for (name,n),calls in CASES.items():
        row={'Export':name,'Count':n,'CallsPerBatch':calls,'ProcessMediansMs':{impl:[medians[(impl,i,name,n)] for i in range(7)] for impl in ['Sharpest','Rust','BeforeBounds']}}
        for base in ['Rust','BeforeBounds']:
            logs=[math.log(medians[('Sharpest',i,name,n)]/medians[(base,i,name,n)]) for i in range(7)]
            dist=sorted(math.exp(sum(logs[j] for j in indices)/7) for indices in resamples)
            row['SharpestOver'+base]={'GeometricMeanPairedProcessRatio':math.exp(statistics.mean(logs)),
                'BonferroniOneSided95Upper':dist[math.ceil((1-0.05/12)*len(dist))-1],
                'BonferroniOneSided95Lower':dist[math.floor(0.05/12*len(dist))]}
        rows.append(row)
    return {'PrimaryBaseline':'Rust','FullAcceptance':False,'IndependentProcesses':21,'CheckedTimedOutputs':checked,
        'Statistics':'7 chronological blocks; 15 samples/case/process; 20000 seeded paired process bootstrap resamples; one-sided 95% bounds Bonferroni-adjusted for 12 comparisons; exploratory on this host only. Batches use fixed calls by workload. Output capture/FFI is inside timing; loading, warmup, checking, encoding, IO and startup are outside.',
        'Results':rows,'Files':{p.name:sha(p) for p in (root/'process-sampling').iterdir() if p.is_file() and p.name!='analysis.json'}}

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path);p.add_argument('--save',action='store_true');a=p.parse_args()
    result=analyze(a.directory.resolve());text=json.dumps(result,indent=2)
    if a.save:
        with (a.directory/'process-sampling/analysis.json').open('x',encoding='utf-8') as f:f.write(text+'\n')
    print(text)
