"""Observe real module HeapAlloc/Free/ReAlloc calls; replay all four normal DLLs independently."""
import argparse
from collections import Counter
import importlib.util
import itertools
import json
from pathlib import Path
import shutil
import subprocess
import probe

HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[1]
require=probe.require

def load_pe():
    spec=importlib.util.spec_from_file_location('heap_pe',ROOT/'benchmarks/interface-borrows/timing/measure.py')
    module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module

def histogram(n,r,name,sharpest):
    values=Counter()
    if n:values[str(n*(8 if name.startswith('owned') else 4))+'/0']+=r
    if name.startswith('owned'):values['4/'+('8' if sharpest else '0')]+=n*r
    return {k:v for k,v in values.items() if v}

def check_heap(actual,expected,counts,hist,blocks):
    allocations,reallocations,drops,total,resized,remaining,peak=counts
    for key,value in dict(Output=expected,Allocations=allocations,Frees=drops,Reallocations=reallocations,TotalRequestedBytes=total,
        TotalResizeRequestedBytes=resized,PeakLiveRequestedBytes=peak,RemainingBlocks=0,RemainingRequestedBytes=remaining,
        AllocationHistogram=hist,PeakLiveBlocks=blocks).items():require(actual[key]==value,'Actual heap '+key)
    require(actual['PeakLiveHeapBytes']>=peak,'HeapSize extent covers payload')

def inspect(folder,side,report,recorded=None):
    path=folder/'inputs'/side/'native.dll';pe=load_pe();_,exports=pe.image(path)
    require(report['PrimaryBaseline']=='Rust' and report['Runtime']=='10.0.10','Actual host/runtime')
    expected_path=(recorded or folder)/'inputs'/side/'native.dll'
    require(report['LibrarySha256']==probe.sha(path) and Path(report['Path']).resolve()==expected_path.resolve(),'Actual observed library')
    require(report['Base']>0 and [(r['Name'],r['Address']-report['Base']) for r in report['Exports']]==[(n,exports[n]) for n in probe.NAMES],'Actual export addresses')
    require(all(report['Calibration'][k]==v for k,v in dict(PrimaryBaseline='Rust',Export='iat-control',Count=17,Seed=0).items()),'Heap calibration identity')
    check_heap(report['Calibration'],0,[1,0,1,17,0,0,17],{'17/0':1},1)
    rows=list(itertools.product([0,1,12,256],[0,1,4],[7,-2**31],probe.NAMES))
    require(len(report['Rows'])==len(rows),'Complete heap domain')
    for row,(n,r,seed,name) in zip(report['Rows'],rows):
        require((row['Width'],row['Rounds'],row['Seed'],row['Name'])==(n,r,seed,name),'Heap row identity')
        require(all(row['Heap'][k]==v for k,v in dict(PrimaryBaseline='Rust',Export=name,Count=n,Seed=seed).items()),'Heap observation identity')
        blocks=(n+1 if name.startswith('owned') else 1) if n and r else 0
        check_heap(row['Heap'],probe.expected(n,r,seed),probe.rust_resources(n,r,name),histogram(n,r,name,side.endswith('sharpest')),blocks)
    return report

def stable(report):
    # ASLR and recorded location are independently checked, then omitted from replay equality.
    return {k:v for k,v in report.items() if k not in ['Path','Base','Exports']}

def call(folder,side):
    raw=subprocess.check_output(['dotnet',str(folder/'host/Host.dll'),str(folder/'inputs'/side/'native.dll')])
    return json.loads(raw)

def prepare(source,folder):
    require(probe.inventory(source)==probe.read(source/'manifest.json'),'Exact prepared native probe first')
    folder.mkdir(exist_ok=False);(folder/'inputs').mkdir()
    probe.save(folder/'plan.json',dict(recorded_directory=str(folder),source_manifest_sha256=probe.sha(source/'manifest.json')))
    host=HERE/'heap-host/bin/Release/net10.0';shutil.copytree(host,folder/'host')
    for profile,side in itertools.product(['dev','release'],['sharpest','rust']):
        name=profile+'-'+side;path=folder/'inputs'/name;path.mkdir();shutil.copy2(source/profile/(side+'.dll'),path/'native.dll')
        report=inspect(folder,name,call(folder,name));probe.save(folder/(name+'.json'),report)
    probe.save(folder/'manifest.json',probe.inventory(folder))

def verify(folder):
    require(probe.inventory(folder)==probe.read(folder/'manifest.json'),'Exact observed heap inventory')
    recorded=Path(probe.read(folder/'plan.json')['recorded_directory'])
    reports={}
    for profile,side in itertools.product(['dev','release'],['sharpest','rust']):
        name=profile+'-'+side;saved=inspect(folder,name,probe.read(folder/(name+'.json')),recorded)
        fresh=inspect(folder,name,call(folder,name));require(stable(fresh)==stable(saved),'Fresh actual heap replay '+name)
        reports[name]=stable(fresh)
    return dict(primary='Rust',windows=sum(len(r['Rows']) for r in reports.values())+4,reports=reports,manifest_sha256=probe.sha(folder/'manifest.json'),
        scope='Target-module IAT HeapAlloc/Free/ReAlloc requests and HeapSize live extents, with independent 17B positive control per DLL. Excludes CLR allocations, allocator metadata/internal transient peaks, stack, total RSS and timing.')

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args()
    paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':require(len(paths)==2,'prepare <probe> <new-directory>');prepare(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),indent=2))
