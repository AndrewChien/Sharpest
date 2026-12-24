"""Inspect frozen vector loops and follow Rust shim calls in the actual DLL."""
import argparse,hashlib,json,re,runpy,struct
from pathlib import Path


def inspect(batch,eng):
    PE=runpy.run_path(str(eng/'verify-stack-probes.py'))['PE']
    pe_text=runpy.run_path(str(eng/'verify-variant-codegen.py'))['pe_text']
    report={}
    for impl in ['sharpest','rust']:
        native=batch/'native'
        binary=native/f'{impl}.dll'
        pe=PE(binary)
        _,image=pe_text(binary)
        exports=sorted(int(value,16) for value in image['ExportRVAs'].values())
        disasm=(native/'codegen'/f'{impl}.disasm.txt').read_text(encoding='utf-8-sig')
        instructions=[(int(a,16)-0x180000000,t.strip()) for a,t in re.findall(r'^  ([0-9A-F]{16}): (.+)$',disasm,re.M)]
        ir=(native/('sharpest.codegen.ll' if impl=='sharpest' else 'rust.ll')).read_text(encoding='utf-8-sig')
        rows={}
        for name in ['fields','niche','both','embedded']:
            symbol=('sharpest_export_' if impl=='sharpest' else '')+name
            body=re.search(r'^define [^\n]* @'+symbol+r'\(.*?^}',ir,re.M|re.S)[0]
            assert not any(token in body for token in ['alloca ',' load ',' store '])
            targets=re.findall(r'\bcall\b[^\n@]*@([^ (]+)\(',body)
            vector='llvm.vector.reduce.add.v4i32' in body
            assert vector==(impl=='sharpest' or name=='fields')
            if impl=='sharpest' or name=='fields':
                assert targets==['llvm.vector.reduce.add.v4i32'],(impl,name,targets)
            else:
                assert len(targets)==1 and '__rust_no_alloc_shim_is_unstable_v2' in targets[0]
            start=pe.export(name)
            try:
                function_start,code=pe.function(start)
                assert function_start==start
                end=start+len(code)
                boundary='PE .pdata'
            except ValueError:
                text_section=next(section for section in pe.sections if section[0]=='.text')
                limit=next((rva for rva in exports if rva>start),text_section[2]+text_section[1])
                body_instructions=[(at,text) for at,text in instructions if start<=at<limit]
                while body_instructions[-1][1].startswith(('nop','int         3')):body_instructions.pop()
                last,opcode=body_instructions[-1]
                assert opcode in ['ret','ud2']
                end=last+(1 if opcode=='ret' else 2)
                boundary='last terminal instruction before next export, excluding trailing alignment'
            calls=[at for at,text in instructions if start<=at<end and text.startswith('call')]
            shims=[]
            if impl=='rust' and name!='fields':
                assert len(calls)==1
                for at in calls:
                    offset=pe.offset(at)
                    assert pe.data[offset]==0xE8
                    target=at+5+struct.unpack_from('<i',pe.data,offset+1)[0]
                    assert pe.data[pe.offset(target)]==0xC3
                    shims.append({'CallRVA':f'0x{at:X}','TargetRVA':f'0x{target:X}',
                                  'TargetFirstInstruction':'ret','TargetFirstByte':'C3'})
            else:assert not calls
            rows[name]={'HotFunctionBytes':end-start,'FunctionBoundary':boundary,'VectorReduction':vector,
                        'AllocaInstructions':0,'LoadInstructions':0,'StoreInstructions':0,
                        'OptimizedIRCalls':targets,'ActualShimCalls':shims}
        report[impl]={'SHA256':hashlib.sha256(binary.read_bytes()).hexdigest().upper(),
                      'ImportDLLs':pe.imports(),'Functions':rows}
    return {'PrimaryBaseline':'Rust','FullAcceptance':False,'Images':report,
            'Scope':'Actual production DLLs and their frozen optimized IR; no rebuild, no assumption that a smaller function is faster, and no isolated attribution of timing to the shim.'}


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory',type=Path)
    parser.add_argument('--save',action='store_true')
    args=parser.parse_args()
    result=inspect(args.directory.resolve(),Path(__file__).resolve().parent)
    text=json.dumps(result,indent=2)
    if args.save:
        with (args.directory/'verification/cost-codegen.json').open('x',encoding='utf-8') as output:output.write(text+'\n')
    print(text)
