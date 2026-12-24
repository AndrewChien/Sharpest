"""Verify shared-index graph timing records and compare paired processes with Rust."""
import argparse,base64,gzip,hashlib,itertools,json,math,random,statistics,struct
from pathlib import Path
CASES={257:1024,65536:16,1048576:1}
def oracle(n,s):
    if n<=0:return s&65535
    c=s&65535
    for i in range(n):
        l=(i*17+(s&65535))%n;r=(i*31+(s&65535))%n
        v=(i*13+s)&65535;lv=(l*13+s)&65535;rv=(r*13+s)&65535
        c=(c*17+v+lv*3+rv*5)&65535
    return c
def analyze(root):
    root=root.resolve();sampling=root/'process-sampling';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest().upper()
    med={};pids=set();checked=0;freqs=set()
    for i,impl in itertools.product(range(7),('sharpest','rust')):
        d=json.loads(gzip.decompress((sampling/f'{i}-{impl}.json.gz').read_bytes()))
        binary=root.parents[2]/'artifacts'/'shared-graph'/root.name/f'{impl}.dll'
        assert d['PrimaryBaseline']=='Rust' and d['FullAcceptance'] is False
        assert d['Implementation'].lower()==impl and d['ProcessIndex']==i and d['BinarySHA256']==sha(binary)
        assert isinstance(d['PID'],int) and d['PID'] not in pids;pids.add(d['PID'])
        assert d['HostArchitecture']=='X64';f=d['StopwatchFrequency'];assert isinstance(f,int) and f>0;freqs.add(f)
        assert d['SamplesPerCase']==12 and len(d['Samples'])==len(CASES)*12
        pending={(n,j) for n in CASES for j in range(12)};values={}
        for x in d['Samples']:
            key=(x['Count'],x['Index']);assert key in pending;pending.remove(key);n,j=key
            assert x['Seed']==7+j*13 and x['Calls']==CASES[n]
            raw=base64.b64decode(x['OutputsLittleEndianBase64'],validate=True)
            assert len(raw)==x['Calls']*4 and all(v[0]==oracle(n,x['Seed']) for v in struct.iter_unpack('<i',raw))
            assert isinstance(x['ElapsedTicks'],int) and x['ElapsedTicks']>0
            values.setdefault(n,[]).append(x['ElapsedTicks']*1000/f);checked+=x['Calls']
        assert not pending
        for n,t in values.items():med[(impl,i,n)]=statistics.median(t)
    assert len(pids)==14 and len(freqs)==1
    order=json.loads((sampling/'order.json').read_text(encoding='utf-8-sig'))
    expected=[{'ProcessIndex':i,'Implementation':x} for i in range(7) for x in (['sharpest','rust'] if i%2==0 else ['rust','sharpest'])]
    assert order==expected
    rng=random.Random(741123);boots=[[rng.randrange(7) for _ in range(7)] for _ in range(20000)];rows=[]
    for n,calls in CASES.items():
        logs=[math.log(med[('sharpest',i,n)]/med[('rust',i,n)]) for i in range(7)]
        dist=sorted(math.exp(sum(logs[j] for j in b)/7) for b in boots)
        rows.append({'Count':n,'CallsPerBatch':calls,'SharpestProcessMediansMs':[med[('sharpest',i,n)] for i in range(7)],'RustProcessMediansMs':[med[('rust',i,n)] for i in range(7)],'PairedGeometricMeanSharpestOverRust':math.exp(statistics.mean(logs)),'PairedProcessBootstrap95PercentUpper':dist[math.ceil(.95*len(dist))-1]})
    return {'PrimaryBaseline':'Rust','FullAcceptance':False,'IndependentProcesses':len(pids),'CheckedTimedOutputs':checked,'Statistics':'Seven paired chronological blocks; 12 samples per case/process; paired process medians; 20000 seeded paired-process bootstrap resamples; one-sided 95% upper bound. Exploratory on this host only. FFI/output capture timed; load, warmup, checks, encoding, IO, startup excluded.','Results':rows,'Files':{p.name:sha(p) for p in sampling.iterdir() if p.is_file() and p.name!='analysis.json'}}
if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path);p.add_argument('--save',action='store_true');a=p.parse_args();result=analyze(a.directory);rendered=json.dumps(result,indent=2)
    if a.save:
        with (a.directory/'process-sampling'/'analysis.json').open('x',encoding='utf-8') as f:f.write(rendered+'\n')
    print(rendered)
