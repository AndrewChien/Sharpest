"""Verify conditional-view results and actual Sharpest/Rust DLL provenance."""
import argparse
import hashlib
import itertools
import json
from pathlib import Path
import runpy
import shutil
import tempfile


def require(condition,message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def oracle(name,count,seed):
    if count<0:
        return -1
    a=[(seed+17*i)&65535 for i in range(count)]
    b=[(seed-3*i)&65535 for i in range(count)]
    selected=a if seed&1==0 else b
    if name=='mutate':
        for i in range(count):
            selected[i]=(selected[i]*17+i)&65535
        return sum(x^y for x,y in zip(a,b))&65535
    if name=='nested':
        selected=a if seed&3==0 else b if seed&1==0 else [(seed^i)&65535 for i in range(count)]
    return sum(selected[count//4:])&65535


def verify(root):
    origin=read(root/'provenance.json')
    require(origin['PrimaryBaseline']=='Rust' and origin['FullAcceptance'] is False,'wrong scope')
    require((origin['Target'],origin['CPU'],origin['SharpestLLVM'])==('x86_64-pc-windows-msvc','x86-64','20.1.2') and
            'release: 1.98.1' in origin['RustVersion'] and 'LLVM version: 22.1.8' in origin['RustVersion'],'wrong toolchain')
    files={p.relative_to(root).as_posix() for name in ('sources','native') for p in (root/name).rglob('*') if p.is_file()}|{'outputs.json'}
    required={'sources/benchmarks/conditional-views/'+name for name in ('Kernels.sp','main.rs','Probe.cs')}
    required.update('sources/src/Sharpest.Compiler/'+name for name in ('Frontend.cs','BorrowReturns.cs','Lir.cs'))
    for profile in ('dev','release'):
        required.update(f'native/{profile}/{name}' for name in ('sharpest.dll','sharpest.ll','sharpest.codegen.ll','rust.dll','rust.ll','rust.s'))
        required.update(f'native/{profile}/codegen/{name}' for name in ('manifest.json','sharpest.disasm.txt','rust.disasm.txt','sharpest.pe.txt','rust.pe.txt'))
    require(required<=files and set(origin['SHA256'])==files,'incomplete provenance')
    for name,digest in origin['SHA256'].items():
        require(sha(root/name)==digest,'wrong fingerprint: '+name)
    pending=set(itertools.product(('dev','release'),('Sharpest','Rust'),('read','mutate','nested'),
                                 (-1,0,1,2,31,257,4096,65536),(-2147483648,-17,0,2,7,2147483647)))
    rows=read(root/'outputs.json')
    for row in rows:
        key=tuple(row[k] for k in ('Profile','Implementation','Export','Count','Seed'))
        require(key in pending,'duplicate or unexpected case'); pending.remove(key)
        require(row['Actual']==oracle(*key[2:]),'incorrect output')
    require(not pending,'missing outputs')
    helpers=runpy.run_path(str(root/'sources/eng/verify-ref-local-codegen.py'))
    images={}
    for profile in ('dev','release'):
        manifest=read(root/f'native/{profile}/codegen/manifest.json')
        require(manifest['PrimaryBaseline']=='Rust' and len(manifest['Binaries'])==2 and
                {b['Implementation'] for b in manifest['Binaries']}=={'sharpest','rust'},'wrong disassembly manifest')
        for row in manifest['Binaries']:
            path=root/f'native/{profile}/{row["Implementation"]}.dll'
            require(sha(path)==row['SHA256'],'disassembly image mismatch')
            images[profile+'/'+row['Implementation']]=helpers['pe_text'](path,('read','mutate','nested'))[1]
    return dict(PrimaryBaseline='Rust',FullAcceptance=False,VerifiedOutputs=len(rows),VerifiedFingerprints=len(files),Images=images,
        OptimizedIR={kind:helpers['ir_functions'](root/f'native/release/{file}',prefix,('read','mutate','nested'))
                     for kind,file,prefix in (('Sharpest','sharpest.codegen.ll','sharpest_export_'),('Rust','rust.ll',''))},
        Scope='Conditional views, slice reads and writes; no timing, live-heap or process-memory acceptance.')


def check_damaged(root):
    cases=('wrong-output','missing-output','duplicate-output','wrong-scope','wrong-toolchain','missing-source',
           'changed-binary','wrong-disassembly','missing-ir','wrong-export')
    for case in cases:
        with tempfile.TemporaryDirectory(prefix='sharpest-view-check-') as temporary:
            copy=Path(temporary)/'copy'; shutil.copytree(root,copy)
            origin=read(copy/'provenance.json')
            def update(name,mutate):
                path=copy/name
                data=read(path); mutate(data)
                path.write_text(json.dumps(data),encoding='utf-8')
                origin['SHA256'][name]=sha(path)
            if case=='wrong-output': update('outputs.json',lambda data:data[0].update(Actual=73))
            elif case=='missing-output': update('outputs.json',lambda data:data.pop())
            elif case=='duplicate-output': update('outputs.json',lambda data:data.append(data[0]))
            elif case=='wrong-scope': origin['PrimaryBaseline']='DotNetJIT'
            elif case=='wrong-toolchain': origin['CPU']='native'
            elif case=='missing-source':
                name='sources/src/Sharpest.Compiler/Lir.cs'; (copy/name).unlink(); del origin['SHA256'][name]
            elif case=='changed-binary':
                with (copy/'native/release/sharpest.dll').open('ab') as output: output.write(b'changed')
            elif case=='wrong-disassembly':
                update('native/release/codegen/manifest.json',lambda data:data['Binaries'][0].update(SHA256='0'*64))
            elif case=='missing-ir':
                name='native/release/sharpest.codegen.ll'; (copy/name).unlink(); del origin['SHA256'][name]
            elif case=='wrong-export': update('outputs.json',lambda data:data[0].update(Export='different'))
            (copy/'provenance.json').write_text(json.dumps(origin),encoding='utf-8')
            try:
                verify(copy)
            except (ValueError,KeyError):
                continue
            raise RuntimeError('damaged evidence accepted: '+case)
    return list(cases)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path)
    parser.add_argument('--save',action='store_true')
    parser.add_argument('--check-damaged',action='store_true')
    args=parser.parse_args(); root=args.directory.resolve(); result=verify(root)
    if args.check_damaged:
        result['RejectedDamagedCases']=check_damaged(root)
    if args.save:
        with (root/'verification.json').open('x',encoding='utf-8') as output:
            json.dump(result,output,indent=2)
    print(json.dumps(result,indent=2))
