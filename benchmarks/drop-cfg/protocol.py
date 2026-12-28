"""Prospective CSV acceptance for structurally selected late loop cleanup."""
from pathlib import Path
import argparse,datetime,hashlib,importlib.util,json,shutil,subprocess
ROOT=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('drop_cfg_csv_carrier',ROOT/'benchmarks/csv-drop-cleanup/study.py')
CSV=importlib.util.module_from_spec(spec);spec.loader.exec_module(CSV)
ORIGINAL_POLICY=CSV.policy
SOURCES=CSV.SOURCES+['benchmarks/drop-cfg/protocol.py','benchmarks/drop-cfg/test_protocol.py','benchmarks/drop-cfg/README.md']
require,sha,read,save=CSV.require,CSV.sha,CSV.read,CSV.save
def carrier_policy():
    return dict(ORIGINAL_POLICY(),revision=240,
        chronology='Prospective qualification before production implementation. Static IR exploration happened first without timing. One independent four-role qualification and one candidate batch; no resampling. The separate outer phase distinguishes qualification from candidate.',
        protection='Every candidate after/before case/aggregate upper<=1.03, every after/Rust upper<=1.10. Before is the pre-round238 compiler, duplicate its exact bytes; qualification after is the currently adopted compiler and candidate after is new. Qualification current-baseline protection failures are retained diagnostics, never candidate acceptance. Measurement eligibility alone never means acceptance.',
        scope='All original28 complete CSV tasks and exact original32-chunk budget/statistics retained. Only production change allowed is structural selection of late loop cleanup; allocation/ownership/ABI stay unchanged. Separate hard gate requires exact adopted six-library list-fill images. No RSS,GC,deployment,build-speed or full-language claim.')
# Configure a privately loaded carrier instance; the historical239 module and
# all of its frozen sources remain unchanged on disk.
CSV.policy=carrier_policy;CSV.SOURCES=SOURCES
def sources():return {n:sha(ROOT/n) for n in SOURCES}

def production_sources():
    names=subprocess.check_output(['git','ls-files','--cached','--others','--exclude-standard','--','src'],cwd=ROOT,text=True).splitlines()
    return {n:sha(ROOT/n) for n in names}
def digest(value):return hashlib.sha256(json.dumps(value,sort_keys=True,separators=(',',':')).encode()).hexdigest()
def policy():
    return dict(revision=240,carrier=carrier_policy(),
        candidate='After nullable-drop inlining, retain the existing loop pipeline only for direct callers with an invariant conditional and a pure CFG cycle through one arm; other direct callers use instsimplify,correlated-propagation,simplifycfg. This is a work-selection heuristic, not a new alias/safety assumption or a handwritten code rewrite. Existing append cleanup remains unchanged.',
        qualification='Independent seven-process full28-case batch before production implementation. Every duplicate/before interval inside[1/1.03,1.03], all logical service sums>=5ms. Smoke never eligible. Failure blocks implementation, rebuilding, timing and adoption. No retry.',
        acceptance='After full language/value/resource gates, one candidate batch. All inherited CSV31 parent and Rust bounds remain. Additionally candidate CSV whole COFF images must equal the pre-round238 baseline and all six list-fill DLLs must equal the adopted current images. Never replace a failed timing guard with byte equality.',
        evidence='Preserve baseline qualification diagnostics and every candidate failure, all raw chunks/outputs and frozen sources. Reverify native values/heaps; recorded timing replay does not remeasure. Root stable docs contain no round ledger.')
def state(kind,inner):
    eligible=kind=='qualification' and inner['kind']=='formal' and inner['qualified']
    timing_passed=kind=='candidate' and inner['kind']=='formal' and inner['qualified'] and not inner['protection_failures']
    return dict(eligible=eligible,timing_passed=timing_passed,qualification_failures=inner['qualification_failures'],
        acceptance_failures=inner['protection_failures'] if kind=='candidate' else [],
        baseline_protection_failures=inner['protection_failures'] if kind=='qualification' else [])
def freeze(folder,kind,extra=None):
    CSV.freeze(folder);plan=dict(kind=kind,policy=policy(),sources=sources(),**(extra or {}));save(folder/'plan.json',plan);return plan
