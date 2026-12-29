"""Build an untimed function-section/prefix candidate from actual parent/store compilers."""
import argparse,json,os,re,shutil,struct,sys,tempfile
from pathlib import Path
sys.dont_write_bytecode=True
import cleanup as E
S=E.S
HERE=Path(__file__).resolve().parent
P=S.load('section_store_candidate',HERE/'store-paths.py')
PE_HELPER=HERE/'pe-helper.py'
if not PE_HELPER.exists():PE_HELPER=S.ROOT/'eng/verify-stack-probes.py'
PE=S.load('section_pe',PE_HELPER).PE
INIT=b'LLVMParseCommandLineOptions(2, ["sharpest", "-x86-branches-within-32B-boundaries"], "");'
PREFIX=b'LLVMParseCommandLineOptions(3, ["sharpest", "-x86-branches-within-32B-boundaries", "-x86-pad-max-prefix-size=1"], "");'
SNAPSHOT=b'            // Snapshot the actual module after the pass pipeline, before instruction selection.'
SECTIONS=b'''            for (var function = LLVMGetFirstFunction(module); function != 0; function = LLVMGetNextFunction(function))
            {
                if (LLVMCountBasicBlocks(function) == 0) continue;
                var name = LLVMGetValueName2(function, out var length);
                LLVMSetSection(function, ".text$sharpest." + Marshal.PtrToStringUTF8(name, checked((int)length)));
            }
'''
DECLARATION=b'    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMGetVersion'
APIS=b'''    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetValueName2(nint value, out nuint length);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMSetSection(nint global, [MarshalAs(UnmanagedType.LPUTF8Str)] string section);
'''


def patch(original):
    newline=b'\r\n' if b'\r\n' in original else b'\n'
    for old,new in [(INIT,PREFIX),(SNAPSHOT,SECTIONS+SNAPSHOT),(DECLARATION,APIS+DECLARATION)]:
        S.require(original.count(old)==1,'Exactly one function-section patch site')
        original=original.replace(old,new.replace(b'\n',newline))
    return original


def policy():
    return dict(revision=1,timed=False,production_change=False,performance_acceptance=False,adopted=False,
        candidate='One named .text$sharpest.<function> section per defined function; retain 32-byte branch mitigation and allow at most one existing/added prefix byte. Apply to both actual parent and store compiler controls.',
        scope='No pass, CPU, feature, linkage, COMDAT or source algorithm change. Optimized IR differs only by function sections. Check every unchanged function code section and relocation by target identity, not symbol-table index.',
        acceptance='Untimed isolated candidate. Preserve old failed timing batches. New timing, full language gate, whole-process memory, GC and build-speed acceptance require separate evidence.')


def sources():
    return dict(P.sources(),**{'function-sections.py':Path(__file__),'test_function_sections.py':HERE/'test_function_sections.py','pe-helper.py':PE_HELPER})


def sectioned_ir(original):
    S.require(' section "' not in original,'No existing explicit function sections')
    return re.sub(r'^(define [^\n]*?@([^ (]+)\([^\n]*?) \{$',
        lambda match:match[1]+' section ".text$sharpest.'+match[2]+'" {',original,flags=re.M)


