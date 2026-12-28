"""Independent late-drop cleanup experiment; reuse the frozen chunk carrier without changing it."""
from pathlib import Path
import argparse,json,shutil,statistics
import interleaved as chunks

require,sha,read,save=chunks.require,chunks.sha,chunks.read,chunks.save
SOURCES=chunks.SOURCES+['benchmarks/list-fill/late_drop.py','benchmarks/list-fill/test_late_drop.py','benchmarks/list-fill/LATE-DROP.md']

def source_hashes():return {name:sha(chunks.ROOT/name) for name in SOURCES}

def policy():
    return dict(revision=238,carrier=chunks.policy(),
        candidate='Only a bounded cleanup after late nullable-drop inlining; no capacity proof, allocation policy, source-task or safety change. Review every changed function and control before timing.',
        qualification='One independent pre-implementation A/A; all inherited 32 cases and 3 aggregates plus separate empty aggregate inside [1/1.03,1.03]. Same complete matrix, Calls and process budget. Failure blocks implementation/timing/adoption; no retry.',
        empty_aggregate='Eight width=0 cases, all four exports and both seeds, equal case weights. Same seven process log observations and exact bootstrap; per-tail alpha=.05/35 as a separate singleton comparison, no joint coverage claim with the inherited family35.',
        acceptance='All inherited fixed guards remain, including nonempty target upper<1 and every after/before upper<=1.03. Additionally empty after/before aggregate upper<1; minimum logical service>=5ms. Report all Rust outliers. One candidate batch only after full language/value/resource gate. No waivers or resampling.',
        scope='Rust remains primary. Empty aggregate is additional to, and never replaces, any old case or aggregate. Service sums are the fixed interleaved regime; no RSS, GC, deployment or build-time acceptance claim.')

def summarize(inner):
    empty={}
    if inner['kind']=='smoke':return dict(empty=empty,eligible=False,qualification_failures=[dict(name='smoke',criterion='Never eligible')],acceptance_failures=[])
    for comparison,family in inner['families'].items():
        cases=[row for row,c in zip(family['cases'],chunks.BASE.cases()) if c['First']==0]
        require(len(cases)==8,'Exact eight empty task cases')
        empty[comparison]=chunks.BASE.bounds([statistics.mean(row['process_logs'][i] for row in cases) for i in range(7)])
    qualification=list(inner['qualification_failures']);failures=list(inner['acceptance_failures'])
    row=empty['after/before']
    if inner['kind']=='qualification' and (row['lower']<1/1.03 or row['upper']>1.03):
        qualification.append(dict(name='empty',lower=row['lower'],upper=row['upper'],criterion='[1/1.03,1.03]'))
    if inner['kind']=='candidate' and row['upper']>=1:
        failures.append(dict(comparison='after/before',name='empty',actual=row['upper'],criterion='upper<1'))
    return dict(empty=empty,eligible=chunks.eligible(inner) and not qualification,
        qualification_failures=qualification,acceptance_failures=failures)

def eligible(report):return report['eligible'] and report['kind']=='qualification'

def freeze(output,kind):
    output.mkdir(parents=True,exist_ok=False)
    sources=source_hashes()
    for name in SOURCES:
        target=output/'source'/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(chunks.ROOT/name,target)
    plan=dict(kind=kind,policy=policy(),sources=sources)
    save(output/'plan.json',plan)
    return plan

def finish(output,plan):
    require(plan['sources']==source_hashes(),'Unchanged wrapper/carrier sources during batch')
    save(output/'manifest.json',chunks.inventory(output))

def qualify(before,rust,host,output,smoke=False):
    kind='smoke' if smoke else 'qualification';plan=freeze(output,kind)
    chunks.measure(before,before,rust,host,output/'timing',kind)
    finish(output,plan)

def candidate(qualification,after,output):
    report=verify(qualification);require(eligible(report),'Passing independent late-drop qualification before output')
    require(sha(after)!=sha(qualification/'timing/inputs/before.dll'),'A changed late-drop candidate required')
    plan=freeze(output,'candidate');shutil.copytree(qualification,output/'qualification')
    save(output/'qualification-report.json',dict(sha256=chunks.digest(report)))
    chunks.candidate(qualification/'timing',after,output/'timing')
    finish(output,plan)

def verify(output):
    require(chunks.inventory(output)==read(output/'manifest.json'),'Exact late-drop inventory')
    plan=read(output/'plan.json')
    require(plan['policy']==policy() and plan['sources']==source_hashes(),'Fixed independent late-drop policy and sources')
    require(all(sha(output/'source'/name)==digest for name,digest in plan['sources'].items()),'Exact frozen late-drop sources')
    inner=chunks.verify(output/'timing');require(plan['kind']==inner['kind'],'Matching outer/carrier kind')
    if plan['kind']=='candidate':
        previous=verify(output/'qualification')
        require(eligible(previous) and chunks.digest(previous)==read(output/'qualification-report.json')['sha256'],'Exact passing outer qualification')
        require(chunks.inventory(output/'qualification/timing')==chunks.inventory(output/'timing/qualification'),'Exact same outer and carrier qualification')
    return dict(kind=inner['kind'],policy=policy(),carrier=inner,**summarize(inner))

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['smoke','qualify','run','verify']);parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action in ['smoke','qualify']:
        require(len(paths)==4,'smoke/qualify <baseline.dll> <rust.dll> <host.exe> <new-directory>');qualify(*paths,smoke=args.action=='smoke')
    elif args.action=='run':require(len(paths)==3,'run <passing-qualification> <candidate.dll> <new-directory>');candidate(*paths)
    else:require(len(paths)==1,'verify <directory>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
