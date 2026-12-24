"""Replay a controlled 16-byte-step CRT code-position intervention against Rust."""
import argparse
import base64
from datetime import datetime
import gzip
import hashlib
import json
import math
from pathlib import Path
import re
import runpy
import statistics
import struct

IMPLS=('Current','Pad16','Pad32','Pad48','Previous','Rust')
COMPARISONS=(('Current','Rust'),('Previous','Rust'),('Current','Previous'))+tuple(
    (name,control) for name in IMPLS[1:4] for control in ('Current','Rust','Previous'))
SCOPE='Diagnostic COFF padding before CRT code; unchanged program/startup objects and CPU policy. No production padding or process-memory claim.'


def require(condition,message):
    if not condition: raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def padding_object(length):
    # One ordinary executable/read-only COFF section, aligned to 16 bytes, with no relocations.
    # A rooted symbol retains the diagnostic bytes; no instruction ever branches into them.
    return (struct.pack('<HHIIIHH',0x8664,1,0,60+length,1,0,0)+
            struct.pack('<8sIIIIIIHHI',b'.text$mm',0,0,length,60,0,0,0,0,0x60500020)+
            b'\x90'*length+struct.pack('<8sIhHBB',b'padding',0,1,0x20,2,0)+struct.pack('<I',4))


