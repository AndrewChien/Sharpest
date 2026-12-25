"""Actual target-DLL heap calls for the owned struct, Rust, and frozen class baseline."""
from collections import Counter
from functools import cache
import hashlib
import json
from pathlib import Path
import runpy
import shutil
import struct

PARENT='benchmarks/results/2026-12-25-instance-reusable-fastenshtein-win-x64-verified'
PARENT_SHA='FABD53CABC50E799E73DA0E08CDEBFFD3DE8D0E4362AA5A4AF4DFCE0533A4555'
REFERENCE=runpy.run_path(str(Path(__file__).with_name('verify-fastenshtein.py')))


@cache
def cases():
    result=[]
    for n in (0,1,3,8,64,256,257,1024):
        a=[(k*257+0xd800)%65536 for k in range(n)]
        for b in ([],a,[v^1 for v in a]):
            expected=REFERENCE['oracle'](a,b)
            for rounds in (0,1,7): result.append((a,b,rounds,expected))
    a=[97,98,99]
    result.append((a,[97,120,99],100,1))
    return result


def encoded_cases():
    data=bytearray(struct.pack('<i',len(cases())))
    for a,b,rounds,expected in cases():
        for text in (a,b): data+=struct.pack('<i'+'H'*len(text),len(text),*text)
        data+=struct.pack('<ii',rounds,expected)
    return data


def collect(repo,output,run):
    folder=output/'heap';folder.mkdir()
    parent=repo/PARENT
    manifest=(parent/'archive.json').read_bytes()
    if hashlib.sha256(manifest).hexdigest().upper()!=PARENT_SHA: raise ValueError('parent archive differs')
    (folder/'parent-archive.json').write_bytes(manifest)
    shutil.copyfile(parent/'native/release/sharpest.dll',folder/'old-class.dll')
    shutil.copyfile(parent/'sources/modules/Fastenshtein/ReusableLevenshtein.sp',folder/'old-class.sp')
    (folder/'inputs.bin').write_bytes(encoded_cases())
    host='benchmarks/fastenshtein/reusable/heap-host'
    run(['dotnet','restore',host,'--locked-mode'],'tools/heap-restore.txt')
    run(['dotnet','build',host,'-c','Release','--no-restore','-o',output/'heap-host'],'tools/heap-build.txt')
    for name,dll in [('sharpest','native/release/sharpest.dll'),('rust','native/release/rust.dll'),('old-class','heap/old-class.dll')]:
        run(['dotnet',output/'heap-host/Host.dll',output/dll,folder/'inputs.bin'],f'heap/{name}.json')


def verify(root,raw,require):
    def load(name): return json.loads(raw(name).decode('utf-8-sig'))
    def sha(data): return hashlib.sha256(data).hexdigest().upper()
    require(sha(raw('heap/parent-archive.json'))==PARENT_SHA,'heap parent differs')
    manifest=load('heap/parent-archive.json')['Files']
    require(sha(raw('heap/old-class.dll'))==manifest['native/release/sharpest.dll'],'old class DLL differs')
    require(sha(raw('heap/old-class.sp'))==manifest['sources/modules/Fastenshtein/ReusableLevenshtein.sp'],'old class source differs')
    require(raw('heap/old-class.sp').replace(b'public class ReusableLevenshtein',b'public struct ReusableLevenshtein')==
        raw('sources/modules/Fastenshtein/ReusableLevenshtein.sp'),'unexpected module change')
    require(raw('heap/inputs.bin')==encoded_cases(),'heap inputs differ')
    totals={};pids=[]
    for name,dll in [('sharpest','native/release/sharpest.dll'),('rust','native/release/rust.dll'),('old-class','heap/old-class.dll')]:
        data=load(f'heap/{name}.json')
        require(data['SHA256']==sha(raw(dll)),'observed library differs')
        require(data['Runtime']=='10.0.10' and data['ProcessId']>0,'wrong heap host runtime/process')
        pids.append(data['ProcessId'])
        require(len(data['Rows'])==len(cases()),'heap case count differs')
        for index,(row,(a,b,rounds,expected)) in enumerate(zip(data['Rows'],cases())):
            n=len(a)
            require((row['Case'],row['StoredLength'],row['QueryLength'],row['Expected'],row['Rounds'],row['WrongExpected'])==
                (index,n,len(b),expected,rounds,2),'heap descriptor/calibration differs')
            for heap,is_control in ((row['Calibration'],True),(row['Heap'],False)):
                extra=0 if is_control or name!='old-class' else 1
                blocks=1 if is_control else (2 if n else 0)+extra
                payload=17 if is_control else 6*n+32*extra
                require(heap['PrimaryBaseline']=='Rust' and heap['Output']==0,'heap result differs')
                require((heap['Export'],heap['Count'],heap['Seed'])==('iat-control',17,0) if is_control else
                    (heap['Export'],heap['Count'],heap['Seed'])==('check',n,rounds),'heap call differs')
                require(heap['Allocations']==heap['Frees']==heap['PeakLiveBlocks']==blocks,'allocation/free/peak count differs')
                require(heap['TotalRequestedBytes']==heap['PeakLiveRequestedBytes']==payload,'heap payload differs')
                require(heap['PeakLiveHeapBytes']>=payload,'invalid HeapSize extent')
                if blocks==0: require(heap['PeakLiveHeapBytes']==0,'empty heap extent differs')
                require(all(heap[key]==0 for key in ('Reallocations','TotalResizeRequestedBytes','RemainingBlocks','RemainingRequestedBytes')),'heap leak or unexpected resize')
                histogram=Counter()
                if is_control: histogram['17/0']=1
                else:
                    if n:
                        histogram[f'{2*n}/{0 if name=="rust" else 8}']+=1
                        histogram[f'{4*n}/8']+=1
                    if extra: histogram['32/8']+=1
                require(heap['AllocationHistogram']==dict(histogram),'heap histogram differs')
        totals[name]=dict(Cases=len(data['Rows']),Allocations=sum(row['Heap']['Allocations'] for row in data['Rows']),
            TotalRequestedBytes=sum(row['Heap']['TotalRequestedBytes'] for row in data['Rows']),
            PeakHeapBytes=[row['Heap']['PeakLiveHeapBytes'] for row in data['Rows']])
    require(len(set(pids))==3,'heap observations reused process')
    require(totals['sharpest']['PeakHeapBytes']==totals['rust']['PeakHeapBytes'],'observed HeapSize differs from Rust')
    return dict(PrimaryBaseline='Rust',CasesPerImplementation=len(cases()),Implementations=totals,
        TimingMeasured=False,ProcessMemoryMeasured=False,AllocatorMetadataMeasured=False)
