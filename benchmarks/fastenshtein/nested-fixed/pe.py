"""Exact fixed-base variants of unsigned, generated AMD64 PE32+ test libraries."""
import hashlib,struct

BASES=[0x200000000000+i*0x1000000 for i in range(5)]

def require(ok,message):
    if not ok:raise ValueError(message)

def image(data):
    def u(fmt,at):
        size=struct.calcsize(fmt);require(0<=at<=len(data)-size,'Bounded PE field')
        return struct.unpack_from(fmt,data,at)[0]
    require(data[:2]==b'MZ','DOS image');pe=u('<I',0x3c)
    require(data[pe:pe+4]==b'PE\0\0' and u('<H',pe+4)==0x8664,'AMD64 PE image')
    count=u('<H',pe+6);optional=pe+24;size=u('<H',pe+20)
    require(1<=count<=96 and size>=240 and u('<H',optional)==0x20b,'Complete PE32+ optional header')
    require(u('<I',optional+108)>=16,'Complete image directories')
    require(u('<Q',optional+112+4*8)==0,'Unsigned generated measurement image')
    sections=[]
    for i in range(count):
        at=optional+size+i*40
        name=data[at:at+8].split(b'\0')[0].decode('ascii')
        virtual=u('<I',at+12);raw=u('<I',at+20);length=u('<I',at+16)
        require(raw+length<=len(data),'Bounded section bytes')
        sections.append(dict(name=name,rva=virtual,raw=raw,size=length))
    def offset(rva,length):
        matches=[s['raw']+rva-s['rva'] for s in sections if s['rva']<=rva and rva+length<=s['rva']+s['size']]
        require(len(matches)==1,'One file-backed relocation range');return matches[0]
    base=u('<Q',optional+24);extent=u('<I',optional+56)
    require(base%65536==0 and 0<extent<0x1000000,'Disjoint fixed slots fit complete images')
    reloc_rva=u('<I',optional+152);reloc_size=u('<I',optional+156);targets=[]
    require(bool(reloc_rva)==bool(reloc_size),'Complete relocation directory')
    if reloc_size:
        start=offset(reloc_rva,reloc_size);cursor=start;end=start+reloc_size
        while cursor<end:
            require(cursor+8<=end,'Complete relocation block')
            page=u('<I',cursor);block=u('<I',cursor+4)
            require(block>=8 and block%2==0 and cursor+block<=end,'Bounded relocation block')
            for at in range(cursor+8,cursor+block,2):
                value=u('<H',at);kind=value>>12
                require(kind in [0,10],'Only ABSOLUTE and AMD64 DIR64 relocations')
                if kind:
                    target=offset(page+(value&4095),8)
                    require(base<=u('<Q',target)<base+extent,'Internal absolute image pointer')
                    targets.append(target)
            cursor+=block
    require(len(targets)==len(set(targets)) and all(a+8<=b for a,b in zip(sorted(targets),sorted(targets)[1:])),'Nonoverlapping absolute relocation targets')
    return dict(pe=pe,optional=optional,base=base,extent=extent,flags=u('<H',pe+22),dll_flags=u('<H',optional+70),targets=targets,sections=sections)

def fixed(data,base):
    require(base in BASES,'One of five prespecified measurement slots')
    info=image(data);require(not info['flags']&1,'Original relocatable generated library')
    result=bytearray(data);delta=base-info['base'];optional=info['optional']
    for target in info['targets']:
        value=struct.unpack_from('<Q',data,target)[0];struct.pack_into('<Q',result,target,value+delta)
    struct.pack_into('<Q',result,optional+24,base)
    struct.pack_into('<H',result,info['pe']+22,info['flags']|1)
    struct.pack_into('<H',result,optional+70,info['dll_flags']&~0x60)
    struct.pack_into('<I',result,optional+64,0)
    struct.pack_into('<Q',result,optional+152,0)
    # Keep section offsets, RVAs and all original relocation bytes. Only the
    # declared DIR64 pointers and fixed-loading header fields may change.
    return bytes(result)

def receipt(original,variant,base):
    require(variant==fixed(original,base),'Exact original-derived fixed image bytes')
    old=image(original);new=image(variant)
    require(new['base']==base and new['flags']&1 and not new['dll_flags']&0x60 and not new['targets'],'Actual fixed-loading PE contract')
    require(old['sections']==new['sections'],'All section offsets, lengths and RVAs retained')
    sha=lambda b:hashlib.sha256(b).hexdigest()
    return dict(base=base,original_sha256=sha(original),fixed_sha256=sha(variant),dir64_targets=len(old['targets']),image_size=new['extent'])
