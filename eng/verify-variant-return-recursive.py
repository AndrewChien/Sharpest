"""Check recursive return outputs, remaining calls and actual PE function ranges."""
import argparse,hashlib,itertools,json,re,runpy
from pathlib import Path


def verify(root,eng):
    oracle=runpy.run_path(str(eng/'analyze-variant-returns.py'))['oracle']
    PE=runpy.run_path(str(eng/'verify-stack-probes.py'))['PE']
    rows=json.loads((root/'recursive/outputs.json').read_text(encoding='utf-8-sig'))
    keys=set(itertools.product(['sharpest','rust','before'],[-1,0,1,7,8,15,16,31,32,33,257,4096],[-2147483648,-17,0,7,2147483647]))
    for row in rows:
        key=row['Implementation'],row['Rounds'],row['Seed']
        assert key in keys;keys.remove(key)
        assert row['Actual']==row['Expected']==oracle('recursive',row['Rounds'],row['Seed']),key
    assert not keys
    report={}
    for impl in ['sharpest','rust','before']:
        native=root/'recursive/native'
        binary=native/f'{impl}.dll'
        pe=PE(binary)
        start,code=pe.function(pe.export('recursive'))
        disasm=(native/'codegen'/f'{impl}.disasm.txt').read_text(encoding='utf-8-sig')
        instructions=[(int(a,16)-0x180000000,t.strip()) for a,t in re.findall(r'^  ([0-9A-F]{16}): (.+)$',disasm,re.M)]
        calls=[int(m[1],16)-0x180000000 for at,text in instructions if start<=at<start+len(code)
               if (m:=re.fullmatch(r'call\s+([0-9A-F]{16})',text))]
        assert len(calls)==1,(impl,calls)
        helper,helper_code=pe.function(calls[0])
        assert any(helper<=at<helper+len(helper_code) and re.fullmatch(r'call\s+0*'+f'{0x180000000+helper:X}',text)
                   for at,text in instructions),(impl,'missing recursive call')
        ir=(native/('rust.ll' if impl=='rust' else impl+'.codegen.ll')).read_text(encoding='utf-8-sig')
        if impl=='rust':
            assert re.search(r'define internal fastcc void .*visit\(ptr .*sret\(',ir)
        elif impl=='sharpest':
            assert 'define internal fastcc void @s0(ptr noalias' in ir and 'sret(%sharpest.variant0)' in ir
            assert 'phi %sharpest.variant' not in ir and 'extractvalue' not in ir
        else:
            assert 'phi %sharpest.variant' in ir and 'extractvalue' in ir
        report[impl]={'ExportBytes':len(code),'RecursiveHelperBytes':len(helper_code),
                      'ExportRVA':f'0x{start:X}','HelperRVA':f'0x{helper:X}',
                      'SHA256':hashlib.sha256(binary.read_bytes()).hexdigest().upper(),
                      'ImportDLLs':pe.imports(),'RecursiveCallPreserved':True}
    return {'PrimaryBaseline':'Rust','FullAcceptance':False,'VerifiedOutputs':len(rows),'Images':report}


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path)
    parser.add_argument('--save',action='store_true')
    args=parser.parse_args()
    result=verify(args.directory.resolve(),Path(__file__).resolve().parent)
    text=json.dumps(result,indent=2)
    if args.save:
        with (args.directory/'recursive/verification.json').open('x',encoding='utf-8') as output:output.write(text+'\n')
    print(text)
