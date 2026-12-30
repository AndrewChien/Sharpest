"""Compose the nullable-drop and short-store candidates in an isolated compiler."""
import argparse,json,re,sys
from pathlib import Path
sys.dont_write_bytecode=True
import cleanup as E
S=E.S
HERE=Path(__file__).resolve().parent
P=S.load('guard_store_base',HERE/'store-paths.py')
STORE_PATCH=P.patch
STORE_SOURCES=P.sources


def patch(original):
    return STORE_PATCH(E.candidate_source(original))


def policy():
    return dict(revision=1,timed=False,performance_acceptance=False,production_change=False,adopted=False,
        candidate='Existing nullable-drop jump threading, then existing invariant short-store-path specialization. One isolated compiler, no function sections or target option changes.',
        selection='The production drop-guard caller set and the existing generic store-cycle selector. Pure-cycle cleanup and temporary attribute protection remain unchanged. No benchmark names select compiler work.',
        checking='Actual O0/O2 compiler products, exact O0 object negative control, complete values/guards and module-local heap requests against the actual production parent. Both Rust references remain in the verified parent preparation.',
        filenames='sharpest-store-o0/o2 denotes the composed candidate in this archive; shared packaging retains the store-only filenames. The policy and frozen sources distinguish the two candidates.',
        acceptance='Untimed composition only. Previous timing qualification/protection failures remain. New timing, whole-process memory, GC, build speed and full language acceptance are separate.')


def sources():
    test=HERE/'GuardStoreCandidateTests.cs'
    if not test.exists():test=S.ROOT/'eng/candidates/GuardStoreCandidateTests.cs'
    return dict(STORE_SOURCES(),**{'guard-store.py':Path(__file__),'test_guard_store.py':HERE/'test_guard_store.py',
        'GuardStoreCandidateTests.cs':test})


def changes(folder,level):
    before=E.functions((folder/f'sharpest-parent-o{level}.codegen.ll').read_text(encoding='utf-8'))
    after=E.functions((folder/f'sharpest-store-o{level}.codegen.ll').read_text(encoding='utf-8'))
    S.require(before.keys()==after.keys(),'No added or removed function definitions')
    callers=[name for name,body in before.items() if re.search(r'call.*@sharpest_dealloc\(',body)]
    changed=[name for name in before if before[name]!=after[name]]
    S.require(set(changed)<=set(callers),'Unrelated definitions and attributes preserved')
    S.require((folder/f'sharpest-parent-o{level}.ll').read_bytes()==(folder/f'sharpest-store-o{level}.ll').read_bytes(),
        'Identical actual compiler input IR')
    if not level:
        S.require(not changed and (folder/'sharpest-parent-o0.obj').read_bytes()==(folder/'sharpest-store-o0.obj').read_bytes(),
            'O0 exact actual object negative control')
    else:
        S.require(changed,'Exercise actual composed code changes')
        for name in callers:
            for operation in ['sharpest_alloc_uninit','sharpest_dealloc']:
                expression=r'call[^\n]*@'+operation+r'\('
                S.require(len(re.findall(expression,before[name]))==len(re.findall(expression,after[name])),
                    'Unchanged allocation and release call sites')
        for name in ['sharpest_export_control','sharpest_export_control_batch']:
            expression=r'call[^\n]*@s6\('
            S.require(len(re.findall(expression,before[name]))==len(re.findall(expression,after[name]))==1,
                'Noinline reader body not duplicated')
    return dict(level=level,deallocation_callers=callers,changed=changed,
        object_bytes={kind:(folder/f'sharpest-{kind}-o{level}.obj').stat().st_size for kind in ['parent','store']},
        dll_bytes={kind:(folder/f'sharpest-{kind}-o{level}.dll').stat().st_size for kind in ['parent','store']})


# The private store module supplies its existing exclusive-create packaging and
# actual-compiler replay. Historic store/cleanup modules and policies stay intact.
P.patch=patch
P.policy=policy
P.sources=sources
P.changes=changes
run=P.run
verify=P.verify


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify'])
    parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='run':S.require(len(paths)==2,'run <prepared-study> <new-candidate>');run(*paths)
    else:S.require(len(paths)==1,'verify <candidate>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
