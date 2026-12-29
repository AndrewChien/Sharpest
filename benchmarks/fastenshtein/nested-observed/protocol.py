"""Independent qualification and one candidate for nested late loop cleanup."""
from pathlib import Path
import argparse,datetime,hashlib,importlib.util,json,os,shutil,subprocess
ROOT=Path(__file__).resolve().parents[3]
spec=importlib.util.spec_from_file_location('nested_cleanup_carrier',ROOT/'benchmarks/fastenshtein/nested-observed/study.py')
P=importlib.util.module_from_spec(spec);spec.loader.exec_module(P)
P.SOURCES=P.SOURCES+['benchmarks/fastenshtein/nested-observed/protocol.py']
require,sha,read,save=P.require,P.sha,P.read,P.save

def production_sources():
    names=subprocess.check_output(['git','ls-files','--cached','--others','--exclude-standard','-z','--','src'],cwd=ROOT).decode().split('\0')
    return {n:sha(ROOT/n) for n in sorted(set(names)) if n}

def digest(value):return hashlib.sha256(json.dumps(value,sort_keys=True,separators=(',',':')).encode()).hexdigest()

def policy():
    return dict(revision=248,carrier=P.policy(),
        candidate='Only direct nullable-drop callers with an invariant branch, both arms returning to its CFG cycle, and exactly one arm containing an inner cycle are newly selected. Use LLVM unswitch, LICM, scalar cleanup, second LICM and simplifycfg there. Existing pure-cycle selection and append pipeline unchanged. LLVM proves legality; no new alias assumptions or benchmark-specific names.',
        adoption='Independent full46 five-fixed-loading-epoch qualification before implementation. Candidate requires qualification, actual prespecified five module bases, complete unloads, all embedded controls, every current/reference/Rust protection, single26 after/current upper<0.95, full language/native/resource gates and exact CSV/list-fill COFF preservation. Failed candidate is reverted, functional tests retained; no resampling or changed gates.',
        scope='All46 tasks and all four aggregates remain. Reference is pre240 full cleanup; current is exact247 full-gate aa804f. Both compared in the same five-role process. No cross-batch subtraction, broad memory/GC/build-time acceptance or mandatory rollback to reference code shape.')

def state(kind,inner):
    ready=kind!='smoke' and inner['kind']=='formal' and inner['qualified']
    failures=list(inner['protection_failures'])
    if kind=='candidate' and inner['families']['after/before']['aggregates']['single26']['Upper']>=.95:
        failures.append(dict(comparison='after/before',case='single26-required-improvement',limit=.95,upper=inner['families']['after/before']['aggregates']['single26']['Upper']))
    return dict(eligible=kind=='qualification' and ready,timing_passed=kind=='candidate' and ready and not failures,
        acceptance_failures=failures if kind=='candidate' else [],baseline_protection_failures=failures if kind=='qualification' else [])

def freeze(folder,kind,extra):
    P.freeze(folder);plan=dict(kind=kind,policy=policy(),sources=P.sources(),**extra);save(folder/'plan.json',plan);return plan

def finish(folder):save(folder/'manifest.json',P.inventory(folder))

def qualify(prepared,folder,smoke=False):
    production=production_sources()
    require(not subprocess.check_output(['git','status','--porcelain','--untracked-files=all','--','src','benchmarks/fastenshtein/nested-observed','benchmarks/fastenshtein/execution-observer'],cwd=ROOT),'Committed protocol and no production edits before independent qualification')
    identity=read(prepared/'probe/identity.json')['cli'];require(identity['before']==identity['after'],'Qualification after must use exact current CLI closure')
    freeze(folder,'smoke' if smoke else 'qualification',dict(production_sources=production,revision=subprocess.check_output(['git','rev-parse','HEAD'],cwd=ROOT,text=True).strip()))
    P.measure(prepared,folder/'timing',smoke)
    require(production_sources()==production,'Unchanged production throughout qualification');finish(folder)

def candidate_inputs(qualification,prepared,previous):
    P.verify_prepared(prepared);receipt=read(prepared/'rebuild.json');old=qualification/'timing/prepared'
    require(receipt['qualification_report_sha256']==digest(previous),'Candidate belongs to this independent qualification')
    a,b=[read(path/'probe/identity.json') for path in [old,prepared]]
    require(b['baseline_cli']==a['cli'] and a['sources']==b['sources'],'Exact qualified module and baseline closures')
    require(b['cli']['after']==receipt['compiler'] and b['cli']['after']['compiler']!=a['cli']['after']['compiler'],'Actual changed compiler')
    for profile in ['dev','release']:
        for side in ['before','reference','rust']:
            for suffix in ['.dll','.obj']:
                name=f'probe/{profile}/{side}{suffix}';require(sha(prepared/name)==sha(old/name),'Qualified actual input '+name)
    for slot in range(5):
        for side in ['before','duplicate','reference','rust']:
            name=f'fixed/{slot}/{side}.dll';require(sha(prepared/name)==sha(old/name),'Exact qualified fixed baseline '+name)
    for name in ['host.exe','probe/inputs.bin','probe/cases.json']:require(sha(prepared/name)==sha(old/name),'Qualified carrier input '+name)
    require(sha(prepared/'probe/release/after.obj')!=sha(old/'probe/release/after.obj'),'Actual changed candidate COFF')

