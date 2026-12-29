from pathlib import Path
import hashlib,json,re,struct,sys

def require(ok,message):
    if not ok:raise ValueError(message)
def image(path):
    data=path.read_bytes();pe=struct.unpack_from('<I',data,60)[0];optional=pe+24
    require(data[:2]==b'MZ' and data[pe:pe+4]==b'PE\0\0' and struct.unpack_from('<H',data,optional)[0]==0x20b,'Actual PE32+ image')
    table=optional+struct.unpack_from('<H',data,pe+20)[0]
    sections=[struct.unpack_from('<IIII',data,table+i*40+8) for i in range(struct.unpack_from('<H',data,pe+6)[0])]
    def offset(rva,size=1):
        rows=[raw+rva-start for virtual,start,length,raw in sections if start<=rva and rva+size<=start+length]
        require(len(rows)==1,'One file-backed RVA');return rows[0]
    def u(fmt,rva):return struct.unpack_from(fmt,data,offset(rva,struct.calcsize(fmt)))[0]
    def string(rva):
        raw=offset(rva);end=data.index(0,raw,raw+1024);return data[raw:end].decode('ascii')
    export=struct.unpack_from('<I',data,optional+112)[0]
    count=u('<I',export+24);functions=u('<I',export+28);names=u('<I',export+32);ordinals=u('<I',export+36)
    exports={string(u('<I',names+4*i)):u('<I',functions+4*u('<H',ordinals+2*i)) for i in range(count)}
    pdata,size=struct.unpack_from('<II',data,optional+112+3*8)
    ranges=[struct.unpack_from('<III',data,offset(pdata+i,12)) for i in range(0,size,12)]
    return data,offset,exports,ranges,struct.unpack_from('<Q',data,optional+24)[0]

def report(folder,side):
    path=folder/'release'/(side+'.dll');data,offset,exports,ranges,base=image(path)
    instructions=[]
    for line in (folder/('release-'+side+'-disasm.txt')).read_text().splitlines():
        m=re.fullmatch(r'  ([0-9A-F]{16}): ((?:[0-9A-F]{2} )+)\s+(\S.*)',line)
        if m:
            address,encoded,instruction=m.groups();rva=int(address,16)-base
            instructions.append(dict(rva=rva,code=bytes.fromhex(encoded),instruction=' '.join(instruction.split())))
        elif re.fullmatch(r' {20}((?:[0-9A-F]{2} ?)+)',line):
            require(bool(instructions),'Continuation follows actual instruction');instructions[-1]['code']+=bytes.fromhex(line.strip())
    rows={}
    for name in ['scalar','scalar_grow','owned','owned_grow']:
        rva=exports[name];matches=[(a,b) for a,b,_ in ranges if a==rva];require(len(matches)==1,'Complete exported .pdata range')
        a,b=matches[0];code=data[offset(a,b-a):offset(a,b-a)+b-a];actual=[i for i in instructions if a<=i['rva']<b]
        cursor=a
        for i in actual:
            require(i['rva']==cursor and data[offset(cursor,len(i['code'])):offset(cursor,len(i['code']))+len(i['code'])]==i['code'],'Every contiguous instruction byte matches DLL')
            cursor+=len(i['code'])
        require(cursor==b,'Complete actual exported function including cold tail')
        rows[name]=dict(rva=a,end=b,bytes=b-a,sha256=hashlib.sha256(code).hexdigest(),calls=[dict(rva=i['rva'],instruction=i['instruction']) for i in actual if i['instruction'].startswith('call ')])
    return dict(dll_sha256=hashlib.sha256(data).hexdigest(),exports=rows)

if __name__=='__main__':
    folder=Path(sys.argv[1]).resolve();out=Path(sys.argv[2]).resolve()
    result=dict(passed=True,sides={s:report(folder,s) for s in ['sharpest','rust']},scope='Exact four exported normal O2 .pdata ranges and contiguous instructions checked against actual linked DLL bytes. Calls retained; no whole-runtime closure, throughput or RSS inference.')
    with out.open('x',encoding='utf-8') as f:json.dump(result,f,ensure_ascii=False,indent=2)
    print(json.dumps({s:{n:r['bytes'] for n,r in d['exports'].items()} for s,d in result['sides'].items()},indent=2))