def coff(path):
    data=path.read_bytes()
    machine,count,_,table,symbol_count,optional,_=struct.unpack_from('<HHIIIHH',data)
    S.require(machine==0x8664 and optional==0,'Ordinary AMD64 COFF object')
    strings=table+symbol_count*18
    def string(offset):return data[offset:data.index(b'\0',offset)].decode('utf-8')
    def name(offset):
        raw=data[offset:offset+8]
        return string(strings+struct.unpack_from('<I',raw,4)[0]) if raw[:4]==bytes(4) else raw.rstrip(b'\0').decode('utf-8')
    symbols={};index=0
    while index<symbol_count:
        offset=table+index*18;symbols[index]=name(offset);index+=1+data[offset+17]
    sections=[]
    for index in range(count):
        offset=20+index*40;label=data[offset:offset+8].rstrip(b'\0').decode('ascii')
        if label.startswith('/'):label=string(strings+int(label[1:]))
        size,raw,relocations=struct.unpack_from('<III',data,offset+16)
        number=struct.unpack_from('<H',data,offset+32)[0];flags=struct.unpack_from('<I',data,offset+36)[0]
        if not flags&0x20:continue
        S.require(not flags&0x1000000 and raw+size<=len(data),'Supported, complete code section')
        code=bytearray(data[raw:raw+size]);entries=[]
        for i in range(number):
            at,symbol,kind=struct.unpack_from('<IIH',data,relocations+i*10)
            S.require(kind==1 or 2<=kind<=9 or kind==11,'Supported AMD64 code relocation')
            width=8 if kind==1 else 4
            S.require(at+width<=len(code) and symbol in symbols,'Code relocation range/target')
            entries.append([at,symbols[symbol],kind,code[at:at+width].hex()]);code[at:at+width]=bytes(width)
        alignment=(flags>>20)&15
        sections.append(dict(name=label,bytes=size,alignment=1<<(alignment-1) if alignment else 1,comdat=bool(flags&0x1000),
            normalized_code=code.hex(),relocations=entries))
    return dict(sections=count,code=sections)


def stem(kind,level):return f'sharpest-{"store-" if kind=="store" else ""}o{level}'


def build_args(folder,cli,kind,level):
    args=S.build_args(folder,cli,level,None);args[-1]=folder/(stem(kind,level)+'.dll');return args


def image_report(path):
    image=PE(path)
    return dict(bytes=len(image.data),image_bytes=image.u32(image.optional+56),imports=image.imports(),
        sections={row[0]:dict(virtual_bytes=row[1],raw_bytes=row[3]) for row in image.sections},
        exports={name:image.export(name) for name in [*S.NAMES,*[n+'_batch' for n in S.NAMES]]})


def compare_sections(before,after,level):
    S.require(before.keys()==after.keys(),'Same parent/store function set')
    changed=[name for name in before if before[name]!=after[name]]
    allowed={'.text$sharpest.sharpest_export_'+name+'_batch' for name in S.NAMES}
    S.require(set(changed)<=allowed,'Every scalar/unrelated code section and relocation preserved')
    S.require(set(changed)==(allowed if level else set()),'Exercise all six actual store transformations; O0 unchanged')
    return changed


def changes(output,prepared,store):
    reports=[]
    for level in [0,2]:
        objects={};expected={}
        for kind,archive in [('parent',prepared),('store',store)]:
            name=stem(kind,level);folder=output/kind
            for suffix in ['.ll','.codegen.ll']:
                original=(archive/(name+suffix)).read_text(encoding='utf-8')
                actual=(folder/(name+suffix)).read_text(encoding='utf-8')
                S.require(actual==(sectioned_ir(original) if suffix=='.codegen.ll' else original),'Exact actual IR and only function-section changes')
            expected[kind]={'.text$sharpest.'+n for n in E.functions(original)}
            obj=coff(folder/(name+'.obj'));objects[kind]={row['name']:row for row in obj['code'] if row['bytes']}
            S.require(set(objects[kind])==expected[kind],'Exactly one nonempty section per defined function')
            S.require(all(not row['comdat'] for row in objects[kind].values()),'No new COMDAT/linkage policy')
            image=image_report(folder/(name+'.dll'))
            for export,rva in image['exports'].items():
                section=objects[kind]['.text$sharpest.sharpest_export_'+export]
                S.require(rva%section['alignment']==0,'Actual linked export preserves object section alignment')
            reports.append(dict(kind=kind,level=level,object_bytes=(folder/(name+'.obj')).stat().st_size,
                object_sha256=S.sha(folder/(name+'.obj')),image=image,code_sections=len(objects[kind])))
        changed=compare_sections(objects['parent'],objects['store'],level)
        if not level:S.require((output/'parent'/('sharpest-o0.obj')).read_bytes()==(output/'store'/('sharpest-store-o0.obj')).read_bytes(),'Exact O0 parent/store object control')
        reports.append(dict(level=level,changed_sections=changed))
    return reports


