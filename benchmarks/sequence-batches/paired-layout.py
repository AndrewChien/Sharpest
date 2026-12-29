"""Untimed paired link control: unchanged actual COFF functions precede changed ones."""
import argparse,copy,json,os,shutil,struct,sys,tempfile
from pathlib import Path
sys.dont_write_bytecode=True
import cleanup as E
S=E.S
HERE=Path(__file__).resolve().parent
F=S.load('paired_section_input',HERE/'function-sections.py')
PREFIX='.text$sharpest.'


def policy():
    return dict(revision=1,timed=False,production_change=False,performance_acceptance=False,adopted=False,
        selection='Compare both actual objects by function code, alignment, COMDAT and relocation target identity/addend/type. Identical functions first, changed functions last; same partition in both objects. No benchmark-name selection.',
        rewrite='Append group 0/1 section names to the COFF string table; update only section-header name references, matching section-symbol name references and string-table length. All instructions, relocations, section flags/order, other symbols, IR and compiler inputs preserved.',
        linking='Original MSVC arguments and exact tools. First re-link each unmodified object and require byte-identical original DLL. Then group and link. Verify full .text coverage, every export, unchanged function RVA/linked bytes/decoded relocation targets, complete results/guards and module heap requests.',
        scope='Experimental paired layout control, not a production ordering algorithm. Requires both actual objects; no absolute cross-DLL address equality claim. No timing, A/A qualification, whole-process memory, GC or build-speed acceptance.')


def coff_names(data):
    S.require(len(data)>=20,'Complete COFF header')
    machine,count,_,table,number,optional,_=struct.unpack_from('<HHIIIHH',data)
    strings=table+number*18
    S.require(machine==0x8664 and optional==0 and 20+count*40<=table<=strings and strings+4<=len(data),'Ordinary complete AMD64 COFF')
    size=struct.unpack_from('<I',data,strings)[0]
    S.require(size>=4 and strings+size==len(data),'Complete terminal COFF string table')
    def string(offset):
        S.require(4<=offset<size,'COFF string offset');end=data.find(b'\0',strings+offset)
        S.require(strings+offset<=end<len(data),'Terminated COFF string');return data[strings+offset:end].decode('utf-8')
    sections=[]
    for i in range(count):
        at=20+i*40;raw=data[at:at+8].rstrip(b'\0')
        name=string(int(raw[1:])) if raw.startswith(b'/') else raw.decode('utf-8')
        size_code=struct.unpack_from('<I',data,at+16)[0];flags=struct.unpack_from('<I',data,at+36)[0]
        sections.append((at,name,bool(flags&0x20 and size_code)))
    symbols=[];i=0
    while i<number:
        at=table+i*18;raw=data[at:at+8]
        name=string(struct.unpack_from('<I',raw,4)[0]) if raw[:4]==bytes(4) else raw.rstrip(b'\0').decode('utf-8')
        symbols.append((at,name));i+=1+data[at+17];S.require(i<=number,'Complete auxiliary symbol records')
    return strings,sections,symbols


def grouped_name(name,changed):
    S.require(name.startswith(PREFIX) and not name[len(PREFIX):].startswith(('0.','1.')),'Original named function section')
    return PREFIX+('1.' if name in changed else '0.')+name[len(PREFIX):]


def rewrite(data,changed):
    strings,sections,symbols=coff_names(data)
    names=[name for _,name,code in sections if code]
    S.require(len(names)==len(set(names)) and set(changed)<=set(names),'Complete distinct function partition')
    result=bytearray(data);offsets={};tail=bytearray()
    for name in names:
        offsets[name]=len(data)-strings+len(tail);tail+=grouped_name(name,changed).encode('utf-8')+b'\0'
    for at,name,code in sections:
        if code:
            label=('/'+str(offsets[name])).encode('ascii');S.require(len(label)<=8,'COFF section-name reference fits')
            result[at:at+8]=label.ljust(8,b'\0')
    for at,name in symbols:
        if name in offsets:result[at:at+8]=bytes(4)+struct.pack('<I',offsets[name])
    struct.pack_into('<I',result,strings,len(data)-strings+len(tail));result+=tail
    return bytes(result)


def objects(archive,level):
    return {kind:{r['name']:r for r in F.coff(archive/kind/(F.stem(kind,level)+'.obj'))['code'] if r['bytes']} for kind in ['parent','store']}


def partition(rows):
    a,b=rows['parent'],rows['store'];S.require(a.keys()==b.keys(),'Same complete input function set')
    changed={name for name in a if a[name]!=b[name]}
    return dict(common=sorted(set(a)-changed),changed=sorted(changed))


