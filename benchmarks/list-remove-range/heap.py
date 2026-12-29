"""Replay real HeapAlloc/Free/ReAlloc requests from four normal ordered-removal DLLs."""
import argparse
from collections import Counter
from functools import cache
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
SOURCES=['global.json','Directory.Build.props','benchmarks/list-remove-range/heap.py','benchmarks/list-remove-range/test_heap.py',
    'benchmarks/list-remove-range/heap-host/Program.cs','benchmarks/list-remove-range/heap-host/Host.csproj',
    'benchmarks/list-remove-range/heap-host/packages.lock.json','benchmarks/retained-objects/host/HeapObservation.cs',
    'benchmarks/list-remove-range/probe.py','benchmarks/list-remove-range/test_probe.py','benchmarks/list-remove-range/Kernels.sp',
    'benchmarks/list-remove-range/main.rs','benchmarks/named-arguments/probe.py',
    'benchmarks/interface-borrows/timing/measure.py','eng/analyze-fastenshtein-costs.py']

@cache
def pe():
    spec=importlib.util.spec_from_file_location('range_heap_pe',ROOT/'benchmarks/interface-borrows/timing/measure.py')
    module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module);return module

def domain():
    widths=[-2**31,-1,0,1,12,16,256,2**31-1]
    ranges=[(-2**31,2**31-1),(-1,1),(0,-2**31),(1,-1),(0,0),(0,8),(0,2**31-1),
        (1,1),(4,8),(8,8),(64,128),(2**31-1,0),(2**31-1,2**31-1)]
    return [(n,i,c,seed,name) for n,(i,c),seed,name in itertools.product(widths,ranges,[7,-2**31],probe.NAMES)]

def histogram(n,name,sharpest):
    n=probe.width(n);values=Counter()
    if n:values[str(n*(8 if name.startswith('owned') else 4))+'/0']+=1
    if n and name.startswith('owned'):values['4/'+('8' if sharpest else '0')]+=n
    return dict(values)

def check_heap(actual,expected,counts,hist,blocks):
    allocations,reallocations,drops,total,resized,remaining,peak=counts
    for key,value in dict(Output=expected,Allocations=allocations,Frees=drops,Reallocations=reallocations,TotalRequestedBytes=total,
        TotalResizeRequestedBytes=resized,PeakLiveRequestedBytes=peak,RemainingBlocks=0,RemainingRequestedBytes=remaining,
        AllocationHistogram=hist,PeakLiveBlocks=blocks).items():require(actual[key]==value,'Actual heap '+key)
    require(actual['PeakLiveHeapBytes']>=peak,'HeapSize extent covers payload')

def inspect(folder,side,report,recorded=None):
    path=folder/'inputs'/side/'native.dll';_,exports=pe().image(path)
    require(report['PrimaryBaseline']=='Rust' and report['Runtime']=='10.0.10','Actual host/runtime')
    expected_path=(recorded or folder)/'inputs'/side/'native.dll'
    require(report['LibrarySha256']==probe.sha(path) and Path(report['Path']).resolve()==expected_path.resolve(),'Actual observed library')
    require(report['Base']>0 and [(r['Name'],r['Address']-report['Base']) for r in report['Exports']]==[(n,exports[n]) for n in probe.NAMES],'Actual export addresses')
    require(len(report['Controls'])==2,'Both actual IAT controls')
    for control,(name,counts) in zip(report['Controls'],[('iat-control',[1,0,1,17,0,0,17]),('iat-resize-control',[1,1,1,17,33,0,33])]):
        require(all(control[k]==v for k,v in dict(PrimaryBaseline='Rust',Export=name,Count=17,Seed=0).items()),'Heap calibration identity')
        check_heap(control,0,counts,{'17/0':1},1)
    rows=domain();require(len(report['Rows'])==len(rows),'Complete heap domain')
    for row,(n,index,count,seed,name) in zip(report['Rows'],rows):
        require((row['Width'],row['Index'],row['Count'],row['Seed'],row['Name'])==(n,index,count,seed,name),'Heap row identity')
        require(all(row['Heap'][k]==v for k,v in dict(PrimaryBaseline='Rust',Export=name,Count=n,Seed=seed).items()),'Heap observation identity')
        want=probe.expected(n,index,count,seed);require(row['UnobservedOutput']==want,'Unobserved complete return')
        size=probe.width(n);blocks=(size+1 if name.startswith('owned') else 1) if size else 0
        check_heap(row['Heap'],want,probe.rust_resources(n,index,count,name)[-1],histogram(n,name,side.endswith('sharpest')),blocks)
    return report