def original_input(prepared,store,kind,name):
    if kind=='store':return store/'compiler-workspace'/name
    if name in ['Directory.Build.props','global.json']:return prepared/'source'/name
    if name=='lib/Sharpest.Text/Utf8.sp':return store/'source/Utf8.sp'
    return prepared/'source/compiler-source'/name


def run(prepared,store,output):
    S.require(os.name=='nt','Windows native compiler')
    S.require(not any(os.environ.get(k) for k in ['SHARPEST_TARGET_CPU','SHARPEST_TARGET_FEATURES','SHARPEST_LLVM_PASSES']),'No external compiler overrides')
    S.verify(prepared);P.verify(store);parent=S.read(store/'origin.json')
    S.require(Path(parent['prepared'])==prepared and parent['prepared_manifest_sha256']==S.sha(prepared/'manifest.json'),'Same actual parent for both compiler controls')
    output.mkdir(parents=True,exist_ok=False);source=output/'source';source.mkdir()
    for name,path in sources().items():shutil.copy2(path,source/name)
    tools=E.toolchain();tools['llvm']=prepared/'compiler/runtimes/win-x64/native/libLLVM.dll'
    origin=dict(policy=policy(),prepared=str(prepared),store=str(store),prepared_sha256=S.sha(prepared/'manifest.json'),store_sha256=S.sha(store/'manifest.json'),
        sources={name:S.sha(path) for name,path in sources().items()},tools={name:dict(path=str(path),sha256=S.sha(path)) for name,path in tools.items()},compilers={})
    helper=S.load('section_features',prepared/'source/export-helper.py')
    for kind in ['parent','store']:
        workspace=output/(kind+'-compiler');before=parent['compiler_source_before' if kind=='parent' else 'compiler_source_after']
        for name,digest in before.items():
            src=original_input(prepared,store,kind,name);S.require(S.sha(src)==digest,'Actual original compiler source')
            dest=workspace/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(src,dest)
        native=workspace/'src/Sharpest.Compiler/NativeLlvm.cs';native.write_bytes(patch(native.read_bytes()))
        origin['compilers'][kind]=dict(before=before,after={n:S.sha(workspace/n) for n in before})
        project=workspace/'src/Sharpest.Cli/Sharpest.Cli.csproj'
        S.command(output,['dotnet','restore',project,'--locked-mode'],kind+'-restore.log')
        S.command(output,['dotnet','build',project,'-c','Release','--no-restore'],kind+'-build.log')
        folder=output/kind;folder.mkdir();(folder/'source').mkdir()
        for name in ['Kernels.sp','Batch.sp']:shutil.copy2(prepared/'source'/name,folder/'source'/name)
        shutil.copytree(prepared/'host',folder/'host');shutil.copy2(prepared/'inputs.bin',folder/'inputs.bin')
        S.save(folder/'versions.json',dict(recorded_directory=str(folder)))
        cli=workspace/'src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll'
        for level in [0,2]:
            name=stem(kind,level)
            S.command(folder,build_args(folder,cli,kind,level),name+'-build.log',{'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':helper.FEATURES})
            S.command(folder,['dotnet',folder/'host/Host.dll',folder/(name+'.dll'),folder/'inputs.bin',folder/(name+'-outputs.bin')],name+'-heap.json')
            S.command(folder,[tools['dumpbin'],'/nologo','/disasm','/symbols',folder/(name+'.obj')],name+'-object.txt')
            S.command(folder,[tools['dumpbin'],'/nologo','/disasm','/imports','/headers',folder/(name+'.dll')],name+'-image.txt')
    S.save(output/'origin.json',origin)
    S.save(output/'changes.json',changes(output,prepared,store))
    S.save(output/'results.json',{kind:S.verify_results(output/kind,[stem(kind,level) for level in [0,2]]) for kind in ['parent','store']})
    S.check_inventory(prepared);S.check_inventory(store);S.save(output/'manifest.json',S.inventory(output))