def analyze(root,images_only=False,worktree=None):
    if (root/'archive.json').exists():
        fingerprints=read(root/'archive.json')['SHA256']
        require(set(fingerprints)=={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}-{'archive.json'},'archive coverage')
        for name,value in fingerprints.items():
            require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/name)==value,'archive fingerprint: '+name)
    origin=read(root/'origin.json')
    require((origin['PrimaryBaseline'],origin['FullAcceptance'],origin['CompilerChanged'],origin['Scope'])==('Rust',False,False,SCOPE),'scope')
    parent=read(root/'parent-archive.json')['SHA256']
    require(sha(root/'parent-analysis.json')==parent['analysis.json'],'parent analysis')
    sources=origin['SourcesSHA256']
    require({'eng/analyze-code-layout.py','eng/measure-code-layout.ps1','eng/test-code-layout-evidence.py',
             'benchmarks/code-layout/Program.cs','benchmarks/strings/AppendProbe.cs','benchmarks/strings/host/Program.cs',
             'eng/analyze-string-append-costs.py','eng/verify-stack-probes.py'}<=sources.keys(),'source coverage')
    for name,value in sources.items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts and sha(root/'sources'/name)==value,'source fingerprint: '+name)
        if worktree: require(sha(worktree/name)==value,'worktree source: '+name)
    for name in ('benchmarks/strings/AppendProbe.cs','benchmarks/strings/host/Program.cs'):
        require(sources[name]==parent['sources/'+name],'frozen probe source')
    for local,upstream in (('objects/append.obj','native/Production/O2/append.dll.obj'),
                           ('objects/append.startup.obj','native/Production/O2/append.dll.startup.obj'),
                           ('native/Current/append.dll','native/Production/O2/append.dll'),
                           ('native/Previous/append.dll','native/Previous/O2/append.dll'),
                           ('native/Rust/append.dll','native/Rust/rust.dll'),('timing-host/Host.dll','timing-host/Host.dll')):
        require(sha(root/local)==parent[upstream],'frozen input: '+local)
    PE=runpy.run_path(str(root/'sources/eng/verify-stack-probes.py'))['PE']
    timing=runpy.run_path(str(root/'sources/eng/analyze-string-append-costs.py'))
    pe={name:PE(root/f'native/{name}/append.dll') for name in IMPLS}
    symbols={}
    for name in IMPLS[:-1]:
        mapping=(root/f'native/{name}/append.map').read_text(encoding='utf-8-sig')
        symbols[name]={}
        for symbol in ('memcpy','__isa_available_init','__isa_available','__favor','sharpest_dll_entry'):
            match=re.search(r'\b'+symbol+r'\s+([0-9a-fA-F]{16})',mapping)
            if name=='Previous' and symbol in ('__isa_available_init','sharpest_dll_entry'):
                require(match is None,'previous initializer');continue
            require(match is not None,'map symbol: '+symbol)
            symbols[name][symbol]=int(match[1],16)-0x180000000
        require(pe[name].u32(pe[name].optional+16)==(0 if name=='Previous' else symbols[name]['sharpest_dll_entry']),'entry')
    require([x['Implementation'] for x in origin['Links']]==list(IMPLS[1:4]),'link coverage')
    kernels={}
    current=pe['Current']
    for link,padding in zip(origin['Links'],(16,32,48)):
        name=link['Implementation'];image=pe[name]
        require(link['Padding']==padding and (root/f'objects/pad{padding}.obj').read_bytes()==padding_object(padding),'padding object')
        require(all(x in link['Arguments'] for x in ('/entry:sharpest_dll_entry','/nodefaultlib','/opt:ref','/opt:icf','/Brepro','/include:padding')),'link contract')
        require(image.imports()==current.imports()==['KERNEL32.DLL'],'dependencies')
        for symbol in ('memcpy','__isa_available_init'):
            require(symbols[name][symbol]==symbols['Current'][symbol]+padding,'controlled code shift')
        require(symbols[name]['sharpest_dll_entry']==symbols['Current']['sharpest_dll_entry'],'startup position')
        for section in ('.text','.data'):
            a,b=(next(s for s in x.sections if s[0]==section) for x in (current,image))
            if section=='.text': require(a[2]==b[2] and b[1]==a[1]+padding,'text size shift')
            else: require(a[:4]==b[:4] and current.data[a[4]:a[4]+a[3]]==image.data[b[4]:b[4]+b[3]],'data unchanged')
        functions={}
        for export in timing['EXPORTS']:
            old_rva,old_code=current.function(current.export(export))
            new_rva,new_code=image.function(image.export(export))
            require(old_rva==new_rva and len(old_code)==len(new_code),'kernel position')
            old,new=bytearray(old_code),bytearray(new_code);calls=[]
            for at in range(len(new)-4):
                if new[at]==0xE8 and new_rva+at+5+struct.unpack_from('<i',new,at+1)[0]==symbols[name]['memcpy']:
                    require(old[at]==0xE8 and old_rva+at+5+struct.unpack_from('<i',old,at+1)[0]==symbols['Current']['memcpy'],'copy relocation')
                    calls.append(new_rva+at);old[at+1:at+5]=new[at+1:at+5]=bytes(4)
            require(len(calls)==2 and old==new,'kernel differs beyond copy target')
            functions[export]=dict(RVA=new_rva,Bytes=len(new_code),CopyCalls=calls,NormalizedSHA256=hashlib.sha256(new).hexdigest().upper())
        kernels[name]=functions
    images={name:dict(Bytes=len(image.data),EntryRVA=image.u32(image.optional+16),Imports=image.imports(),
                     Symbols=symbols.get(name),Functions={export:dict(RVA=image.function(image.export(export))[0],Bytes=len(image.function(image.export(export))[1]))
                                                        for export in timing['EXPORTS']}) for name,image in pe.items()}
    if images_only:return dict(Images=images,KernelRelocations=kernels)
    identities,timeline,states,clocks,runtimes=set(),[],set(),set(),set()
    host_hash=sha(root/'host/LayoutProbe.dll')

    def load(path,mode,name,index):
        data=json.loads(gzip.decompress(path.read_bytes()))
        require((data['PrimaryBaseline'],data['FullAcceptance'],data['CompilerChanged'])==('Rust',False,False),'worker scope')
        require((data['Mode'],data['Implementation'],data['ProcessIndex'])==(mode,name,index),'worker identity')
        require(data['HostSHA256']==host_hash and data['BinarySHA256']==sha(root/f'native/{name}/append.dll'),'worker images')
        require(data['TieredCompilation']==data['TieredPGO']=='0' and data['ServerGC'] is False,'host configuration')
        identity=data['PID'],data['ProcessStartUtc']
        require(type(data['PID']) is int and data['PID']>0 and identity not in identities,'process identity')
        identities.add(identity)
        start,recorded,end=(datetime.fromisoformat(data[k]) for k in ('ProcessStartUtc','RecordedAt','CompletedAt'))
        require(all(x.tzinfo is not None for x in (start,recorded,end)) and start<=recorded<end,'worker timestamps')
        timeline.append((recorded,end))
        require(type(data['StopwatchFrequency']) is int and data['StopwatchFrequency']>0,'clock')
        clocks.add(data['StopwatchFrequency'])
        require(isinstance(data['HostRuntime'],str) and data['HostRuntime'].startswith('.NET '),'runtime')
        runtimes.add(data['HostRuntime'])
        require(data['Before']==data['After'],'dispatch changed')
        expected=None if name=='Rust' else dict(IsaAvailable=1,Favor=0) if name=='Previous' else read(root/'parent-analysis.json')['DetectedState']
        require(data['Before']==expected,'dispatch state')
        if name not in ('Previous','Rust'):states.add(tuple(data['Before'].values()))
        return data

    checked=0
    for name in IMPLS:
        data=load(root/f'checks/{name}.json.gz','check',name,-1)
        pending={(export,n,k) for export in timing['EXPORTS'] for n in ((*range(13),16) if export=='self_append' else
                 (*range(130),191,192,193,255,256,257,511,512,513,1024,4096)) for k in range(4)}
        require(data['Outputs']['Implementation']==name,'check implementation')
        for row in data['Outputs']['Outputs']:
            case=row['Export'],row['Count'],row['Kind']
            require(case in pending and row['Actual']==timing['oracle'](*case),'check output')
            pending.remove(case);checked+=1
        require(not pending,'missing check')
    order=[]
    for i in range(7):
        sequence=[IMPLS[(i+s)%len(IMPLS)] for s in range(len(IMPLS))]
        if i%2:sequence.reverse()
        order += [dict(ProcessIndex=i,Implementation=name) for name in sequence]
    require(read(root/'sampling/order.json')==order,'sampling order')
    cases,medians,timed,allocated,collections,gc_batches=timing['CASES'],{},0,0,0,[]
    for item in order:
        i,name=item['ProcessIndex'],item['Implementation']
        data=load(root/f'sampling/{i}-{name}.json.gz','costs',name,i)
        require(data['TimingHostSHA256']==sha(root/'timing-host/Host.dll') and data['WarmupsPerCase']==10 and data['SamplesPerCase']==15,'timing protocol')
        pending,times={(*c,s) for c in cases for s in range(15)},{}
        for row in data['Samples']:
            case=row['Export'],row['Count'],row['Kind'];key=(*case,row['Index'])
            require(key in pending,'sample coverage');pending.remove(key)
            calls=2048 if case[1] in (8,257) else 8
            raw=base64.b64decode(row['OutputsLittleEndianBase64'],validate=True)
            require(row['Calls']==calls and len(raw)==calls*4 and all(v[0]==timing['oracle'](*case) for v in struct.iter_unpack('<i',raw)),'timed output')
            require(type(row['ElapsedTicks']) is int and row['ElapsedTicks']>0 and type(row['ManagedAllocatedBytes']) is int and row['ManagedAllocatedBytes']>=0 and
                    len(row['ManagedCollections'])==3 and all(type(v) is int and v>=0 for v in row['ManagedCollections']),'timing counters')
            timed+=calls;allocated+=row['ManagedAllocatedBytes'];collections+=sum(row['ManagedCollections'])
            if any(row['ManagedCollections']):gc_batches.append(dict(**item,Export=case[0],Count=case[1],Kind=case[2],SampleIndex=row['Index'],Collections=row['ManagedCollections']))
            times.setdefault(case,[]).append(row['ElapsedTicks']/data['StopwatchFrequency']/calls*1e9)
        require(not pending,'missing sample')
        for case,values in times.items():medians[name,i,*case]=statistics.median(values)
    require(len(identities)==48 and len(states)==len(clocks)==len(runtimes)==1,'worker coverage')
    require(all(a[1]<=b[0] for a,b in zip(timeline,timeline[1:])),'overlapping or reordered workers')
    family=len(COMPARISONS)*(len(cases)+1)

    def bounds(logs):
        distribution=sorted((math.exp(sum(n*x for n,x in zip(counts,logs))/7),w) for counts,w in timing['weights']())
        def at(rank):
            total=0
            for value,weight in distribution:
                total+=weight
                if total>rank:return value
            raise ValueError('quantile')
        return dict(Estimate=math.exp(statistics.mean(logs)),Lower=at(math.floor(.05/family*7**7)),Upper=at(math.ceil((1-.05/family)*7**7)-1))
    comparisons={}
    for numerator,denominator in COMPARISONS:
        rows,logs=[],[]
        for case in cases:
            values=[math.log(medians[numerator,i,*case]/medians[denominator,i,*case]) for i in range(7)];logs.append(values)
            rows.append(dict(Export=case[0],Count=case[1],Kind=case[2],**bounds(values)))
        comparisons[numerator+'/'+denominator]=dict(Cases=rows,Aggregate=bounds([statistics.mean(v[i] for v in logs) for i in range(7)]))
    result=dict(PrimaryBaseline='Rust',FullAcceptance=False,CompilerChanged=False,Scope=SCOPE,Images=images,KernelRelocations=kernels,
                IndependentTimingProcesses=42,IndependentCheckProcesses=6,VerifiedNativeOutputs=checked,VerifiedTimedOutputs=timed,
                Comparisons=comparisons,BonferroniFamilySize=family,ManagedAllocatedBytesInTiming=allocated,ManagedCollectionsInTiming=collections,
                BatchesWithManagedCollections=gc_batches,ProcessMediansNsPerCall={name:[[medians[name,i,*case] for i in range(7)] for case in cases] for name in IMPLS})
    if (root/'analysis.json').exists():require(read(root/'analysis.json')==result,'stored analysis')
    return result


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path);parser.add_argument('--prepare',action='store_true');parser.add_argument('--images-only',action='store_true')
    parser.add_argument('--worktree',type=Path);parser.add_argument('--save',action='store_true')
    args=parser.parse_args();root=args.directory.resolve()
    if args.prepare:
        for length in (16,32,48):
            with (root/f'objects/pad{length}.obj').open('xb') as file:file.write(padding_object(length))
    else:
        result=analyze(root,args.images_only,args.worktree.resolve() if args.worktree else None)
        if args.save:
            require(not args.images_only and not (root/'archive.json').exists(),'archive already sealed')
            (root/'analysis.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
            (root/'archive.json').write_text(json.dumps(dict(SHA256={p.relative_to(root).as_posix():sha(p) for p in sorted(root.rglob('*')) if p.is_file()}),indent=2)+'\n',encoding='utf-8')
        print(json.dumps(result,ensure_ascii=False,indent=2))
