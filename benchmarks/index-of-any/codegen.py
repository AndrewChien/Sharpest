"""Inspect actual search objects and linked images; sizes include documented ABI costs."""
import importlib.util
import json
from pathlib import Path
import runpy
import sys

ROOT=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('search_coff',ROOT/'benchmarks/instance-generic-methods/verify.py')
COFF=importlib.util.module_from_spec(spec);spec.loader.exec_module(COFF)
PE=runpy.run_path(str(ROOT/'eng/verify-stack-probes.py'))['PE']

def inspect(folder):
    rows={}
    for side in ['sharpest','rust']:
        functions=COFF.coff_functions(folder/'release'/(side+'.obj'))
        pe=PE(folder/'release'/(side+'.dll'))
        text=next(s for s in pe.sections if s[0]=='.text')
        rows[side]=dict(object_functions={name:len(functions[('sharpest_export_' if side=='sharpest' else '')+name])
            for name in ['chars','bytes','scalar_chars','scalar_bytes']},
            text_virtual_bytes=text[1],text_file_bytes=text[3],image_bytes=pe.u32(pe.optional+56),
            entry_rva=pe.u32(pe.optional+16),imports=pe.imports())
    return dict(primary='Rust SSE2',images=rows,
        scope='Actual COFF symbol extents, including intra-section alignment. Sharpest includes C ABI shape checks and panic path; Rust unsafe inputs are caller-validated. Linked .text includes Rust CRT startup; image size is not live memory.')

if __name__=='__main__':
    if len(sys.argv)!=2:raise SystemExit('<prepared-study-directory>')
    print(json.dumps(inspect(Path(sys.argv[1]).resolve()),indent=2))
