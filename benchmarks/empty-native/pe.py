"""Bounded PE32+ deployment inventory; no disassembly or code-size inference."""
import struct


def require(ok,message):
    if not ok:raise ValueError(message)


def image(data):
    def unpack(fmt,at):
        require(0<=at<=len(data)-struct.calcsize(fmt),'Bounded PE field')
        return struct.unpack_from(fmt,data,at)[0]
    require(data[:2]==b'MZ','DOS signature');pe=unpack('<I',60)
    require(data[pe:pe+4]==b'PE\0\0' and unpack('<H',pe+4)==0x8664,'AMD64 image')
    count=unpack('<H',pe+6);optional=pe+24;size=unpack('<H',pe+20)
    require(1<=count<=96 and size>=240 and unpack('<H',optional)==0x20b,'PE32+ optional header')
    require(unpack('<I',optional+108)>=16,'Complete directories')
    headers=unpack('<I',optional+60);table=optional+size
    require(table+count*40<=headers<=len(data),'Complete headers')
    sections=[];ranges=[]
    for i in range(count):
        at=table+i*40;name=data[at:at+8].split(b'\0')[0].decode('ascii')
        virtual=unpack('<I',at+8);rva=unpack('<I',at+12);raw=unpack('<I',at+16);offset=unpack('<I',at+20)
        flags=unpack('<I',at+36)
        require(bool(name) and offset+raw<=len(data) and (raw==0 or offset>=headers),'File-backed section')
        sections.append(dict(name=name,rva=rva,virtual_bytes=virtual,raw_bytes=raw,raw_offset=offset,
            executable=bool(flags&0x20000000),readable=bool(flags&0x40000000),writable=bool(flags&0x80000000)))
        if raw:ranges.append((offset,offset+raw))
    ordered=sorted(ranges);require(all(a[1]<=b[0] for a,b in zip(ordered,ordered[1:])),'Disjoint sections')
    def offset(rva,length):
        require(rva>=0 and length>0,'Positive RVA span')
        if rva+length<=headers:return rva
        matches=[s['raw_offset']+rva-s['rva'] for s in sections if s['rva']<=rva and rva+length<=s['rva']+s['raw_bytes']]
        require(len(matches)==1,'One file-backed RVA span');return matches[0]
    def string(rva):
        out=bytearray()
        for i in range(4096):
            value=data[offset(rva+i,1)]
            if value==0:return out.decode('ascii')
            out.append(value)
        raise ValueError('Unterminated PE string')
    directories=[dict(index=i,rva=unpack('<I',optional+112+i*8),bytes=unpack('<I',optional+116+i*8)) for i in range(16)]
    for d in directories:
        require(bool(d['rva'])==bool(d['bytes']),'Complete PE directory')
        if d['bytes']:
            if d['index']==4:require(d['rva']+d['bytes']<=len(data),'Certificate file span')
            else:offset(d['rva'],d['bytes'])
    imports=[];d=directories[1]
    if d['bytes']:
        require(d['bytes']>=20,'Import descriptor size');ended=False
        for i in range(d['bytes']//20):
            at=offset(d['rva']+i*20,20);fields=struct.unpack_from('<IIIII',data,at)
            if fields==(0,0,0,0,0):ended=True;break
            names=fields[0] or fields[4];symbols=[]
            for j in range(len(data)//8):
                value=unpack('<Q',offset(names+j*8,8))
                if value==0:break
                if value>>63:symbols.append(dict(ordinal=value&65535))
                else:
                    offset(value,2);symbols.append(dict(name=string(value+2)))
            else:raise ValueError('Unterminated import thunk')
            imports.append(dict(library=string(fields[3]),symbols=symbols))
        require(ended,'Terminated import descriptors')
    # Keep delay imports explicit rather than silently presenting a partial graph.
    delay=directories[13];delay_imports=[]
    if delay['bytes']:
        require(delay['bytes']>=32,'Delay descriptor size');ended=False
        for i in range(delay['bytes']//32):
            fields=struct.unpack_from('<8I',data,offset(delay['rva']+i*32,32))
            if fields==(0,)*8:ended=True;break
            require(fields[0]==1,'RVA delay import descriptor')
            delay_imports.append(string(fields[1]))
        require(ended,'Terminated delay descriptors')
    raw=sum(s['raw_bytes'] for s in sections);require(headers+raw<=len(data),'Section accounting')
    return dict(file_bytes=len(data),headers_bytes=headers,section_raw_bytes=raw,
        other_file_bytes=len(data)-headers-raw,image_bytes=unpack('<I',optional+56),
        executable_raw_bytes=sum(s['raw_bytes'] for s in sections if s['executable']),
        readonly_data_raw_bytes=sum(s['raw_bytes'] for s in sections if not s['executable'] and not s['writable']),
        writable_data_raw_bytes=sum(s['raw_bytes'] for s in sections if not s['executable'] and s['writable']),
        entry_rva=unpack('<I',optional+16),sections=sections,directories=directories,imports=imports,delay_imports=delay_imports)
