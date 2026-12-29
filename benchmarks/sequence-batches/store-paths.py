"""Build and replay an isolated short-store-path compiler candidate, without timing."""
import argparse,os,shutil,sys,tempfile
from pathlib import Path
sys.dont_write_bytecode=True
import cleanup as E
S=E.S
HERE=Path(__file__).resolve().parent
TEMPLATE=S.ROOT/'eng/candidates/NativeLlvm.StorePaths.cs'
if (HERE/'NativeLlvm.StorePaths.cs').exists():TEMPLATE=HERE/'NativeLlvm.StorePaths.cs'
TEST_TEMPLATE=TEMPLATE.with_name('StorePathCandidateTests.cs')
MARKER=b'        if (!loopsChanged && !guardsChanged) return;'
REPLACEMENT=b'        var storesChanged = SpecializeDropStorePaths(context, module, machine, options, callers);\n        if (!loopsChanged && !guardsChanged && !storesChanged) return;'
NAMES=[f'sharpest-{kind}-o{level}' for level in [0,2] for kind in ['parent','store']]


def patch(original):
    S.require(original.count(MARKER)==1,'Single late cleanup insertion point')
    newline=b'\r\n' if b'\r\n' in original else b'\n'
    return original.replace(MARKER,REPLACEMENT.replace(b'\n',newline))


def policy():
    return dict(revision=1,timed=False,performance_acceptance=False,production_change=False,
        candidate='Generic invariant store-cycle selection, guarded threading, clone one two-block plain-store path per selected function, LLVM scalar/CFG cleanup. No loop-idiom pass or extra O2 run.',
        legality='Only a pure conditional header and a latch with pure operations and ordinary stores. One unconditional external predecessor, header phi edges exactly preheader/latch, chosen latch phi input, explicit continuation phis, condition outside the CFG cycle. No loads/calls/volatile/atomic stores in cloned path. Freeze the condition at the original loop entry. No work-arm cloning, allocation assumptions, benchmark-name selection or global compiler option changes.',
        checking='Actual isolated compiler, O0 exact object negative control, O2 scalar definitions unchanged, complete output/guards and module-local heap requests against actual parent and both frozen Rust references.',
        acceptance='Untimed candidate only. Old failed qualifications remain. Timing, whole-process memory, GC, build speed and full language acceptance are separate.')


def build_args(folder,cli,level):
    args=S.build_args(folder,cli,level,None);args[-1]=folder/f'sharpest-store-o{level}.dll';return args


def sources():
    return {'store-paths.py':Path(__file__),'test_store_paths.py':HERE/'test_store_paths.py',
        'cleanup.py':HERE/'cleanup.py','study.py':HERE/'study.py','llvm-helper.py':E.HELPER,
        'NativeLlvm.StorePaths.cs':TEMPLATE,'StorePathCandidateTests.cs':TEST_TEMPLATE,
        'Utf8.sp':HERE/'Utf8.sp' if (HERE/'Utf8.sp').exists() else S.ROOT/'lib/Sharpest.Text/Utf8.sp'}


def changes(folder,level):
    before=E.functions((folder/f'sharpest-parent-o{level}.codegen.ll').read_text(encoding='utf-8'))
    after=E.functions((folder/f'sharpest-store-o{level}.codegen.ll').read_text(encoding='utf-8'))
    S.require(before.keys()==after.keys(),'No added/removed function definitions')
    changed=[name for name in before if before[name]!=after[name]]
    allowed=['sharpest_export_'+name+'_batch' for name in S.NAMES]
    S.require(set(changed)<=set(allowed),'All scalar and unrelated definitions/attributes unchanged')
    if not level:
        S.require(not changed and (folder/'sharpest-parent-o0.obj').read_bytes()==(folder/'sharpest-store-o0.obj').read_bytes(),'O0 exact compiler object negative control')
    else:
        S.require(changed,'Exercise actual code changes')
        for name in allowed:
            S.require(after[name].count('call fastcc ptr @sharpest_alloc_uninit')==before[name].count('call fastcc ptr @sharpest_alloc_uninit')==1,'One unchanged allocation work arm')
            S.require(after[name].count('call fastcc void @sharpest_dealloc')==1,'One shared nonempty release')
        S.require(after['sharpest_export_control_batch'].count('call fastcc i16 @s6')==1,'Noinline reader body not duplicated')
    return dict(level=level,changed=changed,object_bytes={kind:(folder/f'sharpest-{kind}-o{level}.obj').stat().st_size for kind in ['parent','store']},
        dll_bytes={kind:(folder/f'sharpest-{kind}-o{level}.dll').stat().st_size for kind in ['parent','store']})