def verify(folder):
    require(P.inventory(folder)==read(folder/'manifest.json'),'Exact outer inventory');plan=read(folder/'plan.json');kind=plan['kind']
    require(kind in ['smoke','qualification','candidate'] and plan['policy']==policy() and plan['sources']==P.sources(),'Exact phase/policy/sources')
    require(all(sha(folder/'source'/n)==v for n,v in plan['sources'].items()),'Exact frozen outer sources')
    inner=P.verify(folder/'timing');require(inner['kind']==('smoke' if kind=='smoke' else 'formal'),'Matching carrier mode')
    if kind in ['smoke','qualification']:
        identity=read(folder/'timing/prepared/probe/identity.json')['cli'];require(identity['before']==identity['after'],'Exact qualification current compiler')
    else:
        previous=verify(folder/'qualification');require(previous['eligible'] and digest(previous)==plan['qualification_report_sha256'],'Exact eligible independent qualification')
        candidate_inputs(folder/'qualification',folder/'timing/prepared',previous)
        old,new=[read(folder/path/'plan.json') for path in ['qualification/timing','timing']]
        for name in ['before.dll','duplicate.dll','reference.dll','rust.dll','host.exe','inputs.bin']:require(old['input_sha256'][name]==new['input_sha256'][name],'Same qualified timed input '+name)
        require(read(folder/'qualification/timing/launches.json')['launches'][-1]['completed_utc']<read(folder/'timing/launches.json')['launches'][0]['started_utc'],'Qualification before candidate timing')
    return dict(kind=kind,policy=policy(),carrier=inner,**state(kind,inner))

def replace(path,value):path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')

def rebuild(qualification,cli,folder):
    previous=verify(qualification);require(previous['eligible'],'Passing independent qualification before rebuild output')
    require(not folder.exists(),'Refuse second candidate preparation');shutil.copytree(qualification/'timing/prepared',folder)
    probe=folder/'probe';identity=read(probe/'identity.json');new=P.NATIVE.cli_identity(cli)
    require(new['compiler']!=identity['cli']['after']['compiler'],'Changed candidate compiler')
    identity['baseline_cli']=dict(identity['cli']);identity['cli']['after']=new
    env=os.environ.copy();env.update(SHARPEST_TARGET_CPU='x86-64',SHARPEST_TARGET_FEATURES='-sse3,-ssse3,-sse4.1,-sse4.2,-avx,-avx2,-bmi,-bmi2');env.pop('SHARPEST_LLVM_PASSES',None)
    for profile in ['dev','release']:
        require(P.NATIVE.cli_identity(cli)==new,'Stable candidate closure')
        P.NATIVE.command(probe,['dotnet',cli,'build-library',probe/'source/module.sp','--export','distance=Fastenshtein.Levenshtein.Distance','--profile',profile,'-o',probe/profile/'after.dll'],profile+'-candidate.log',env)
        require(P.NATIVE.cli_identity(cli)==new,'Stable candidate closure after build')
    replace(probe/'identity.json',identity);replace(probe/'manifest.json',P.NATIVE.inventory(probe))
    for name in ['fixed','fixed-values','fixed-checks','layout']:
        require((folder/name).resolve().parent==folder.resolve(),'Derived candidate cleanup stays in new preparation');shutil.rmtree(folder/name)
    (folder/'fixed-images.json').unlink();P.prepare_fixed(folder)
    save(folder/'rebuild.json',dict(qualification_report_sha256=digest(previous),compiler=new,production_sources=production_sources(),started_utc=datetime.datetime.now(datetime.timezone.utc).isoformat()))
    replace(folder/'manifest.json',P.inventory(folder));P.verify_prepared(folder)

def candidate(qualification,prepared,folder):
    previous=verify(qualification);require(previous['eligible'],'Passing qualification before candidate output');candidate_inputs(qualification,prepared,previous)
    freeze(folder,'candidate',dict(qualification_report_sha256=digest(previous)));shutil.copytree(qualification,folder/'qualification')
    P.measure(prepared,folder/'timing');finish(folder)

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','verify-prepared','smoke','qualify','rebuild','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==5,'prepare <current-cli> <reference-cli> <current-cli> <known-controls> <new-prepared>');P.prepare(*paths)
    elif args.action in ['smoke','qualify']:require(len(paths)==2,'smoke/qualify <prepared> <new-output>');qualify(*paths,smoke=args.action=='smoke')
    elif args.action=='rebuild':require(len(paths)==3,'rebuild <qualification> <candidate-cli> <new-prepared>');rebuild(*paths)
    elif args.action=='run':require(len(paths)==3,'run <qualification> <candidate-prepared> <new-output>');candidate(*paths)
    else:require(len(paths)==1,'verify/verify-prepared <folder>');print(json.dumps((verify if args.action=='verify' else P.verify_prepared)(paths[0]),ensure_ascii=False,indent=2))
