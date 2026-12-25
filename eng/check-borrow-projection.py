"""Check the frozen projection evidence and reject deliberately damaged copies."""
import argparse
import copy
import hashlib
import json
from pathlib import Path
import runpy
import shutil
import tempfile


verifier=runpy.run_path(str(Path(__file__).with_name('verify-borrow-projection.py')))
verify,require,read=map(verifier.get,('verify','require','read'))


def write(path,value):
    path.write_text(json.dumps(value,indent=2)+'\n',encoding='utf-8')


def rehash(root,relative):
    path=root/'provenance.json'
    origin=read(path)
    origin['SHA256'][relative]=hashlib.sha256((root/relative).read_bytes()).hexdigest().upper()
    write(path,origin)


def damage(root,kind):
    origin_path=root/'provenance.json'
    origin=read(origin_path)
    if kind in ('wrong-output','missing-output','duplicate-output','unexpected-output'):
        path=root/'outputs.json';rows=read(path)
        if kind=='wrong-output': rows[0]['Actual']=rows[0]['Expected']=rows[0]['Actual']+1
        elif kind=='missing-output': rows.pop()
        elif kind=='duplicate-output': rows[-1]=copy.deepcopy(rows[0])
        else: rows[0]['Count']=3
        write(path,rows);rehash(root,'outputs.json')
    elif kind in ('baseline','scope','target','cpu','rust-version','rust-llvm','fingerprint','missing-fingerprint'):
        if kind=='baseline': origin['PrimaryBaseline']='DotNet'
        elif kind=='scope': origin['FullAcceptance']=True
        elif kind=='target': origin['Target']='other'
        elif kind=='cpu': origin['CPU']='native'
        elif kind=='rust-version': origin['RustVersion']=['release: other','LLVM version: 22.1.8']
        elif kind=='rust-llvm': origin['RustVersion']=['release: 1.98.1','LLVM version: other']
        elif kind=='fingerprint': origin['SHA256']['outputs.json']='0'*64
        else: del origin['SHA256']['outputs.json']
        write(origin_path,origin)
    elif kind=='missing-disassembly':
        relative='native/release/codegen/rust.disasm.txt'
        (root/relative).unlink();del origin['SHA256'][relative];write(origin_path,origin)
    elif kind in ('image-mismatch','duplicate-image'):
        relative='native/release/codegen/manifest.json';path=root/relative;manifest=read(path)
        if kind=='image-mismatch': manifest['Binaries'][0]['SHA256']='0'*64
        else: manifest['Binaries'].append(copy.deepcopy(manifest['Binaries'][0]))
        write(path,manifest);rehash(root,relative)
    elif kind=='invalid-pe':
        relative='native/release/sharpest.dll';path=root/relative;data=bytearray(path.read_bytes())
        offset=int.from_bytes(data[0x3c:0x40],'little');data[offset:offset+4]=b'BAD!'
        path.write_bytes(data);rehash(root,relative)
        manifest_path=root/'native/release/codegen/manifest.json';manifest=read(manifest_path)
        manifest['Binaries'][0]['SHA256']=hashlib.sha256(data).hexdigest().upper()
        write(manifest_path,manifest);rehash(root,'native/release/codegen/manifest.json')


def check(root):
    result=verify(root)
    rejected=[]
    kinds=('wrong-output','missing-output','duplicate-output','unexpected-output','baseline','scope',
           'target','cpu','rust-version','rust-llvm','fingerprint','missing-fingerprint',
           'missing-disassembly','image-mismatch','duplicate-image','invalid-pe')
    with tempfile.TemporaryDirectory(prefix='sharpest-projection-') as directory:
        for index,kind in enumerate(kinds):
            trial=Path(directory)/str(index);shutil.copytree(root,trial)
            damage(trial,kind)
            try: verify(trial)
            except (ValueError,KeyError,OSError): rejected.append(kind)
            else: raise ValueError('damaged evidence accepted: '+kind)
    require(len(rejected)==len(kinds),'incomplete rejection checks')
    return dict(VerifiedOutputs=result['VerifiedOutputs'],RejectedMutations=rejected)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path)
    args=parser.parse_args()
    print(json.dumps(check(args.directory.resolve()),indent=2))
