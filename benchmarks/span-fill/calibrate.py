"""Calibrate the precise Span-fill harness with two byte-identical DLL copies.

This is a measurement diagnostic, not an optimization acceptance test. Rust is
retained as the third module; every native return and original result is replayed.
"""
import argparse
import datetime
import json
from pathlib import Path

import timing


def policy():
    return dict(
        purpose='A/A calibration only; no production optimization or speedup claim.',
        native_policy=timing.policy(True),
        baseline='The same Sharpest DLL copied to before.dll and after.dll; Rust remains a distinct third input.',
        criteria='Every after/before case and aggregate interval lies within [1/1.03,1.03], and upper/lower<=1.03.',
        bias='Intervals excluding 1 are reported separately, including direction and all process log ratios.',
        uncertainty='Intervals retain timing.py one-sided alpha=0.05/143 separately per tail and comparison; no joint two-tail or cross-comparison coverage claim.',
        batches='One fixed precise batch. No resampling, sample deletion or adaptive stopping.',
        interpretation='Original optimization acceptance failures remain unchanged and do not determine A/A calibration. Rust gaps remain reported. Passing A/A does not establish an optimization or validate other workloads.')


def run(sharpest, rust, host, output):
    output.mkdir(parents=True, exist_ok=False)
    timing.save(output/'calibration-plan.json', dict(
        policy=policy(), frozen_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),
        sources={name:timing.sha(Path(__file__).parent/name) for name in ['calibrate.py','timing.py','timing-host.rs']},
        input_sha256={name:timing.sha(path) for name,path in [('sharpest.dll',sharpest),('rust.dll',rust),('host.exe',host)]}))
    timing.run(sharpest, sharpest, rust, host, output/'timing', precise=True)


def verify(output):
    plan=timing.read(output/'calibration-plan.json')
    timing.require(plan['policy']==policy(), 'Fixed A/A policy')
    timing.require(set(plan['sources'])=={'calibrate.py','timing.py','timing-host.rs'}, 'Exact calibration sources')
    for name,digest in plan['sources'].items():
        timing.require(timing.sha(Path(__file__).parent/name)==digest, 'Frozen calibration source '+name)
    inputs=output/'timing/inputs'
    timing.require(set(plan['input_sha256'])=={'sharpest.dll','rust.dll','host.exe'}, 'Exact A/A inputs')
    for name in ['before.dll','after.dll']:
        timing.require(timing.sha(inputs/name)==plan['input_sha256']['sharpest.dll'], 'Byte-identical A/A input '+name)
    for name in ['rust.dll','host.exe']:
        timing.require(timing.sha(inputs/name)==plan['input_sha256'][name], 'Frozen A/A input '+name)
    timing.require((inputs/'before.dll').read_bytes()==(inputs/'after.dll').read_bytes(), 'Actual equal DLL bytes')
    timing.require(plan['input_sha256']['sharpest.dll']!=plan['input_sha256']['rust.dll'], 'Distinct Rust baseline')
    native=timing.verify(output/'timing')
    timing.require(native['policy']==timing.policy(True), 'Actual precise native batch')
    launches=timing.read(output/'timing/launches.json')['launches']
    timing.require(datetime.datetime.fromisoformat(plan['frozen_utc'])<=datetime.datetime.fromisoformat(launches[0]['started_utc']), 'Policy predates samples')
    family=native['families']['after/before']
    rows=[(r['name'],r) for r in family['cases']]+list(family['aggregates'].items())
    failures=[];bias=[]
    for name,row in rows:
        if row['lower']<1/1.03 or row['upper']>1.03:
            failures.append(dict(name=name,criterion='interval within [1/1.03,1.03]',lower=row['lower'],upper=row['upper']))
        if row['upper']/row['lower']>1.03:
            failures.append(dict(name=name,criterion='upper/lower<=1.03',actual=row['upper']/row['lower']))
        if row['upper']<1 or row['lower']>1:
            bias.append(dict(row,name=name,direction='after faster' if row['upper']<1 else 'before faster'))
    return dict(policy=policy(),calibrated=not failures,calibration_failures=failures,bias_flags=bias,
                original_optimization_report=native)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action',choices=['run','verify'])
    parser.add_argument('paths',nargs='+',type=Path)
    args=parser.parse_args();paths=[p.resolve() for p in args.paths]
    if args.action=='run':
        timing.require(len(paths)==4,'run <sharpest.dll> <rust.dll> <host.exe> <new-directory>')
        run(*paths)
    else:
        timing.require(len(paths)==1,'verify <directory>')
        print(json.dumps(verify(paths[0]),ensure_ascii=False,indent=2))
