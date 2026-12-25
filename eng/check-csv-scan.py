"""Validate a frozen CSV scan archive; exercise independent semantic rejection checks."""
import argparse,copy,gzip,hashlib,json,runpy,struct,sys
from pathlib import Path
sys.dont_write_bytecode=True
def sha(data):return hashlib.sha256(data).hexdigest().upper()
def check(root,worktree=False,rerun_native=False,damage=False):
    manifest=json.loads((root/'archive.json').read_text(encoding='utf-8'))
    actual={p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file() and p!=root/'archive.json'}
    if actual!=set(manifest['Files']):raise ValueError('Archive file set differs')
    for name,value in manifest['Files'].items():
        path=root/name
        if not path.resolve().is_relative_to(root.resolve()) or sha(path.read_bytes())!=value:raise ValueError('Archive hash differs: '+name)
    if manifest['Round']!=145 or manifest['Frozen'] is not True or sum((root/n).stat().st_size for n in actual)!=manifest['CoveredBytes']:raise ValueError('Archive scope/size differs')
    api=runpy.run_path(str(root/'sources/eng/analyze-csv-scan.py'))
    result=api['verify'](root,worktree,rerun_native)
    expected=api['read'](root,'analysis.json');normalized=copy.deepcopy(result);normalized['NativeRerun']=False
    if normalized!=expected:raise ValueError('Saved analysis differs from independent replay')
    rejections=[]
    if damage:
        original_raw=api['verify'].__globals__['raw'];scope=api['verify'].__globals__
        def reject(name,files):
            scope['raw']=lambda r,n:files[n] if n in files else original_raw(r,n)
            try:api['verify'](root)
            except (ValueError,KeyError,struct.error) as error:rejections.append(dict(Case=name,Rejected=True,Diagnostic=str(error)))
            else:raise RuntimeError('Corruption accepted: '+name)
            finally:scope['raw']=original_raw
        def edit(name,mutate):
            value=json.loads(original_raw(root,name).decode('utf-8-sig'));mutate(value)
            return {name:json.dumps(value).encode()}
        reject('false GC claim',edit('scope.json',lambda x:x.update(GCComparisonCollected=True)))
        reject('false fresh gate claim',edit('scope.json',lambda x:x.update(FreshFullCompilerRegression=True)))
        reject('wrong baseline',edit('scope.json',lambda x:x.update(PrimaryBaseline='DotNet')))
        reject('input drift',edit('verification/inherited-inputs-after.json',lambda x:x.pop(next(iter(x)))))
        reject('original checksum forged',edit('original.json',lambda x:x[0].update(Expected=x[0]['Expected']^1)))
        def forge_original(x):
            x[0]['Rows'][0][6]=999;x[0]['Expected']=api['API']['expected'](x[0]['Rows'])
        reject('original field and checksum forged',edit('original.json',forge_original))
        reject('native output and expected forged',edit('native/release/outputs.json',lambda x:x[0].update(Actual=1,Expected=1)))
        reject('native observation missing',edit('native/dev/outputs.json',lambda x:x.pop()))
        reject('native observation duplicate',edit('native/dev/outputs.json',lambda x:x.__setitem__(1,x[0])))
        reject('timing hint changed',edit('cases.json',lambda x:x[0]['Arguments'].__setitem__(6,99)))
        reject('scratch input changed',{'inputs.bin':original_raw(root,'inputs.bin')[:-1]+b'X'})
        reject('missing main family case',edit('plan.json',lambda x:x['MainIndices'].pop()))
        forged=edit('plan.json',lambda x:x.update(FamilySize=1));ready=json.loads(original_raw(root,'ready.json'));ready['PlanSHA256']=sha(forged['plan.json']);forged['ready.json']=json.dumps(ready).encode()
        reject('plan resealed with wrong family',forged)
        reject('heap calibration hidden',edit('heap/release-sharpest.json',lambda x:x['Rows'][0]['Calibration'].update(Allocations=0)))
        reject('heap leak',edit('heap/dev-rust.json',lambda x:x['Rows'][0]['Heap'].update(RemainingBlocks=1)))
        reject('heap allocation forged',edit('heap/release-rust.json',lambda x:x['Rows'][0]['Heap'].update(Allocations=1)))
        reject('heap runtime',edit('heap/release-sharpest.json',lambda x:x.update(Runtime='10.0.14')))
        data=bytearray(gzip.decompress(original_raw(root,'timing/0.bin.gz')));n=struct.unpack_from('<I',data,8)[0];at=12+n
        data[at+56:at+60]=struct.pack('<i',123)
        reject('wrong timed output',{'timing/0.bin.gz':gzip.compress(data,mtime=0)})
        data=bytearray(gzip.decompress(original_raw(root,'timing/0.bin.gz')));struct.pack_into('<i',data,at,27)
        reject('wrong sample order',{'timing/0.bin.gz':gzip.compress(data,mtime=0)})
        def metadata(index,modify):
            name=f'timing/{index}.bin.gz';data=gzip.decompress(original_raw(root,name));n=struct.unpack_from('<I',data,8)[0]
            meta=json.loads(data[12:12+n]);modify(meta);text=json.dumps(meta).encode()
            return {name:gzip.compress(data[:8]+struct.pack('<I',len(text))+text+data[12+n:],mtime=0)}
        reject('wrong warmup count',metadata(0,lambda x:x.update(Warmups=0)))
        reject('loaded CLR',metadata(0,lambda x:x.update(ClrModuleHandles=[1,0,0])))
        reject('wrong native loop address',metadata(0,lambda x:x.update(LoopEntry=1)))
        reject('wrong DLL export',metadata(0,lambda x:x['Modules'][0].update(Export=1)))
        reject('wrong in-section timing export',metadata(0,lambda x:x['Modules'][0].update(Export=x['Modules'][0]['Export']+1)))
        reject('wrong in-section memory export',edit('memory/0-sharpest.json',lambda x:x.update(Export=x['Export']+1)))
        reject('memory output forged',edit('memory/0-sharpest.json',lambda x:x['Values'].__setitem__(0,0)))
        reject('memory high-water forged',edit('memory/0-rust.json',lambda x:x['Snapshots'][5].update(PeakPrivateCommit=1)))
        reject('memory empty host work',edit('memory/0-empty.json',lambda x:x.update(Values=[0])))
    return dict(Verified=True,CoveredFiles=len(actual),CoveredBytes=manifest['CoveredBytes'],InheritedTests=result['InheritedFullTests'],
        NativeCorrectness=result['NativeCorrectness'],TimingProcesses=7,TimedOutputs=result['TimedOutputs'],HeapRecords=116,
        MemoryProcesses=21,BackgroundStable=result['BackgroundStable'],ExploratoryOverallPass=result['ExploratoryOverallPass'],
        NativeRerun=rerun_native,DamageChecks=rejections,FullAcceptance=False)

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('directory',type=Path);p.add_argument('--worktree',action='store_true')
    p.add_argument('--rerun-native',action='store_true');p.add_argument('--damage-checks',action='store_true');p.add_argument('--output',type=Path)
    a=p.parse_args();result=check(a.directory,a.worktree,a.rerun_native,a.damage_checks);text=json.dumps(result,ensure_ascii=False,indent=2)+'\n'
    if a.output:a.output.write_text(text,encoding='utf-8')
    print(text if not a.output else 'Archive verified; checks written to '+str(a.output))
