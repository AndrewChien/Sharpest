"""Untimed nullable-drop threading experiment; never changes the default compiler."""
import argparse,ctypes as C,json,os,re,shutil,subprocess,sys,tempfile
from pathlib import Path
sys.dont_write_bytecode=True
import study as S

HERE=Path(__file__).resolve().parent
HELPER=HERE/'llvm-helper.py'
if not HELPER.exists():HELPER=S.ROOT/'eng/ablate-append-passes.py'
API=S.load('cleanup_llvm',HELPER)
PASSES='function(instsimplify,correlated-propagation,jump-threading,simplifycfg)'
NAMES=[f'sharpest-{kind}-o{level}' for level in [0,2] for kind in ['parent','thread']]
PATCH_FROM=b'"function(instsimplify,correlated-propagation,simplifycfg)", "drop guard cleanup"'
PATCH_TO=b'"'+PASSES.encode()+b'", "drop guard cleanup"'


def candidate_source(original):
    S.require(original.count(PATCH_FROM)==1,'Exactly one production drop-guard pipeline')
    return original.replace(PATCH_FROM,PATCH_TO)


def policy():
    return dict(revision=1,timed=False,performance_acceptance=False,production_change=False,
        candidate=PASSES,selection='The existing production drop guard cleanup callers; existing pure-cycle loop cleanup and attribute protection remain unchanged.',
        scope='Build an isolated compiler from frozen production sources with exactly one pipeline-string replacement. O0 unchanged. No extra O2 run, unswitching, alias or allocation assumptions. Parent is the actual prepared production object, not re-emitted text IR.',
        checking='Four actual compiler libraries: complete scalar and batch outputs, eight guards, module-local IAT heap requests, real 17B allocation/free controls. Both Rust references remain in the separately verified prepared study.',
        acceptance='Correctness and code generation evidence only. Independent timing must retain parent, candidate, both Rust references and actual byte-identical A/A pairs. No speed, full-memory, GC or build-time acceptance.')


def functions(ir):
    attributes=dict(re.findall(r'^attributes #(\d+) = (.+)$',ir,re.M))
    return {name:re.sub(r'#(\d+)',lambda a:attributes[a[1]],body) for body,name in
        re.findall(r'^(define [^\n]*?@([^ (]+)\(.*?^\})',ir,re.M|re.S)}