def finish(folder,plan):
    require(sources()==plan['sources'],'Unchanged prospective protocol');save(folder/'manifest.json',CSV.inventory(folder))
def qualify(prepared,folder,smoke=False):
    code=ROOT/'src/Sharpest.Compiler/NativeLlvm.cs';before=code.read_bytes();production=production_sources()
    require(not subprocess.check_output(['git','status','--porcelain','--untracked-files=all','--','src'],cwd=ROOT),'Production must be unchanged before qualification')
    plan=freeze(folder,'smoke' if smoke else 'qualification',dict(production_sources=production,production_source_sha256=hashlib.sha256(before).hexdigest(),repository_revision=subprocess.check_output(['git','rev-parse','HEAD'],cwd=ROOT,text=True).strip()))
    path=folder/'baseline/NativeLlvm.cs';path.parent.mkdir();path.write_bytes(before)
    CSV.measure(prepared,folder/'timing',smoke)
    require(code.read_bytes()==before and production_sources()==production,'Production unchanged throughout qualification');finish(folder,plan)
def verify(folder):
    require(CSV.inventory(folder)==read(folder/'manifest.json'),'Exact prospective inventory');plan=read(folder/'plan.json');kind=plan['kind']
    require(kind in ['smoke','qualification','candidate'] and plan['policy']==policy() and plan['sources']==sources(),'Exact prospective phase/policy/sources')
    require(all(sha(folder/'source'/n)==v for n,v in plan['sources'].items()),'Exact frozen outer sources')
    inner=CSV.verify(folder/'timing');require(inner['kind']==('smoke' if kind=='smoke' else 'formal'),'Matching wire mode')
    if kind in ['smoke','qualification']:require(sha(folder/'baseline/NativeLlvm.cs')==plan['production_source_sha256'],'Exact qualification production source')
    else:
        previous=verify(folder/'qualification');require(previous['eligible'] and digest(previous)==plan['qualification_report_sha256'],'Exact independent passing qualification')
        candidate_inputs(folder/'qualification',folder/'timing/prepared',previous)
        old=read(folder/'qualification/timing/plan.json');new=read(folder/'timing/plan.json')
        for n in ['before.dll','duplicate.dll','rust.dll','host.exe','inputs.bin']:require(new['input_sha256'][n]==old['input_sha256'][n],'Exact qualified input '+n)
        require(new['input_sha256']['after.dll']!=old['input_sha256']['after.dll'],'Actual changed CSV candidate')
        require(read(folder/'qualification/timing/launches.json')['launches'][-1]['completed_utc']<read(folder/'timing/launches.json')['launches'][0]['started_utc'],'Qualification preceded candidate timing')
        a,b=(read(folder/p/'prepared/probe/source-identity.json') for p in ['qualification/timing','timing'])
        require(a['sources']==b['sources'],'Same complete CSV module bytes')
    return dict(kind=kind,policy=policy(),carrier=inner,**state(kind,inner))
