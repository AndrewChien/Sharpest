"""Verify frozen Sharpest/Rust projected move-and-restore outputs and actual native images."""
import argparse
import hashlib
import itertools
import json
from pathlib import Path
import runpy


def require(condition,message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def verify(root):
    origin=read(root/'provenance.json')
    require(origin['PrimaryBaseline']=='Rust' and origin['FullAcceptance'] is False,'wrong scope')
    require((origin['Target'],origin['CPU'],origin['SharpestLLVM'])==('x86_64-pc-windows-msvc','x86-64','20.1.2') and
            'release: 1.98.1' in origin['RustVersion'] and 'LLVM version: 22.1.8' in origin['RustVersion'],'wrong toolchain')
    expected={p.relative_to(root).as_posix() for name in ('sources','native') for p in (root/name).rglob('*') if p.is_file()}|{'outputs.json'}
    required={'outputs.json','sources/benchmarks/borrow-projection/Kernels.sp',
              'sources/benchmarks/borrow-projection/main.rs','sources/benchmarks/borrow-projection/Probe.cs',
              'sources/eng/verify-ref-local-codegen.py','sources/src/Sharpest.Compiler/Lir.cs',
              'sources/src/Sharpest.Ownership/OwnershipChecker.cs'}
    for profile in ('dev','release'):
        required.update(f'native/{profile}/{name}' for name in ('sharpest.dll','sharpest.ll','sharpest.codegen.ll','rust.dll','rust.ll','rust.s'))
        required.update(f'native/{profile}/codegen/{name}' for name in ('manifest.json','sharpest.disasm.txt','rust.disasm.txt','sharpest.pe.txt','rust.pe.txt'))
    require(required<=expected and set(origin['SHA256'])==expected,'incomplete provenance')
    for relative,digest in origin['SHA256'].items():
        require(sha(root/relative)==digest,'wrong fingerprint: '+relative)
    pending=set(itertools.product(('dev','release'),('Sharpest','Rust'),('fields','rebuild'),(-1,0,1,2,31,257,4096),(-2147483648,-17,0,7,2147483647)))
    rows=read(root/'outputs.json')
    for row in rows:
        key=tuple(row[k] for k in ('Profile','Implementation','Export','Count','Seed'))
        require(key in pending,'duplicate or unexpected output')
        pending.remove(key)
        a,b,c,d=row['Seed']%65536,3,5,7
        for i in range(row['Count']):
            if i%2==0:
                a=(17*a+i)%65536
                if row['Export']=='rebuild': b=(b+i+3)%65536
            else:
                c=(17*c+i)%65536
                if row['Export']=='rebuild': d=(d+i+3)%65536
        require(row['Actual']==row['Expected']==a^b^c^d,'wrong output')
    require(not pending,'missing outputs')
    shared=runpy.run_path(str(root/'sources/eng/verify-ref-local-codegen.py'))
    pe=shared['pe_text']
    images={}
    for profile in ('dev','release'):
        manifest=read(root/f'native/{profile}/codegen/manifest.json')
        require(manifest['PrimaryBaseline']=='Rust' and len(manifest['Binaries'])==2 and {b['Implementation'] for b in manifest['Binaries']}=={'sharpest','rust'},'wrong disassembly')
        for binary in manifest['Binaries']:
            impl=binary['Implementation']
            path=root/f'native/{profile}/{impl}.dll'
            require(sha(path)==binary['SHA256'],'wrong disassembly image')
            images[profile+'/'+impl]=pe(path,('fields','rebuild'))[1]
    return dict(PrimaryBaseline='Rust',FullAcceptance=False,VerifiedOutputs=len(rows),VerifiedFingerprints=len(expected),Images=images,
                OptimizedIR={impl:shared['ir_functions'](root/f'native/release/{name}',prefix,('fields','rebuild'))
                             for impl,name,prefix in (('Sharpest','sharpest.codegen.ll','sharpest_export_'),('Rust','rust.ll',''))},
                Scope='Projected field writes through one selected ref; correctness and code generation, no timing or process-memory acceptance.')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path)
    parser.add_argument('--save',action='store_true')
    args=parser.parse_args()
    result=verify(args.directory.resolve())
    if args.save:
        with (args.directory/'verification.json').open('x',encoding='utf-8') as file:
            json.dump(result,file,indent=2)
            file.write('\n')
    print(json.dumps(result,indent=2))
