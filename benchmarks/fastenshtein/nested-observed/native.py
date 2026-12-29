"""Complete full-task oracles with the exact round247 full-gate current CLI."""
from pathlib import Path
import importlib.util
ROOT = Path(__file__).resolve().parents[3]
spec = importlib.util.spec_from_file_location('observed_native_oracles', ROOT/'benchmarks/fastenshtein/nested-balanced/native.py')
N = importlib.util.module_from_spec(spec)
spec.loader.exec_module(N)
N.BEFORE = 'aa804f086de0218bf4f32873426deda36cadba30652facd640939f9bc6d1075d'


def __getattr__(name):
    return getattr(N, name)
