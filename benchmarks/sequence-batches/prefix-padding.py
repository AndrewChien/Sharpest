"""Verify one-byte prefix padding in actual parent/composed compilers, without timing."""
import argparse,json,sys
from pathlib import Path
sys.dont_write_bytecode=True
import cleanup as E
S=E.S
HERE=Path(__file__).resolve().parent
F=S.load('prefix_compiler_pair',HERE/'function-sections.py')
G=S.load('prefix_composed_input',HERE/'guard-store.py')
BASE_SOURCES=F.sources


def patch(original):
    S.require(original.count(F.INIT)==1,'Single original branch-padding configuration')
    return original.replace(F.INIT,F.PREFIX)


def policy():
    return dict(revision=1,timed=False,production_change=False,performance_acceptance=False,adopted=False,
        candidate='Retain x86-branches-within-32B-boundaries and allow one existing/added prefix byte. Apply the same single option change to actual production-parent and guard-store-composed compiler controls.',
        scope='No function sections, pass changes, source algorithm, ownership, CPU, feature or inline-boundary changes. Both raw and codegen IR must remain byte-identical to each respective actual input. O0 may change encoding; the two new O0 controls must be identical.',
        checking='Actual isolated compiler builds and O0/O2 product replay, unchanged object section identities/alignment/COMDAT, complete output/guards and module-local heap requests against the actual parent and two Rust inputs.',
        acceptance='Untimed isolated candidate only. Old failed timing batches remain. New qualification, production-parent protection, full language/resource/tasks, whole-process memory, GC and build speed remain separate requirements.')


def sources():
    return dict(BASE_SOURCES(),**{'prefix-padding.py':Path(__file__),'test_prefix_padding.py':HERE/'test_prefix_padding.py'})


def section_identity(obj):
    return [(v['name'],v['alignment'],v['comdat']) for v in obj['code']]


def changes(output,prepared,composed):
    reports=[]
    for level in [0,2]:
        for kind,archive in [('parent',prepared),('store',composed)]:
            name=F.stem(kind,level);folder=output/kind
            for suffix in ['.ll','.codegen.ll']:
                S.require((folder/(name+suffix)).read_bytes()==(archive/(name+suffix)).read_bytes(),
                    'Every actual raw/codegen IR byte unchanged')
            before,after=[F.coff(p/(name+'.obj')) for p in [archive,folder]]
            S.require(section_identity(before)==section_identity(after),'Original code sections, alignment and COMDAT retained')
            changed=(folder/(name+'.obj')).read_bytes()!=(archive/(name+'.obj')).read_bytes()
            if level and kind=='store':S.require(changed,'Exercise actual composed prefix encoding')
            reports.append(dict(kind=kind,level=level,object_changed=changed,
                object_bytes=(folder/(name+'.obj')).stat().st_size,object_sha256=S.sha(folder/(name+'.obj')),
                image=F.image_report(folder/(name+'.dll')),code_sections=len(after['code'])))
        if not level:
            S.require((output/'parent/sharpest-o0.obj').read_bytes()==(output/'store/sharpest-store-o0.obj').read_bytes(),
                'Exact new O0 parent/composed object control')
    return reports


# Only this private pair builder changes. Historic section/store/composed tools
# retain their own policies, patch functions and verification contracts.
F.P=G
F.patch=patch
F.policy=policy
F.sources=sources
F.changes=changes
run,verify=F.run,F.verify


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('action',choices=['run','verify'])
    parser.add_argument('paths',nargs='+',type=Path);args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='run':S.require(len(paths)==3,'run <parent> <guard-store-composed> <new-output>');run(*paths)
    else:S.require(len(paths)==1,'verify <prefix-output>');print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