def verify(output):
    S.check_inventory(output);origin=S.read(output/'origin.json');S.require(origin['policy']==policy(),'Exact untimed section candidate policy')
    S.require(origin['sources']=={n:S.sha(p) for n,p in sources().items()}=={p.name:S.sha(p) for p in (output/'source').iterdir()},'Complete candidate verifier dependencies')
    prepared,store=Path(origin['prepared']),Path(origin['store']);S.verify(prepared);P.verify(store)
    S.require([S.sha(p/'manifest.json') for p in [prepared,store]]==[origin['prepared_sha256'],origin['store_sha256']],'Actual original archive identities')
    for info in origin['tools'].values():S.require(S.sha(Path(info['path']))==info['sha256'],'Actual tool identity')
    helper=S.load('replay_section_features',prepared/'source/export-helper.py')
    S.require(set(origin['compilers'])=={'parent','store'},'Both compiler controls required')
    for kind,inputs in origin['compilers'].items():
        workspace=output/(kind+'-compiler');project=workspace/'src/Sharpest.Cli/Sharpest.Cli.csproj'
        expected=S.read(store/'origin.json')['compiler_source_before' if kind=='parent' else 'compiler_source_after']
        S.require(inputs['before']==expected and inputs['after'].keys()==expected.keys(),'Complete original compiler input set')
        for name,digest in expected.items():
            original=original_input(prepared,store,kind,name);actual=workspace/name
            S.require(S.sha(original)==digest and S.sha(actual)==inputs['after'][name],'Actual compiler input identities')
            S.require(actual.read_bytes()==(patch(original.read_bytes()) if name=='src/Sharpest.Compiler/NativeLlvm.cs' else original.read_bytes()),'Only declared compiler changes')
        for action,args in [('restore',['dotnet','restore',project,'--locked-mode']),('build',['dotnet','build',project,'-c','Release','--no-restore'])]:
            launch=S.read(output/(kind+'-'+action+'.log.command.json'))
            S.require(launch['command']==list(map(str,args)) and launch['exit_code']==0 and launch['pid']>0,'Actual candidate compiler build')
        cli=workspace/'src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll'
        with tempfile.TemporaryDirectory() as temp:
            replay=Path(temp);shutil.copytree(output/kind/'source',replay/'source')
            for level in [0,2]:
                name=stem(kind,level)
                S.command(replay,build_args(replay,cli,kind,level),name+'.log',{'SHARPEST_TARGET_CPU':'x86-64','SHARPEST_TARGET_FEATURES':helper.FEATURES})
                for suffix in ['.ll','.codegen.ll','.obj','.dll']:
                    S.require((replay/(name+suffix)).read_bytes()==(output/kind/(name+suffix)).read_bytes(),'Actual compiler exact product replay')
                launch=S.read(output/kind/(name+'-build.log.command.json'))
                S.require(launch['command']==list(map(str,build_args(output/kind,cli,kind,level))) and launch['exit_code']==0 and launch['pid']>0,'Actual original payload build')
    report=changes(output,prepared,store);S.require(S.read(output/'changes.json')==report,'Exact code/section report replay')
    results={kind:S.verify_results(output/kind,[stem(kind,level) for level in [0,2]]) for kind in ['parent','store']}
    S.require(S.read(output/'results.json')==results,'Every actual output/guard and module heap request')
    S.check_inventory(output);S.check_inventory(prepared);S.check_inventory(store)
    return dict(policy=policy(),reports=report,results=results,files=len(S.read(output/'manifest.json')),manifest_sha256=S.sha(output/'manifest.json'))


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='run':S.require(len(paths)==3,'run <parent> <store> <new-output>');run(*paths)
    else:S.require(len(paths)==1,'verify <output>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