def linked(path,rows):
    image=F.PE(path);text=[r for r in image.sections if r[0]=='.text'];S.require(len(text)==1,'One linked code section')
    text=text[0];cursor=text[2];functions={}
    for name,row in sorted(rows.items()):
        cursor=(cursor+row['alignment']-1)//row['alignment']*row['alignment'];at=image.offset(cursor)
        code=image.data[at:at+row['bytes']];S.require(len(code)==row['bytes'],'Complete linked function')
        normalized=bytearray(code);targets=[]
        for offset,symbol,kind,addend in row['relocations']:
            S.require(kind==4 and len(bytes.fromhex(addend))==4,'REL32-only paired link control')
            displacement=struct.unpack_from('<i',code,offset)[0];extra=int.from_bytes(bytes.fromhex(addend),'little',signed=True)
            targets.append([offset,symbol,cursor+offset+4+displacement-extra]);normalized[offset:offset+4]=bytes(4)
        S.require(normalized.hex()==row['normalized_code'],'Every actual linked instruction matches its object')
        suffix=name[len(PREFIX):]
        if suffix.startswith(('0.','1.')):suffix=suffix[2:]
        if suffix.startswith('sharpest_export_'):S.require(image.export(suffix[len('sharpest_export_'):])==cursor,'Actual exported function RVA')
        functions[PREFIX+suffix]=dict(rva=cursor,bytes=code.hex(),targets=targets,alignment=row['alignment'])
        cursor+=row['bytes']
    S.require(cursor==text[2]+text[1],'Exactly cover complete actual linked code')
    return functions


def common_layout(before,after,names):
    S.require(set(names)<=before.keys() and set(names)<=after.keys(),'Every common linked function')
    for name in names:
        S.require(before[name]==after[name],'Unchanged function RVA, linked bytes, targets and alignment')


def link_args(tools,destination):return E.link_args(tools,destination,[*S.NAMES,*[n+'_batch' for n in S.NAMES]])


def sources():return dict(F.sources(),**{'paired-layout.py':Path(__file__),'test_paired_layout.py':HERE/'test_paired_layout.py'})


def transferred(folder,archive):
    for kind in ['parent','store']:
        for name in ['source','host']:
            S.require(S.inventory(folder/kind/name)==S.inventory(archive/kind/name),'Exact complete source and actual heap host transfer')
        S.require((folder/kind/'inputs.bin').read_bytes()==(archive/kind/'inputs.bin').read_bytes()==S.bundle(),'Exact complete original input bundle')


def report(folder,archive):
    reports=[]
    for level in [0,2]:
        original=objects(archive,level);split=partition(original);F.compare_sections(original['parent'],original['store'],level)
        actual={};images={}
        for kind in ['parent','store']:
            stem=F.stem(kind,level);obj=folder/kind/(stem+'.obj');expected=rewrite((archive/kind/(stem+'.obj')).read_bytes(),split['changed'])
            S.require(obj.read_bytes()==expected,'Only declared COFF name references and appended strings change')
            current={r['name']:r for r in F.coff(obj)['code'] if r['bytes']}
            for name,row in original[kind].items():
                other=copy.deepcopy(current[grouped_name(name,split['changed'])]);other['name']=name
                S.require(other==row,'Every function instruction, relocation and section attribute preserved')
            S.require(len(current)==len(original[kind]),'No extra or missing function')
            actual[kind]=linked(folder/kind/(stem+'.dll'),current);images[kind]=F.image_report(folder/kind/(stem+'.dll'))
            for suffix in ['.ll','.codegen.ll']:
                S.require((folder/kind/(stem+suffix)).read_bytes()==(archive/kind/(stem+suffix)).read_bytes(),'Original IR retained; no re-emission')
        common_layout(actual['parent'],actual['store'],split['common'])
        if level==0:
            S.require((folder/'parent/sharpest-o0.obj').read_bytes()==(folder/'store/sharpest-store-o0.obj').read_bytes(),'Identical O0 grouped objects')
        reports.append(dict(level=level,partition=split,functions=actual,images=images,common_layout_identical=True))
    return reports


