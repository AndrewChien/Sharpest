"""Fixed UTF-16 CSV tasks. The pinned original CsvRow supplies expected fields."""
def units(text):
    raw=text.encode('utf-16-le','surrogatepass')
    return [int.from_bytes(raw[i:i+2],'little') for i in range(0,len(raw),2)]

def document(kind,count):
    lines=[]
    for i in range(count):
        if kind=='ascii':line=f'{i};alpha;{i*17};omega'
        elif kind=='chinese':line=f'{i};中文字段;汉字数据;结束'
        elif kind=='escaped':line=f'"a""b{i}";"quoted;{i}";"";"尾""部"'
        elif kind=='multiline':line=f'{i};"line1\r\nline2{i}";末尾;"a""b"'
        elif kind=='wide':line=';'.join(f'"v{j};{i}"' if j%9==0 else f'v{j}_{i}' for j in range(64))
        elif kind=='code-units':line=f'{i};\0\ud800x\udfff;😀;tail'
        else:raise ValueError(kind)
        lines.append(line)
    return '\r\n'.join(lines)+'\r\n'

def datasets(memory=False):
    rows=[]
    def add(name,text,group):
        rows.append(dict(Name=name,Input=units(text),Delimiter=59,Quote=34,Escape=34,Skip=False,Comment=-1,Capacity=4,Group=group))
    if memory:
        add('escaped-retained-65536',document('escaped',65536),'memory')
        return rows
    for kind in ['ascii','chinese','escaped','multiline','wide','code-units']:
        for count in ([2,64] if kind=='wide' else [8,512]):
            add(f'{kind}-{count}',document(kind,count),'main')
    add('empty','','empty');rows[-1]['Capacity']=0
    add('malformed-prefix','one;"bad"x\r\nok;2\r\n','error')
    return rows

def fields(row):
    at=5;result=[]
    for _ in range(row[4]+2):
        size=row[at];at+=1
        result.append(row[at:at+size]);at+=size
    if at!=len(row) or result[-2:]!=[[],[]]:raise ValueError('Original field encoding differs')
    return result[:-2]

def signed(value):return (value+2**31)%2**32-2**31
def mix(value,item):return signed((value*16777619)^item)
def expected(rows):
    records=values=-2128831035
    for row in rows:
        for v in row[:5]:records=mix(records,v)
        for field in fields(row):
            values=mix(values,len(field))
            for c in field:values=mix(values,c)
    return mix(records,values)

def configured(case,mode):
    parsed=[f for row in case['Rows'] for f in fields(row)]
    # Only escaped output requires scratch, but use an exact maximum field hint
    # consistently on both sides. Retention capacity is a separate caller hint.
    scratch=max(map(len,parsed),default=0)
    return [mode,case['Delimiter'],case['Quote'],case['Escape'],int(case['Skip']),case['Comment'],case['Capacity'],scratch,len(parsed)]

if __name__=='__main__':
    import json,sys
    from pathlib import Path
    Path(sys.argv[1]).write_text(json.dumps(datasets()+datasets(memory=True),ensure_ascii=False)+'\n',encoding='utf-8')