class Llvm(API.Llvm):
    def __init__(self,path):
        super().__init__(path)
        p=C.c_void_p
        signatures={'GetNamedFunction':(p,p,C.c_char_p),'GetFirstUse':(p,p),'GetNextUse':(p,p),'GetUser':(p,p),
            'IsACallInst':(p,p),'GetCalledValue':(p,p),'GetInstructionParent':(p,p),'GetBasicBlockParent':(p,p),
            'GetValueName2':(p,p,C.POINTER(C.c_size_t))}
        for name,(result,*arguments) in signatures.items():
            function=getattr(self.dll,'LLVM'+name);function.restype=result;function.argtypes=arguments;setattr(self,name,function)

    def name(self,value):
        length=C.c_size_t();data=self.GetValueName2(value,C.byref(length));return C.string_at(data,length.value).decode('utf-8')

    def thread(self,context,module,machine,options):
        release=self.GetNamedFunction(module,b'sharpest_dealloc');selected=set()
        if not release:return []
        for use in self.values(self.GetFirstUse,self.GetNextUse,release):
            call=self.GetUser(use)
            if self.IsACallInst(call) and self.GetCalledValue(call)==release:
                selected.add(self.GetBasicBlockParent(self.GetInstructionParent(call)))
        if not selected:return []
        index=2**32-1
        kinds=[self.GetEnumAttributeKindForName(name,len(name)) for name in [b'alwaysinline',b'noinline',b'optnone']]
        attributes=[self.CreateEnumAttribute(context,kind,0) for kind in kinds];protected=[]
        try:
            for function in self.values(self.GetFirstFunction,self.GetNextFunction,module):
                if not self.CountBasicBlocks(function) or function in selected:continue
                original=[self.GetEnumAttributeAtIndex(function,index,kind) for kind in kinds];protected.append((function,original))
                if original[0]:self.RemoveEnumAttributeAtIndex(function,index,kinds[0])
                for n in [1,2]:
                    if not original[n]:self.AddAttributeAtIndex(function,index,attributes[n])
            self.run(module,PASSES,machine,options)
        finally:
            for function,original in protected:
                for n in [2,1]:
                    if not original[n]:self.RemoveEnumAttributeAtIndex(function,index,kinds[n])
                if original[0]:self.AddAttributeAtIndex(function,index,original[0])
        return sorted(map(self.name,selected))

    def emit(self,source,destination,level,candidate,features):
        context=self.ContextCreate();module=C.c_void_p();machine=options=None;error=C.c_void_p()
        try:
            data=source.read_bytes();buffer=self.CreateMemoryBufferWithMemoryRangeCopy(data,len(data),b'sharpest.ll')
            self.check(self.ParseIRInContext(context,buffer,C.byref(module),C.byref(error)),error)
            error=C.c_void_p();target=C.c_void_p()
            self.check(self.GetTargetFromTriple(b'x86_64-pc-windows-msvc',C.byref(target),C.byref(error)),error)
            machine=self.CreateTargetMachine(target,b'x86_64-pc-windows-msvc',b'x86-64',features.encode(),level,0,0)
            S.require(machine,'Existing target machine');options=self.CreatePassBuilderOptions()
            selected=self.thread(context,module,machine,options) if candidate and level else []
            error=C.c_void_p();self.check(self.VerifyModule(module,2,C.byref(error)),error)
            error=C.c_void_p();self.check(self.PrintModuleToFile(module,str(destination.with_suffix('.codegen.ll')).encode(),C.byref(error)),error)
            error=C.c_void_p();self.check(self.TargetMachineEmitToFile(machine,module,str(destination.with_suffix('.obj')).encode(),1,C.byref(error)),error)
            return selected
        finally:
            if options:self.DisposePassBuilderOptions(options)
            if machine:self.DisposeTargetMachine(machine)
            if module:self.DisposeModule(module)
            self.ContextDispose(context)


def toolchain():
    vswhere=Path('C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe')
    vs=Path(subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],encoding='utf-8').strip())
    version=lambda p:tuple(map(int,p.name.split('.')))
    msvc=max((vs/'VC/Tools/MSVC').iterdir(),key=version)
    sdk=max((Path('C:/Program Files (x86)/Windows Kits/10/Lib')).iterdir(),key=version)
    return dict(linker=msvc/'bin/Hostx64/x64/link.exe',dumpbin=msvc/'bin/Hostx64/x64/dumpbin.exe',
        kernel32=sdk/'um/x64/kernel32.lib',runtime=msvc/'lib/x64/libcmt.lib',memory=msvc/'lib/x64/libvcruntime.lib')


def link_args(tools,destination,exports):
    return [tools['linker'],'/nologo','/machine:x64','/dll','/noentry','/nodefaultlib','/opt:ref','/opt:icf','/Brepro',
        '/out:'+str(destination.with_suffix('.dll')),'/implib:'+str(destination.with_suffix('.lib')),destination.with_suffix('.obj'),
        *[tools[k] for k in ['kernel32','runtime','memory']],*['/export:'+name+'=sharpest_export_'+name for name in exports]]


def changes(folder,level):
    before=functions((folder/f'sharpest-parent-o{level}.codegen.ll').read_text(encoding='utf-8'))
    after=functions((folder/f'sharpest-thread-o{level}.codegen.ll').read_text(encoding='utf-8'))
    callers=[name for name,body in before.items() if re.search(r'call.*@sharpest_dealloc\(',body)]
    S.require(before.keys()==after.keys(),'No added or removed functions')
    changed=[name for name in before if before[name]!=after[name]]
    S.require(set(changed)<=set(callers),'Definitions outside direct deallocation callers preserved')
    if level:S.require(changed,'Exercise actual candidate transformations')
    else:S.require(not changed and (folder/'sharpest-parent-o0.obj').read_bytes()==(folder/'sharpest-thread-o0.obj').read_bytes(),'O0 exact object negative control')
    return dict(level=level,deallocation_callers=callers,changed=changed,object_bytes={kind:(folder/f'sharpest-{kind}-o{level}.obj').stat().st_size for kind in ['parent','thread']})