def stable(report):
    # These fields depend on ASLR/location and are independently checked before omission.
    return {k:v for k,v in report.items() if k not in ['Path','Base','Exports']}

def call(folder,side):
    return json.loads(subprocess.check_output(['dotnet',str(folder/'host/Host.dll'),str(folder/'inputs'/side/'native.dll')]))

def policy():
    return dict(primary='Rust',runtime='10.0.10',profiles=['dev','release'],sides=['sharpest','rust'],
        windows_per_library=len(domain()),controls_per_library=2,
        scope='Target DLL IAT HeapAlloc/Free/ReAlloc, HeapSize live extents and full task returns. No timing, CLR allocations, allocator metadata/internal transient peaks, stack, process RSS or per-deletion phase attribution.')

def prepare(source,folder):
    require(probe.inventory(source)==probe.read(source/'manifest.json'),'Exact prepared native probe first')
    folder.mkdir(parents=True,exist_ok=False);(folder/'inputs').mkdir()
    probe.save(folder/'plan.json',dict(policy=policy(),recorded_directory=str(folder),source_manifest_sha256=probe.sha(source/'manifest.json')))
    shutil.copy2(source/'manifest.json',folder/'native-source-manifest.json')
    for name in SOURCES:
        target=folder/'source'/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(ROOT/name,target)
    project=HERE/'heap-host/Host.csproj'
    probe.command(folder,['dotnet','restore',project,'--locked-mode'],'host-restore.log')
    probe.command(folder,['dotnet','build',project,'-c','Release','--no-restore','-t:Rebuild'],'host-build.log')
    shutil.copytree(HERE/'heap-host/bin/Release/net10.0',folder/'host')
    for profile,side in itertools.product(['dev','release'],['sharpest','rust']):
        name=profile+'-'+side;path=folder/'inputs'/name;path.mkdir();shutil.copy2(source/profile/(side+'.dll'),path/'native.dll')
        probe.save(folder/(name+'.json'),inspect(folder,name,call(folder,name)))
    require(probe.inventory(source)==probe.read(source/'manifest.json'),'Native probe unchanged during observation')
    require(all(probe.sha(ROOT/n)==probe.sha(folder/'source'/n) for n in SOURCES),'Host and verifier source unchanged during preparation')
    probe.save(folder/'manifest.json',probe.inventory(folder))

def verify(folder):
    require(probe.inventory(folder)==probe.read(folder/'manifest.json'),'Exact observed heap inventory')
    plan=probe.read(folder/'plan.json');require(plan['policy']==policy(),'Fixed heap observation policy')
    require(probe.sha(folder/'native-source-manifest.json')==plan['source_manifest_sha256'],'Exact native source manifest')
    for name in ['host-restore.log','host-build.log']:
        require(probe.read(folder/(name+'.json'))['exit_code']==0,'Actual successful host command '+name)
    recorded=Path(plan['recorded_directory']);reports={};native=probe.read(folder/'native-source-manifest.json')
    for profile,side in itertools.product(['dev','release'],['sharpest','rust']):
        name=profile+'-'+side
        require(probe.sha(folder/'inputs'/name/'native.dll')==native[profile+'/'+side+'.dll'],'Exact normal native library '+name)
        saved=inspect(folder,name,probe.read(folder/(name+'.json')),recorded)
        fresh=inspect(folder,name,call(folder,name));require(stable(fresh)==stable(saved),'Fresh actual heap replay '+name)
        reports[name]=stable(fresh)
    require(probe.inventory(folder)==probe.read(folder/'manifest.json'),'Observation replay preserved frozen bytes')
    return dict(primary='Rust',task_windows=sum(len(r['Rows']) for r in reports.values()),controls=8,
        reports=reports,manifest_sha256=probe.sha(folder/'manifest.json'),scope=policy()['scope'])

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('mode',choices=['prepare','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args()
    paths=[p.resolve() for p in args.paths]
    if args.mode=='prepare':require(len(paths)==2,'prepare <probe> <new-directory>');prepare(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),indent=2))
