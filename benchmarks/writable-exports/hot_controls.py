"""Negative controls: native <protocol>, records <batch>, build <study>; then <new-directory>.

Never edits the supplied frozen protocol/batch. Native checks intentionally supply
wrong complete expected arrays. Record controls refresh hashes before rejection.
"""
import argparse,copy,gzip,json,shutil,struct,subprocess,sys
from pathlib import Path
import hot_timing as timing
import study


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
        raw=struct.pack('<ii',timing.INPUT_MAGIC,50)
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
    changes=[('case',at,49,'Exact sample order'),('sample',at+4,17,'Exact sample order'),('side',at+8,4,'Exact sample order'),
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

def roles(protocol,output):
    timing.verify_protocol(protocol);output.mkdir(parents=True,exist_ok=False)
    source=output/'wrong.rs';source.write_text('''
        #[unsafe(no_mangle)]
        pub unsafe extern "C" fn decode(_: *const u8,_:i32,_:*mut u8,_:i32,w:*mut i32,e:*mut i32)->i32{
            unsafe{*w=83;*e=84;}77
        }
        #[unsafe(no_mangle)]
        pub unsafe extern "C" fn encode(s:*const u8,n:i32,d:*mut u8,m:i32,w:*mut i32,e:*mut i32)->i32{
            unsafe{decode(s,n,d,m,w,e)}
        }
        ''',encoding='utf-8')
    timing.command(output,['rustc',source,'--edition=2024','--crate-type=cdylib','-C','opt-level=2','-C','panic=abort','-o',output/'wrong.dll'],'wrong-build')
    reports=[]
    for index,side in enumerate(timing.SIDES):
        folder=output/side;shutil.copytree(protocol/'inputs',folder);shutil.copy2(output/'wrong.dll',folder/(side+'.dll'))
        args=[folder/'host.exe',*[folder/(s+'.dll') for s in timing.SIDES],folder/'inputs.bin',0,'check',folder/'check.bin']
        process=subprocess.run(list(map(str,args)),stdout=subprocess.PIPE,stderr=subprocess.STDOUT);(folder/'run.log').write_bytes(process.stdout)
        timing.require(process.returncode==101 and f'side={index}'.encode() in process.stdout,'Actual wrong-role native rejection '+side)
        row=dict(side=side,exit_code=process.returncode,command=list(map(str,args)));timing.save(folder/'run.json',row);reports.append(row)
    timing.save(output/'report.json',reports);return reports

def protocol_damage(protocol,output):
    timing.verify_protocol(protocol);output.mkdir(parents=True,exist_ok=False);target=output/'copy';shutil.copytree(protocol,target)
    originals={p.relative_to(target):p.read_bytes() for p in target.rglob('*') if p.is_file()};reports=[]
    for name in ['candidate-role','baseline-role','variant','shared-source','ring-scope']:
        for path,data in originals.items():(target/path).write_bytes(data)
        if name=='candidate-role':shutil.copy2(target/'inputs/a.dll',target/'inputs/candidate.dll')
        elif name=='baseline-role':shutil.copy2(target/'inputs/candidate.dll',target/'inputs/b.dll')
        elif name=='variant':
            path=target/'candidate-prepared/versions.json';data=timing.read(path);data['variant']='baseline';path.write_text(json.dumps(data),encoding='utf-8')
        elif name=='shared-source':
            with (target/'candidate-prepared/source/Utf8.sp').open('ab') as stream:stream.write(b'\n//changed')
        else:
            path=target/'plan.json';data=timing.read(path);data['policy']['ring_slots']=1;path.write_text(json.dumps(data),encoding='utf-8')
        (target/'manifest.json').write_text(json.dumps(timing.inventory(target)),encoding='utf-8')
        try:timing.verify_protocol(target)
        except ValueError as error:reports.append(dict(name=name,rejected=True,reason=str(error)))
        else:raise ValueError('Protocol damage accepted '+name)
    for path,data in originals.items():(target/path).write_bytes(data)
    timing.check_inventory(target);timing.save(output/'report.json',reports);return reports


def check_records(protocol,output):
    timing.verify_protocol(protocol);output.mkdir(parents=True,exist_ok=False);target=output/'copy';shutil.copytree(protocol,target)
    path=target/'check-0.bin';original=path.read_bytes();at=12+struct.unpack_from('<I',original,8)[0]
    changes=[('case',at,49,'Exact sample order'),('sample',at+4,17,'Exact sample order'),('side',at+8,4,'Exact sample order'),
        ('calls',at+12,1,'Exact sample order'),('cpu',at+48,3,'Pinned sample clocks'),
        ('runs',at+timing.ROW.size,0,'RLE run count'),('result',at+timing.ROW.size+4,17,'Every scalar tuple'),
        ('written',at+timing.ROW.size+8,17,'Every scalar tuple'),('error',at+timing.ROW.size+12,17,'Every scalar tuple'),
        ('comparison',at+timing.ROW.size+16,8,'Every scalar tuple'),('run-length',at+timing.ROW.size+20,1,'Every scalar tuple'),
        ('trailing',None,None,'Complete actual result inventory'),('legacy-magic',None,None,'Native binary magic'),
        ('mirrored-role-swap',None,None,'Exact sample order'),('schedule-plan',None,None,'Fixed complete balanced schedule')]
    plan=target/'plan.json';plan_bytes=plan.read_bytes();manifest=(target/'manifest.json').read_bytes();reports=[]
    for name,position,value,reason in changes:
        path.write_bytes(original);plan.write_bytes(plan_bytes);bad=bytearray(original)
        if name=='schedule-plan':
            value=timing.read(plan);value['schedule'][6]['case_positions'][49][3][3]=2
            plan.write_text(json.dumps(value),encoding='utf-8');payload=plan.read_bytes();suffix='.json'
        else:
            if name=='trailing':bad+=b'x'
            elif name=='legacy-magic':bad[:8]=b'UTFHR210'
            elif name=='mirrored-role-swap':
                size=timing.ROW.size+4+timing.RUN.size;roles=[struct.unpack_from('<i',bad,at+i*size+8)[0] for i in range(8)]
                for i in range(8):
                    side=roles[i];side=roles[1] if side==roles[0] else roles[0] if side==roles[1] else side
                    struct.pack_into('<i',bad,at+i*size+8,side)
            else:struct.pack_into('<i',bad,position,value)
            path.write_bytes(bad);payload=bytes(bad);suffix='.bin'
        (output/(name+suffix)).write_bytes(payload)
        (target/'manifest.json').write_text(json.dumps(timing.inventory(target)),encoding='utf-8')
        for optimized in [False,True]:
            args=[sys.executable,'-B',*(['-O'] if optimized else []),'-X','utf8',Path(timing.__file__),'verify-protocol',target]
            process=subprocess.run(list(map(str,args)),stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
            (output/(name+('-optimized' if optimized else '')+'.log')).write_bytes(process.stdout)
            timing.require(process.returncode!=0 and reason.encode() in process.stdout,'Explicit check-record semantic rejection '+name)
            reports.append(dict(name=name,optimized=optimized,exit_code=process.returncode,reason=reason,command=list(map(str,args))))
    path.write_bytes(original);plan.write_bytes(plan_bytes);(target/'manifest.json').write_bytes(manifest);timing.check_inventory(target)
    timing.save(output/'report.json',reports);return reports


def build(prepared,output):
    timing.check_inventory(prepared);output.mkdir(parents=True,exist_ok=False);target=output/'copy';shutil.copytree(prepared,target)
    original=timing.read(target/'build-contract.json');cgu=original['rust_cgu'][1];prefix=cgu['preoptimization'].removesuffix('.no-opt.bc')
    baseline={p.relative_to(target):p.read_bytes() for p in target.rglob('*') if p.is_file()};reports=[]
    mutations=[('pre-magic','Actual LLVM bitcode'),('pre-missing','Single same-build Rust preoptimization'),
        ('pre-payload','Same-build contract comparison'),('post-payload','Same-build contract comparison'),
        ('features','Exact Rust compilation-unit backend features'),('save-temps','Actual Rust target'),
        ('sharpest-target','Actual Sharpest target'),('cgu-object','Same CGU optimized output')]
    for name,reason in mutations:
        for relative,data in baseline.items():(target/relative).write_bytes(data)
        if name in ['pre-magic','pre-missing','pre-payload','post-payload','cgu-object']:
            path=target/(cgu['optimized'] if name=='post-payload' else prefix+'.o' if name=='cgu-object' else cgu['preoptimization'])
            if name=='pre-missing':path.unlink()
            else:
                data=bytearray(path.read_bytes());data[0 if name=='pre-magic' else len(data)//2]^=1;path.write_bytes(data)
        elif name=='features':
            path=target/'rust_o2.ll';path.write_text(path.read_text(encoding='utf-8').replace('+sse3','+avx'),encoding='utf-8')
        else:
            path=target/('sharpest-o2.log.command.json' if name=='sharpest-target' else 'rust_o2.log.command.json');data=timing.read(path)
            if name=='sharpest-target':data['overrides']['SHARPEST_TARGET_FEATURES']='+avx'
            else:data['command'][data['command'].index('save-temps')]='embed-bitcode=no'
            path.write_text(json.dumps(data),encoding='utf-8')
        # Refresh the outer hashes; failures must come from the build contract.
        (target/'manifest.json').write_text(json.dumps(timing.inventory(target)),encoding='utf-8');timing.check_inventory(target)
        try:timing.require(study.verify_build(target)==original,'Same-build contract comparison')
        except ValueError as error:
            timing.require(reason in str(error),'Expected semantic build rejection '+name)
            reports.append(dict(name=name,rejected=True,reason=str(error)))
        else:raise ValueError('Build damage accepted '+name)
    for relative,data in baseline.items():(target/relative).write_bytes(data)
    timing.check_inventory(target);timing.save(output/'report.json',reports);return reports


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['native','records','check-records','build','roles','protocol']);parser.add_argument('input',type=Path);parser.add_argument('output',type=Path);args=parser.parse_args()
    print(json.dumps({'native':native,'records':records,'check-records':check_records,'build':build,'roles':roles,'protocol':protocol_damage}[args.action](args.input.resolve(),args.output.resolve()),indent=2))