def compiler_inputs(prepared,workspace):
    inputs={p.relative_to(prepared/'source/compiler-source').as_posix():p for p in (prepared/'source/compiler-source').rglob('*') if p.is_file()}
    inputs.update({name:prepared/'source'/name for name in ['Directory.Build.props','global.json']})
    inputs['lib/Sharpest.Text/Utf8.sp']=S.ROOT/'lib/Sharpest.Text/Utf8.sp'
    baseline={name:S.sha(path) for name,path in inputs.items()}
    for name,path in inputs.items():
        target=workspace/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(path,target)
    native=workspace/'src/Sharpest.Compiler/NativeLlvm.cs';native.write_bytes(candidate_source(native.read_bytes()))
    return baseline,{name:S.sha(workspace/name) for name in inputs}


def build_args(folder,cli,level):
    args=S.build_args(folder,cli,level,None);args[-1]=folder/f'sharpest-thread-o{level}.dll';return args


def run(prepared,output):
    S.require(os.name=='nt','Windows x64');S.verify(prepared)
    S.require(not any(os.environ.get(k) for k in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']),'No external target/pass overrides')
    output.mkdir(parents=True,exist_ok=False);source=output/'source';source.mkdir()
    for name,path in [('cleanup.py',Path(__file__)),('test_cleanup.py',HERE/'test_cleanup.py'),('study.py',HERE/'study.py'),('llvm-helper.py',HELPER)]:shutil.copy2(path,source/name)
    for name in ['Kernels.sp','Batch.sp']:shutil.copy2(prepared/'source'/name,source/name)
    for name in ['inputs.bin']:shutil.copy2(prepared/name,output/name)
    shutil.copytree(prepared/'host',output/'host')
    S.save(output/'versions.json',dict(recorded_directory=str(output)))
    tools=toolchain();llvm_path=prepared/'compiler/runtimes/win-x64/native/libLLVM.dll'
    workspace=output/'compiler-workspace';before,after=compiler_inputs(prepared,workspace)
    cli=workspace/'src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll'
    origin=dict(policy=policy(),prepared=str(prepared),prepared_manifest_sha256=S.sha(prepared/'manifest.json'),
        compiler_cli=str(cli),compiler_source_before=before,compiler_source_after=after,
        tools={k:dict(path=str(v),sha256=S.sha(v)) for k,v in dict(tools,llvm=llvm_path).items()},
        source_sha256={p.name:S.sha(p) for p in source.iterdir()})
    S.save(output/'origin.json',origin);helper=S.load('cleanup_features',prepared/'source/export-helper.py');reports=[]
    project=workspace/'src/Sharpest.Cli/Sharpest.Cli.csproj'
    S.command(output,['dotnet','restore',project,'--locked-mode'],'candidate-restore.log')
    S.command(output,['dotnet','build',project,'-c','Release','--no-restore'],'candidate-build.log')
    for level in [0,2]:
        for kind in ['parent','thread']:
            stem=output/f'sharpest-{kind}-o{level}'
            if kind=='parent':
                for suffix in ['.ll','.codegen.ll','.obj','.dll']:shutil.copy2(prepared/f'sharpest-o{level}{suffix}',stem.with_suffix(suffix))
            else:S.command(output,build_args(output,cli,level),stem.name+'-build.log',{'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':helper.FEATURES})
            S.command(output,['dotnet',output/'host/Host.dll',stem.with_suffix('.dll'),output/'inputs.bin',output/(stem.name+'-outputs.bin')],stem.name+'-heap.json')
            S.command(output,[tools['dumpbin'],'/nologo','/disasm','/symbols',stem.with_suffix('.obj')],stem.name+'-object.txt')
            S.command(output,[tools['dumpbin'],'/nologo','/disasm','/imports','/headers',stem.with_suffix('.dll')],stem.name+'-image.txt')
        reports.append(changes(output,level))
    S.save(output/'changes.json',reports);S.save(output/'results.json',S.verify_results(output,NAMES))
    S.require(S.sha(prepared/'manifest.json')==origin['prepared_manifest_sha256'],'Parent manifest unchanged');S.check_inventory(prepared)
    S.save(output/'manifest.json',S.inventory(output))


def verify(output):
    S.check_inventory(output);origin=S.read(output/'origin.json');S.require(origin['policy']==policy(),'Exact untimed candidate policy')
    S.require(S.sha(Path(__file__))==S.sha(output/'source/cleanup.py') and S.sha(HERE/'study.py')==S.sha(output/'source/study.py') and S.sha(HELPER)==S.sha(output/'source/llvm-helper.py'),'Exact replay sources')
    S.require(origin['source_sha256']=={p.name:S.sha(p) for p in (output/'source').iterdir()},'Frozen source set/bytes')
    prepared=Path(origin['prepared']);S.verify(prepared);S.require(S.sha(prepared/'manifest.json')==origin['prepared_manifest_sha256'],'Frozen prepared study')
    for info in origin['tools'].values():S.require(S.sha(Path(info['path']))==info['sha256'],'Exact tool bytes')
    tools={k:v['path'] for k,v in origin['tools'].items()};helper=S.load('cleanup_replay_features',prepared/'source/export-helper.py');reports=[]
    workspace=output/'compiler-workspace';changed=[name for name in origin['compiler_source_before'] if origin['compiler_source_before'][name]!=origin['compiler_source_after'][name]]
    S.require(changed==['src/Sharpest.Compiler/NativeLlvm.cs'],'Exactly one changed compiler input')
    S.require(origin['compiler_source_after']=={name:S.sha(workspace/name) for name in origin['compiler_source_before']},'Actual isolated compiler sources')
    for name,value in origin['compiler_source_before'].items():
        parent=prepared/'source/compiler-source'/name
        if name in ['Directory.Build.props','global.json']:parent=prepared/'source'/name
        if name.startswith('lib/'):S.require(value==origin['compiler_source_after'][name],'Embedded library unchanged');continue
        S.require(S.sha(parent)==value,'Frozen production compiler input')
        S.require((workspace/name).read_bytes()==(candidate_source(parent.read_bytes()) if name in changed else parent.read_bytes()),'Only the specified compiler pipeline changes')
    recorded=Path(S.read(output/'versions.json')['recorded_directory']);cli=Path(origin['compiler_cli'])
    for log,args in [('candidate-restore.log',['dotnet','restore',recorded/'compiler-workspace/src/Sharpest.Cli/Sharpest.Cli.csproj','--locked-mode']),
                     ('candidate-build.log',['dotnet','build',recorded/'compiler-workspace/src/Sharpest.Cli/Sharpest.Cli.csproj','-c','Release','--no-restore'])]:
        launch=S.read(output/(log+'.command.json'));S.require(launch['command']==list(map(str,args)) and launch['exit_code']==0 and launch['pid']>0,'Actual isolated compiler build')
    with tempfile.TemporaryDirectory() as temporary:
        replay=Path(temporary);(replay/'source').mkdir()
        for name in ['Kernels.sp','Batch.sp']:shutil.copy2(output/'source'/name,replay/'source'/name)
        for level in [0,2]:
            S.command(replay,build_args(replay,cli,level),f'o{level}.log',{'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':helper.FEATURES})
            for suffix in ['.ll','.codegen.ll','.obj','.dll']:
                S.require((replay/f'sharpest-thread-o{level}{suffix}').read_bytes()==(output/f'sharpest-thread-o{level}{suffix}').read_bytes(),'Exact actual compiler replay')
                S.require((output/f'sharpest-parent-o{level}{suffix}').read_bytes()==(prepared/f'sharpest-o{level}{suffix}').read_bytes(),'Exact production parent')
            launch=S.read(output/(f'sharpest-thread-o{level}-build.log.command.json'))
            S.require(launch['command']==list(map(str,build_args(recorded,cli,level))) and launch['overrides']=={'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':helper.FEATURES} and launch['exit_code']==0 and launch['pid']>0,'Actual candidate compilation')
            reports.append(changes(output,level))
    S.require(reports==S.read(output/'changes.json'),'Recomputed function selection and changes')
    results=S.verify_results(output,NAMES);S.require(results==S.read(output/'results.json'),'Recomputed complete values and module resources')
    return dict(policy=policy(),changes=reports,results=results,files=len(S.read(output/'manifest.json')),manifest_sha256=S.sha(output/'manifest.json'))


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='run':S.require(len(paths)==2,'run <prepared-study> <new-output>');run(*paths)
    else:S.require(len(paths)==1,'verify <output>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
