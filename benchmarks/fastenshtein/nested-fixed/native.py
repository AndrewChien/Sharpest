"""Reuse the complete balanced-carrier native oracles with the new current CLI."""
from pathlib import Path
import importlib.util
ROOT=Path(__file__).resolve().parents[3]
spec=importlib.util.spec_from_file_location('fixed_native_oracles',ROOT/'benchmarks/fastenshtein/nested-balanced/native.py')
N=importlib.util.module_from_spec(spec);spec.loader.exec_module(N)
N.BEFORE='7412d865abe299746dae5ab170a6580060df0338a90d9829be2f375ad30cd934'

def __getattr__(name):return getattr(N,name)
