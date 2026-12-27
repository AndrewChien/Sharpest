"""Freeze or replay search protections: prepare/measure/verify <paired-study>.

Keeps the descriptive compare.py protocol intact; freeze this policy before timing.
"""
import argparse
import importlib.util
import json
import math
from pathlib import Path
import statistics

def load(name,path):
    spec=importlib.util.spec_from_file_location(name,path);module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module

COMPARE=load('paired_search',Path(__file__).with_name('compare.py'))
API=load('search_bootstrap',COMPARE.BASE.ROOT/'eng/analyze-csv-scan.py')
require,read,save,sha=COMPARE.require,COMPARE.read,COMPARE.save,COMPARE.sha

def policy():
    return dict(version=1,family=183,aggregates=['all180','char90','byte90'],
        statistic='Seven process medians of 12 paired log ratios; exact 1716 weighted bootstrap compositions; each one-sided alpha=0.05/183, separately per comparison. No joint confidence claim across comparisons or both bounds.',
        criteria='after/before every case and aggregate upper<=1.03; after/Rust every aggregate upper<=1.10. Rust individual upper>1.25 remains listed for explanation, not omitted.',
        scope='Isolated search protection only; full CSV and full language gates remain separate.')

def prepare(folder):
    COMPARE.prepared(folder)
    require(not (folder/'launches.json').exists(),'Freeze protection before sampling')
    save(folder/'protection-plan.json',policy())
    save(folder/'protection-prepared.json',dict(plan_sha256=sha(folder/'protection-plan.json'),paired_sha256=sha(folder/'prepared.json')))

def prepared(folder):
    require(read(folder/'protection-plan.json')==policy(),'Fixed search protection')
    frozen=read(folder/'protection-prepared.json')
    require(frozen==dict(plan_sha256=sha(folder/'protection-plan.json'),paired_sha256=sha(folder/'prepared.json')),'Protection identities')

def bounds(logs):
    require(len(logs)==7 and all(math.isfinite(x) for x in logs),'Seven finite process logs')
    values=sorted((math.exp(sum(a*b for a,b in zip(parts,logs))/7),weight) for parts,weight in API.weights())
    count=7**7;rank=count//(20*183)
    def quantile(at):
        total=0
        for value,weight in values:
            total+=weight
            if total>at:return value
        raise ValueError('Bootstrap rank')
    return dict(Ratio=math.exp(statistics.mean(logs)),Lower=quantile(rank),Upper=quantile(count-rank-1))

def verify(folder):
    prepared(folder);report=COMPARE.verify(folder)
    workers=[read(folder/(str(i)+'.json')) for i in range(7)]
    families={};failures=[];rust_gaps=[]
    for column,name in [(1,'rust'),(2,'before')]:
        logs=[[statistics.median(math.log(sample[0]/sample[column]) for sample in row['samples_ns']) for row in worker['rows']] for worker in workers]
        rows=[dict(width=row['width'],length=row['length'],shape=row['shape'],**bounds([p[i] for p in logs])) for i,row in enumerate(report['rows'])]
        aggregates={n:bounds([statistics.mean(p[i] for i in ids) for p in logs]) for n,ids in
            [('all180',range(180)),('char90',range(90)),('byte90',range(90,180))]}
        families['after/'+name]=dict(cases=rows,aggregates=aggregates)
        limit=1.03 if name=='before' else 1.10
        checks=rows if name=='before' else []
        for row in [*checks,*[dict(aggregate=n,**value) for n,value in aggregates.items()]]:
            if row['Upper']>limit:failures.append(dict(comparison='after/'+name,limit=limit,**row))
        if name=='rust':rust_gaps=[r for r in rows if r['Upper']>1.25]
    return dict(policy=policy(),paired=report,families=families,acceptance_failures=failures,rust_individual_gaps=rust_gaps)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','measure','verify']);parser.add_argument('folder',type=Path);args=parser.parse_args();folder=args.folder.resolve()
    if args.mode=='prepare':prepare(folder)
    elif args.mode=='measure':prepared(folder);COMPARE.measure(folder)
    else:print(json.dumps(verify(folder),indent=2))
