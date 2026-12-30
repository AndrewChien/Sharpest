"""Check dumpbin bytes against an actual DLL and trace its bounded zero-length scalar paths."""
import argparse,json,re,struct,sys
from pathlib import Path
sys.dont_write_bytecode=True
import study as S
HERE=Path(__file__).resolve().parent
PE_HELPER=HERE/'pe-helper.py'
if not PE_HELPER.exists():PE_HELPER=S.ROOT/'eng/verify-stack-probes.py'
PE=S.load('empty_scalar_pe',PE_HELPER).PE


def instructions(image,text,base):
    rows=[]
    for line in text.splitlines():
        match=re.fullmatch(r'  ([0-9A-F]{16}): ((?:[0-9A-F]{2} )*[0-9A-F]{2})\s+(\S.*)',line)
        if match:rows.append(dict(address=int(match[1],16),hex=match[2],assembly=match[3]));continue
        match=re.fullmatch(r' {20}((?:[0-9A-F]{2} )*[0-9A-F]{2})',line)
        if match and rows:rows[-1]['hex']+=' '+match[1]
    S.require(rows and len({r['address'] for r in rows})==len(rows),'Nonempty unique instruction addresses')
    for row in rows:
        data=bytes.fromhex(row['hex']);offset=image.offset(row['address']-base)
        S.require(image.data[offset:offset+len(data)]==data,'Disassembly bytes equal actual DLL')
        row.update(rva=row['address']-base,bytes=len(data))
    return {r['address']:r for r in rows}


def trace(rows,start):
    pc=start;regs={'ecx':0,'rcx':0};zero=sign=None;path=[]
    def put(reg,value):
        regs[reg]=value
        if reg.startswith('e'):regs['r'+reg[1:]]=value
        elif re.fullmatch(r'r(?:[89]|1[0-5])d',reg):regs[reg[:-1]]=value
    for _ in range(100):
        S.require(pc in rows,'Path remains in checked instructions')
        row=rows[pc];path.append(row);raw=bytes.fromhex(row['hex']);parts=row['assembly'].split(None,1)
        op=parts[0];args=[v.strip() for v in parts[1].split(',')] if len(parts)>1 else [];nxt=pc+len(raw)
        if op in ['push','nop']:pass
        elif op=='pop':
            reg=args[0];regs.pop(reg,None)
            if reg.startswith('r'):regs.pop(reg+'d' if reg[1:].isdigit() else 'e'+reg[1:],None)
        elif op in ['add','sub']:
            S.require(args[0]=='rsp','Only stack adjustment on empty path');zero=sign=None
        elif op=='mov':
            S.require(args[1] in regs,'Known empty scalar register');put(args[0],regs[args[1]])
        elif op=='xor':
            S.require(args[0]==args[1],'Only self-xor on empty path');put(args[0],0);zero=True;sign=False
        elif op=='test':
            S.require(args[0]==args[1] and args[0] in regs,'Known empty scalar test');zero=regs[args[0]]==0;sign=regs[args[0]]<0
        elif op in ['jmp','js','je']:
            taken=True if op=='jmp' else sign if op=='js' else zero;S.require(taken is not None,'Known branch flags')
            if taken:
                width=1 if raw[0] in [0xEB,0x74,0x78] else 4
                S.require(raw[0] in [0xEB,0xE9,0x74,0x78,0x0F],'Relative branch encoding')
                nxt+=int.from_bytes(raw[-width:],byteorder='little',signed=True)
        elif op=='ret':
            S.require(regs.get('eax')==0,'Complete scalar zero result')
            return dict(instructions=len(path),instruction_bytes=sum(r['bytes'] for r in path),
                branches=sum(r['assembly'].split()[0] in ['jmp','js','je'] for r in path),path=path)
        else:raise ValueError('Unsupported empty-path instruction: '+row['assembly'])
        pc=nxt
    raise ValueError('Bounded empty scalar path')


def report(dll,dump):
    image=PE(dll);base=struct.unpack_from('<Q',image.data,image.optional+24)[0]
    rows=instructions(image,dump.read_text(encoding='utf-8-sig'),base)
    return dict(timed=False,scope='Zero-length scalar path only; instruction counts are not speed, cycle or full-memory evidence.',
        dll_sha256=S.sha(dll),dump_sha256=S.sha(dump),dll_bytes=len(image.data),
        text_bytes=next(s[1] for s in image.sections if s[0]=='.text'),checked_instructions=len(rows),
        paths={name:trace(rows,base+image.export(name)) for name in S.NAMES})


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('dll',type=Path);parser.add_argument('dump',type=Path)
    args=parser.parse_args();print(json.dumps(report(args.dll.resolve(),args.dump.resolve()),ensure_ascii=False,indent=2))
