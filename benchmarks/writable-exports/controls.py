"""Negative controls: native <protocol> <new-directory>; records <batch> <new-directory>.

Never edits the supplied frozen protocol/batch. Native checks intentionally supply
wrong complete expected arrays. Record controls refresh hashes before rejection.
"""
import argparse,copy,gzip,json,shutil,struct,subprocess,sys
from pathlib import Path
import timing


def native(protocol,output):
    timing.verify_protocol(protocol);output.mkdir(parents=True,exist_ok=False);reports=[]
    mutations=[]
    for kind in [0,1]:
        for position in ['first','middle','last']:mutations.append((kind,position))
        mutations.extend([(kind,'length'),(18+kind*2,'error')])
    for index,(case,change) in enumerate(mutations):
        rows=copy.deepcopy(timing.cases());c=rows[case];folder=output/f'{index}-{case}-{change}';shutil.copytree(protocol/'inputs',folder)
        if change=='error':c['error']+=1
        else:
            data=bytearray.fromhex(c['output'])
            if change=='length':data+=b'\0'*(2 if c['kind']==0 else 1)
            else:data[{'first':0,'middle':len(data)//2,'last':len(data)-1}[change]]^=1
            c['output']=data.hex()
        raw=struct.pack('<ii',0x00890001,50)
        for row in rows:
            source=bytes.fromhex(row['source']);converted=bytes.fromhex(row['output'])
            raw+=struct.pack('<iiiiii',row['kind'],row['error'],len(source)//(1 if row['kind']==0 else 2),len(converted)//(2 if row['kind']==0 else 1),row['capacity'],row['calls'])+source+converted
        (folder/'inputs.bin').write_bytes(raw)
        args=[folder/'host.exe',*[folder/(s+'.dll') for s in timing.SIDES],folder/'inputs.bin',0,'check',folder/'check.bin']
        process=subprocess.run(list(map(str,args)),stdout=subprocess.PIPE,stderr=subprocess.STDOUT);(folder/'run.log').write_bytes(process.stdout)
        timing.require(process.returncode==101 and b'Complete external buffer comparison failed:' in process.stdout,'Actual complete native rejection')
        timing.save(folder/'run.json',dict(command=list(map(str,args)),exit_code=process.returncode,case=case,change=change))
        reports.append(dict(case=case,name=c['name'],change=change,exit_code=process.returncode))
    timing.save(output/'report.json',reports);return reports


def records(batch,output):
    timing.check_inventory(batch);output.mkdir(parents=True,exist_ok=False);target=output/'copy';shutil.copytree(batch,target)
    stream=gzip.decompress((target/'0.bin.gz').read_bytes());at=12+struct.unpack_from('<I',stream,8)[0]
    changes=[('case',at,49,'Exact sample order'),('sample',at+4,17,'Exact sample order'),('side',at+8,3,'Exact sample order'),
        ('calls',at+12,1,'Exact sample order'),('cpu',at+48,3,'Pinned sample clocks'),
        ('runs',at+timing.ROW.size,0,'RLE run count'),('result',at+timing.ROW.size+4,17,'Every scalar tuple'),
        ('written',at+timing.ROW.size+8,17,'Every scalar tuple'),('error',at+timing.ROW.size+12,17,'Every scalar tuple'),
        ('comparison',at+timing.ROW.size+16,8,'Every scalar tuple'),('run-length',at+timing.ROW.size+20,1,'Every scalar tuple'),
        ('trailing',None,None,'Complete actual result inventory'),('input',None,None,'All independent complete inputs'),
        ('environment',None,None,'Stable recorded environment power')]
    reports=[];baseline={p.relative_to(target):p.read_bytes() for p in target.rglob('*') if p.is_file()}
    for name,position,value,reason in changes:
        for relative,data in baseline.items():(target/relative).write_bytes(data)
        if name=='input':
            path=target/'protocol/inputs/inputs.bin';data=bytearray(path.read_bytes());data[-1]^=1;path.write_bytes(data)
            (target/'protocol/manifest.json').write_text(json.dumps(timing.inventory(target/'protocol')),encoding='utf-8')
        elif name=='environment':
            path=target/'environment-after.log';data=timing.read(path);data['power']=['changed'];path.write_text(json.dumps(data),encoding='utf-8')
        else:
            bad=bytearray(stream)
            if name=='trailing':bad+=b'x'
            else:struct.pack_into('<i',bad,position,value)
            (target/'0.bin.gz').write_bytes(gzip.compress(bad))
        (target/'manifest.json').write_text(json.dumps(timing.inventory(target)),encoding='utf-8')
        for optimized in [False,True]:
            args=[sys.executable,'-B',*(['-O'] if optimized else []),'-X','utf8',Path(timing.__file__),'verify',target]
            process=subprocess.run(list(map(str,args)),stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
            (output/(name+('-optimized' if optimized else '')+'.log')).write_bytes(process.stdout)
            timing.require(process.returncode!=0 and reason.encode() in process.stdout,'Explicit refingerprinted semantic rejection '+name)
            reports.append(dict(name=name,optimized=optimized,exit_code=process.returncode,reason=reason))
    for relative,data in baseline.items():(target/relative).write_bytes(data)
    timing.check_inventory(target);timing.save(output/'report.json',reports);return reports


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['native','records']);parser.add_argument('input',type=Path);parser.add_argument('output',type=Path);args=parser.parse_args()
    print(json.dumps((native if args.action=='native' else records)(args.input.resolve(),args.output.resolve()),indent=2))