def run(archive,folder,digest):
    S.require(os.name=='nt','Windows native paired link');S.require(S.sha(archive/'manifest.json')==digest,'Explicit input manifest')
    validation=F.verify(archive);origin=S.read(archive/'origin.json')
    tools={name:Path(info['path']) for name,info in origin['tools'].items() if name!='llvm'}
    folder.mkdir(parents=True,exist_ok=False);source=folder/'source';source.mkdir()
    for name,path in sources().items():shutil.copy2(path,source/name)
    S.save(folder/'origin.json',dict(policy=policy(),archive=str(archive),archive_sha256=digest,validation=validation,
        recorded_directory=str(folder),sources={n:S.sha(p) for n,p in sources().items()},tools={n:dict(path=str(p),sha256=S.sha(p)) for n,p in tools.items()}))
    for kind in ['parent','store']:
        dest=folder/kind;dest.mkdir();shutil.copytree(archive/kind/'source',dest/'source');shutil.copytree(archive/kind/'host',dest/'host');shutil.copy2(archive/kind/'inputs.bin',dest/'inputs.bin')
        S.save(dest/'versions.json',dict(recorded_directory=str(dest)))
        for level in [0,2]:
            name=F.stem(kind,level);control=folder/'unmodified-link'/kind;control.mkdir(parents=True,exist_ok=True)
            shutil.copy2(archive/kind/(name+'.obj'),control/(name+'.obj'))
            S.command(control,link_args(tools,control/name),name+'-link.log')
            S.require((control/(name+'.dll')).read_bytes()==(archive/kind/(name+'.dll')).read_bytes(),'Unmodified actual object re-links to original DLL')
            split=partition(objects(archive,level));(dest/(name+'.obj')).write_bytes(rewrite((archive/kind/(name+'.obj')).read_bytes(),split['changed']))
            for suffix in ['.ll','.codegen.ll']:shutil.copy2(archive/kind/(name+suffix),dest/(name+suffix))
            S.command(dest,link_args(tools,dest/name),name+'-link.log')
            S.command(dest,['dotnet',dest/'host/Host.dll',dest/(name+'.dll'),dest/'inputs.bin',dest/(name+'-outputs.bin')],name+'-heap.json')
            S.command(dest,[tools['dumpbin'],'/nologo','/disasm','/imports','/headers',dest/(name+'.dll')],name+'-image.txt')
    transferred(folder,archive);S.save(folder/'layout.json',report(folder,archive))
    S.save(folder/'results.json',{kind:S.verify_results(folder/kind,[F.stem(kind,level) for level in [0,2]]) for kind in ['parent','store']})
    S.check_inventory(archive);S.save(folder/'manifest.json',S.inventory(folder));print('manifest_sha256',S.sha(folder/'manifest.json'),flush=True)


def verify(folder,digest):
    S.require(S.sha(folder/'manifest.json')==digest,'Explicit output manifest');S.check_inventory(folder);origin=S.read(folder/'origin.json')
    S.require(origin['policy']==policy() and origin['sources']=={n:S.sha(p) for n,p in sources().items()}=={p.name:S.sha(p) for p in (folder/'source').iterdir()},'Complete frozen paired-link policy and source')
    archive=Path(origin['archive']);S.require(S.sha(archive/'manifest.json')==origin['archive_sha256'],'Frozen input manifest');S.check_inventory(archive)
    S.require(origin['validation']['manifest_sha256']==origin['archive_sha256'] and origin['validation']['policy']==S.read(archive/'origin.json')['policy'],'Actual original compiler validation')
    S.require(origin['tools']=={n:info for n,info in S.read(archive/'origin.json')['tools'].items() if n!='llvm'},'Exact original tool identities');transferred(folder,archive)
    tools={n:Path(info['path']) for n,info in origin['tools'].items()}
    for name,path in tools.items():S.require(S.sha(path)==origin['tools'][name]['sha256'],'Exact actual linker and libraries')
    recorded=Path(origin['recorded_directory'])
    for kind in ['parent','store']:
        for level in [0,2]:
            name=F.stem(kind,level)
            for directory in [Path('unmodified-link')/kind,Path(kind)]:
                launch=S.read(folder/directory/(name+'-link.log.command.json'))
                S.require(launch['command']==list(map(str,link_args(tools,recorded/directory/name))) and launch['exit_code']==0 and launch['pid']>0,'Actual original and grouped links')
            S.require((folder/'unmodified-link'/kind/(name+'.obj')).read_bytes()==(archive/kind/(name+'.obj')).read_bytes() and (folder/'unmodified-link'/kind/(name+'.dll')).read_bytes()==(archive/kind/(name+'.dll')).read_bytes(),'Exact unmodified actual object and DLL control')
            with tempfile.TemporaryDirectory() as temp:
                replay=Path(temp);shutil.copy2(folder/kind/(name+'.obj'),replay/(name+'.obj'))
                S.command(replay,link_args(tools,replay/name),'link.log')
                S.require((replay/(name+'.dll')).read_bytes()==(folder/kind/(name+'.dll')).read_bytes(),'Byte-identical actual grouped DLL re-link')
    layout=report(folder,archive);S.require(layout==S.read(folder/'layout.json'),'Complete RVA/byte/target replay')
    results={kind:S.verify_results(folder/kind,[F.stem(kind,level) for level in [0,2]]) for kind in ['parent','store']}
    S.require(results==S.read(folder/'results.json'),'Complete results/guards and module heap observations');S.check_inventory(folder);S.check_inventory(archive)
    return dict(policy=policy(),layout=layout,results=results,manifest_sha256=S.sha(folder/'manifest.json'))


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('action',choices=['run','verify']);p.add_argument('paths',nargs='+',type=Path);p.add_argument('--manifest-sha256',required=True);a=p.parse_args();paths=[v.resolve() for v in a.paths]
    if a.action=='run':S.require(len(paths)==2,'run <verified-section-pair> <new-output> --manifest-sha256 <input-digest>');run(*paths,a.manifest_sha256)
    else:S.require(len(paths)==1,'verify <paired-link> --manifest-sha256 <output-digest>');print(json.dumps(verify(paths[0],a.manifest_sha256),ensure_ascii=False,indent=2))