def run(prepared,output):
    S.require(os.name=='nt','Windows native compiler');S.verify(prepared)
    S.require(not any(os.environ.get(k) for k in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']),'No external compiler overrides')
    output.mkdir(parents=True,exist_ok=False);source=output/'source';source.mkdir()
    for name,path in sources().items():shutil.copy2(path,source/name)
    for name in ['Kernels.sp','Batch.sp']:shutil.copy2(prepared/'source'/name,source/name)
    shutil.copy2(prepared/'inputs.bin',output/'inputs.bin');shutil.copytree(prepared/'host',output/'host')
    workspace=output/'compiler-workspace';inputs={p.relative_to(prepared/'source/compiler-source').as_posix():p for p in (prepared/'source/compiler-source').rglob('*') if p.is_file()}
    inputs.update({name:prepared/'source'/name for name in ['Directory.Build.props','global.json']});inputs['lib/Sharpest.Text/Utf8.sp']=sources()['Utf8.sp']
    before={n:S.sha(p) for n,p in inputs.items()}
    for name,path in inputs.items():
        dest=workspace/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(path,dest)
    native=workspace/'src/Sharpest.Compiler/NativeLlvm.cs';native.write_bytes(patch(native.read_bytes()))
    new='src/Sharpest.Compiler/NativeLlvm.StorePaths.cs';shutil.copy2(TEMPLATE,workspace/new)
    after={n:S.sha(workspace/n) for n in list(before)+[new]};cli=workspace/'src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll'
    tools=E.toolchain();llvm=prepared/'compiler/runtimes/win-x64/native/libLLVM.dll'
    S.save(output/'versions.json',dict(recorded_directory=str(output)))
    S.save(output/'origin.json',dict(policy=policy(),prepared=str(prepared),prepared_manifest_sha256=S.sha(prepared/'manifest.json'),compiler_cli=str(cli),
        compiler_source_before=before,compiler_source_after=after,sources={p.name:S.sha(p) for p in source.iterdir()},
        tools={k:dict(path=str(v),sha256=S.sha(v)) for k,v in dict(tools,llvm=llvm).items()}))
    project=workspace/'src/Sharpest.Cli/Sharpest.Cli.csproj'
    S.command(output,['dotnet','restore',project,'--locked-mode'],'candidate-restore.log')
    S.command(output,['dotnet','build',project,'-c','Release','--no-restore'],'candidate-build.log')
    helper=S.load('store_features',prepared/'source/export-helper.py');reports=[]
    for level in [0,2]:
        for kind in ['parent','store']:
            stem=output/f'sharpest-{kind}-o{level}'
            if kind=='parent':
                for suffix in ['.ll','.codegen.ll','.obj','.dll']:shutil.copy2(prepared/f'sharpest-o{level}{suffix}',stem.with_suffix(suffix))
            else:S.command(output,build_args(output,cli,level),stem.name+'-build.log',{'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':helper.FEATURES})
            S.command(output,['dotnet',output/'host/Host.dll',stem.with_suffix('.dll'),output/'inputs.bin',output/(stem.name+'-outputs.bin')],stem.name+'-heap.json')
            S.command(output,[tools['dumpbin'],'/nologo','/disasm','/symbols',stem.with_suffix('.obj')],stem.name+'-object.txt')
            S.command(output,[tools['dumpbin'],'/nologo','/disasm','/imports','/headers',stem.with_suffix('.dll')],stem.name+'-image.txt')
        reports.append(changes(output,level))
    S.save(output/'changes.json',reports);S.save(output/'results.json',S.verify_results(output,NAMES))
    S.check_inventory(prepared);S.save(output/'manifest.json',S.inventory(output))


def verify(output):
    S.check_inventory(output);origin=S.read(output/'origin.json');S.require(origin['policy']==policy(),'Exact candidate policy')
    S.require(origin['sources']=={p.name:S.sha(p) for p in (output/'source').iterdir()},'Complete frozen sources')
    for name,path in sources().items():
        S.require(S.sha(path)==origin['sources'][name],'Exact candidate verifier sources')
    prepared=Path(origin['prepared']);S.verify(prepared);S.require(S.sha(prepared/'manifest.json')==origin['prepared_manifest_sha256'],'Exact parent and Rust preparation')
    before,after=origin['compiler_source_before'],origin['compiler_source_after'];workspace=output/'compiler-workspace'
    S.require(set(after)-set(before)=={'src/Sharpest.Compiler/NativeLlvm.StorePaths.cs'} and set(before)<=set(after),'One added candidate source')
    S.require([n for n in before if before[n]!=after[n]]==['src/Sharpest.Compiler/NativeLlvm.cs'],'Only the declared compiler insertion')
    S.require(after=={n:S.sha(workspace/n) for n in after} and (workspace/'src/Sharpest.Compiler/NativeLlvm.StorePaths.cs').read_bytes()==TEMPLATE.read_bytes(),'Exact actual compiler candidate inputs')
    for name,digest in before.items():
        parent=prepared/'source/compiler-source'/name
        if name in ['Directory.Build.props','global.json']:parent=prepared/'source'/name
        if name=='lib/Sharpest.Text/Utf8.sp':parent=output/'source/Utf8.sp'
        S.require(S.sha(parent)==digest,'Every original compiler input linked to actual parent')
    parent=prepared/'source/compiler-source/src/Sharpest.Compiler/NativeLlvm.cs'
    S.require((workspace/'src/Sharpest.Compiler/NativeLlvm.cs').read_bytes()==patch(parent.read_bytes()),'Exact insertion bytes')
    for info in origin['tools'].values():S.require(S.sha(Path(info['path']))==info['sha256'],'Exact tool bytes')
    helper=S.load('store_replay_features',prepared/'source/export-helper.py');cli=Path(origin['compiler_cli']);reports=[]
    recorded=Path(S.read(output/'versions.json')['recorded_directory'])
    for log,args in [('candidate-restore.log',['dotnet','restore',recorded/'compiler-workspace/src/Sharpest.Cli/Sharpest.Cli.csproj','--locked-mode']),
                     ('candidate-build.log',['dotnet','build',recorded/'compiler-workspace/src/Sharpest.Cli/Sharpest.Cli.csproj','-c','Release','--no-restore'])]:
        launch=S.read(output/(log+'.command.json'));S.require(launch['command']==list(map(str,args)) and launch['exit_code']==0 and launch['pid']>0,'Actual isolated compiler build')
    with tempfile.TemporaryDirectory() as temporary:
        replay=Path(temporary);(replay/'source').mkdir()
        for name in ['Kernels.sp','Batch.sp']:shutil.copy2(output/'source'/name,replay/'source'/name)
        for level in [0,2]:
            S.command(replay,build_args(replay,cli,level),f'o{level}.log',{'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':helper.FEATURES})
            for suffix in ['.ll','.codegen.ll','.obj','.dll']:
                S.require((replay/f'sharpest-store-o{level}{suffix}').read_bytes()==(output/f'sharpest-store-o{level}{suffix}').read_bytes(),'Exact actual compiler product replay')
                S.require((output/f'sharpest-parent-o{level}{suffix}').read_bytes()==(prepared/f'sharpest-o{level}{suffix}').read_bytes(),'Actual production parent bytes')
            reports.append(changes(output,level))
            launch=S.read(output/(f'sharpest-store-o{level}-build.log.command.json'))
            S.require(launch['command']==list(map(str,build_args(recorded,cli,level))) and launch['overrides']=={'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':helper.FEATURES} and
                launch['exit_code']==0 and launch['pid']>0,'Actual candidate compilation and explicit target features')
    S.require(reports==S.read(output/'changes.json'),'Every structural claim reproduced')
    results=S.verify_results(output,NAMES);S.require(results==S.read(output/'results.json'),'All actual outputs and resources reproduced')
    S.check_inventory(output)
    return dict(policy=policy(),changes=reports,results=results,manifest_sha256=S.sha(output/'manifest.json'))


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('action',choices=['run','verify']);p.add_argument('paths',nargs='+',type=Path);a=p.parse_args();paths=[v.resolve() for v in a.paths]
    if a.action=='run':S.require(len(paths)==2,'run <prepared-study> <new-candidate>');run(*paths)
    else:S.require(len(paths)==1,'verify <candidate>');print(__import__('json').dumps(verify(paths[0]),ensure_ascii=False,indent=2))