def replace_json(path,value):path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
def rebuild(qualification,cli,folder):
    previous=verify(qualification);require(previous['eligible'],'Passing qualification before candidate rebuild/output')
    require(not folder.exists(),'Refuse candidate prepared overwrite');shutil.copytree(qualification/'timing/prepared',folder)
    original=read(folder/'probe/source-identity.json');identity=read(folder/'probe/source-identity.json');new=CSV.CSV.cli_identity(cli)
    require(new['compiler']!=identity['cli']['after']['compiler'],'Changed candidate compiler')
    identity['baseline_cli']=original['cli'];identity['cli']['after']=new;identity['compiler']['after']=new['compiler']
    identity['candidate_source_sha256']=sha(ROOT/'src/Sharpest.Compiler/NativeLlvm.cs');identity['candidate_production_sources']=production_sources()
    identity['rebuild_started_utc']=datetime.datetime.now(datetime.timezone.utc).isoformat()
    modules=[n.removeprefix('source/after/') for n in identity['sources'] if n.startswith('source/after/')]
    env=CSV.os.environ.copy();CSV.os.environ.update(SHARPEST_TARGET_CPU='x86-64',SHARPEST_TARGET_FEATURES='-sse3,-ssse3,-sse4.1,-sse4.2,-avx,-avx2,-bmi,-bmi2');CSV.os.environ.pop('SHARPEST_LLVM_PASSES',None)
    try:
        for profile in ['dev','release']:
            require(CSV.CSV.cli_identity(cli)==new,'Stable candidate CLI before native build')
            CSV.BASE.command(folder/'probe',['dotnet',cli,'build-library',*[folder/'probe/source/after'/n for n in modules],'--profile',profile,'--export','csv_scan=CsvRowScan.Scan','-o',folder/'probe'/profile/'after.dll'],f'{profile}/after-candidate.log')
            require(CSV.CSV.cli_identity(cli)==new,'Stable candidate CLI after native build')
            CSV.BASE.command(folder/'probe',['dotnet',folder/'probe/heap-host/Host.dll',folder/'probe'/profile/'after.dll',folder/'probe/inputs.bin'],f'heap/{profile}-after-candidate.json')
            shutil.copy2(folder/f'probe/heap/{profile}-after-candidate.json',folder/f'probe/heap/{profile}-after.json')
    finally:CSV.os.environ.clear();CSV.os.environ.update(env)
    replace_json(folder/'probe/source-identity.json',identity);receipt=read(folder/'probe/prepared.json')
    receipt['source_sha256']=sha(folder/'probe/source-identity.json');receipt['artifacts']={n:sha(folder/'probe'/n) for n in receipt['artifacts']};replace_json(folder/'probe/prepared.json',receipt)
    save(folder/'rebuild.json',dict(qualification_report_sha256=digest(previous),compiler=new,source_sha256=identity['candidate_source_sha256'],native_results=CSV.CSV.fresh_results(folder/'probe')))
    replace_json(folder/'manifest.json',CSV.inventory(folder));CSV.verify_prepared(folder)
def candidate_inputs(qualification,prepared,previous):
    CSV.verify_prepared(prepared)
    old=qualification/'timing/prepared';receipt=read(prepared/'rebuild.json')
    require(receipt['qualification_report_sha256']==digest(previous),'Prepared candidate belongs to this qualification')
    a,b=(read(p/'probe/source-identity.json') for p in [old,prepared])
    require(a['sources']==b['sources'] and b['baseline_cli']==a['cli'],'Same qualified modules and baseline compiler identities')
    require(b['cli']['after']==receipt['compiler'] and b['cli']['after']['compiler']!=a['cli']['after']['compiler'],'Actual changed rebuilt compiler')
    require(b['candidate_source_sha256']==receipt['source_sha256'],'Consistent candidate source receipt')
    for profile in ['dev','release']:
        for side in ['before','rust']:
            name=f'probe/{profile}/{side}.dll';require(sha(prepared/name)==sha(old/name),'Exact qualified native input '+name)
    for name in ['host.exe','probe/inputs.bin','probe/cases.json']:
        require(sha(prepared/name)==sha(old/name),'Exact qualified input '+name)
    require(sha(prepared/'probe/release/after.dll')!=sha(old/'probe/release/after.dll'),'Actual changed CSV candidate')

def candidate(qualification,prepared,folder):
    previous=verify(qualification);require(previous['eligible'],'Passing qualification before candidate output')
    candidate_inputs(qualification,prepared,previous)
    plan=freeze(folder,'candidate',dict(qualification_report_sha256=digest(previous)));shutil.copytree(qualification,folder/'qualification')
    CSV.measure(prepared,folder/'timing');finish(folder,plan)
if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['prepare','verify-prepared','smoke','qualify','rebuild','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='prepare':require(len(paths)==3,'prepare <before-cli> <current-cli> <new-prepared>');CSV.prepare(*paths)
    elif args.action in ['smoke','qualify']:require(len(paths)==2,'smoke/qualify <prepared> <new-output>');qualify(*paths,smoke=args.action=='smoke')
    elif args.action=='rebuild':require(len(paths)==3,'rebuild <passing-qualification> <candidate-cli> <new-prepared>');rebuild(*paths)
    elif args.action=='run':require(len(paths)==3,'run <passing-qualification> <candidate-prepared> <new-output>');candidate(*paths)
    else:
        require(len(paths)==1,'verify/verify-prepared <folder>');print(json.dumps((verify if args.action=='verify' else CSV.verify_prepared)(paths[0]),ensure_ascii=False,indent=2))
