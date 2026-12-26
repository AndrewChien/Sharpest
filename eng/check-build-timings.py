"""Read-only validation of Sharpest --timings version 1 and 2 reports."""
from pathlib import Path
import argparse,json,math

def require(ok,message):
    if not ok:raise ValueError(message)

def verify(path):
    data=json.loads(path.read_text(encoding='utf-8-sig'))
    require(type(data['SchemaVersion']) is int and data['SchemaVersion'] in [1,2],'Schema version')
    require(data['Command'] is None or isinstance(data['Command'],str),'Command')
    require(type(data['ExitCode']) is int,'Exit code')
    frequency=data['TimestampFrequency'];require(type(frequency) is int and frequency>0,'Clock frequency')
    require(data['ProcessStartupIncluded'] is False,'Startup scope')
    require(data['AllocationScope']=='Process-wide managed allocations; nested entries overlap; native allocations excluded.','Allocation scope')
    entries=data['Entries'];require(isinstance(entries,list) and len(entries)>0,'Entries')
    require(entries[0]['Phase']=='command' and entries[0]['ParentIndex'] is None,'Command root')
    for index,entry in enumerate(entries):
        require(isinstance(entry['Phase'],str) and entry['Phase'],'Phase name')
        start,end,allocated=(entry[k] for k in ['StartTicks','EndTicks','ManagedAllocatedBytes'])
        require(all(type(v) is int for v in [start,end,allocated]) and 0<=start<=end and allocated>=0,'Nonnegative integer metrics')
        elapsed=entry['ElapsedMilliseconds'];require(type(elapsed) in [int,float] and math.isfinite(elapsed) and math.isclose(elapsed,(end-start)*1000/frequency,rel_tol=1e-12,abs_tol=1e-12),'Tick/time consistency')
        if index==0:continue
        parent=entry['ParentIndex'];require(type(parent) is int and 0<=parent<index,'Parent index')
        owner=entries[parent]
        require(owner['StartTicks']<=start<=end<=owner['EndTicks'],'Nested time bounds')
        require(allocated<=owner['ManagedAllocatedBytes'],'Nested allocation bounds')
        # Entries are opened in order. A sibling cannot overlap an earlier sibling.
        if index>1:
            previous=entries[index-1];require(start>=previous['StartTicks'],'Entry opening order')
        for prior in entries[1:index]:
            if prior['ParentIndex']==parent:require(prior['EndTicks']<=start,'Sibling overlap')
    phases=[entry['Phase'] for entry in entries]
    cache=data['Cache']
    if data['SchemaVersion']==1:
        require(cache==dict(Enabled=False,Reason='Incremental compilation cache is not implemented.'),'Legacy cache status')
        require(not any(p.startswith('native.cache.') for p in phases),'Legacy cache work')
    else:
        require(set(cache)=={'Enabled','Reason','Key','Hits','Misses','Stored','StoreFailure','Kind'},'Cache fields')
        enabled,reason,key,hits,misses,stored,failure=(cache[k] for k in ['Enabled','Reason','Key','Hits','Misses','Stored','StoreFailure'])
        require(type(enabled) is bool and type(stored) is bool and cache['Kind']=='native-object','Cache scope')
        require(type(hits) is int and type(misses) is int and hits in [0,1] and misses in [0,1],'Cache counters')
        require(key is None or isinstance(key,str) and len(key)==64 and all(c in '0123456789ABCDEF' for c in key),'Cache key')
        require(failure in [None,'io-error'],'Cache store failure')
        if reason in ['disabled','not-reached']:
            require(enabled==(reason=='not-reached') and key is None and hits==misses==0 and not stored and failure is None,'Unreached cache')
            require(not any(p.startswith('native.cache.') for p in phases),'Unexpected cache work')
        else:
            require(enabled and data['Command'] in ['build','build-library','run'],'Enabled native cache')
            require(reason in ['identity-unavailable','not-found','corrupt','unavailable','hit'],'Cache reason')
            require(all(p in phases for p in ['native.object','llvm.parse-verify','llvm.target-layout','native.cache.lookup']),'Cache lookup coverage')
            lookup=phases.index('native.cache.lookup')
            require(phases.index('llvm.parse-verify')<phases.index('llvm.target-layout')<lookup,'Validation before cache lookup')
            require(hits==int(reason=='hit') and misses==int(reason!='hit'),'Cache result counters')
            require((key is None)==(reason=='identity-unavailable'),'Cache identity')
            if reason=='hit':
                require(not stored and failure is None and not any(p in phases for p in ['llvm.optimize','llvm.object','llvm.snapshot','native.cache.store']),'Hit codegen skipped')
            if stored or failure is not None:
                require(not hits and key is not None and 'native.cache.store' in phases and 'llvm.object' in phases,'Store coverage')
                require(not stored or failure is None,'Successful store')
            if 'native.cache.store' in phases:
                require(not hits and key is not None and 'llvm.object' in phases,'Store identity')
                require(lookup<phases.index('llvm.object')<phases.index('native.cache.store'),'Store after object emission')
    if data['Command'] in ['check','interpret','emit-llvm','layout']:
        require(not any(p.startswith(('native.','llvm.')) for p in phases),'Unexpected native work')
    if 'program.execute' in phases:require(data['Command']=='run' and 'native.link' in phases,'Execution stage')
    require('llvm.object' not in phases or 'native.object' in phases,'CLI native object coverage')
    return dict(Path=path.as_posix(),Command=data['Command'],ExitCode=data['ExitCode'],Entries=len(entries),
        CommandMilliseconds=entries[0]['ElapsedMilliseconds'],ManagedAllocatedBytes=entries[0]['ManagedAllocatedBytes'],
        ProcessStartupIncluded=False,IncrementalCache=False,NativeObjectCache=cache)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('reports',nargs='+',type=Path);parser.add_argument('--output',type=Path)
    args=parser.parse_args();results=[verify(path) for path in args.reports];text=json.dumps(results,ensure_ascii=False,indent=2)+'\n'
    if args.output:args.output.write_text(text,encoding='utf-8');print('Verified',len(results),'timing reports')
    else:print(text)
