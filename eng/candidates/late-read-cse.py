"""Run LLVM's existing memory-aware CSE after the default release pipeline.

This isolated candidate adds no alias, purity, termination or definedness facts.
It does not include the split-growth or sequence-length-range candidates.
"""
from pathlib import Path


def patch(original):
    anchor = b"                    if (requestedPasses is null) InlineNullableDropChecks(context, module, machine, options);"
    marker = b"LLVM late read CSE failed"
    if original.count(anchor) != 1 or marker in original:
        raise ValueError("Expected one unpatched default-pipeline anchor")
    end = original.index(b"\n", original.index(anchor))
    newline = b"\r\n" if original[end-1:end] == b"\r" else b"\n"
    addition = '''
                    if (requestedPasses is null)
                    {
                        var cseError = LLVMRunPasses(module, "function(early-cse<memssa>)", machine, options);
                        if (cseError != 0)
                        {
                            var message = LLVMGetErrorMessage(cseError);
                            try { throw new InvalidOperationException($"LLVM late read CSE failed: {Marshal.PtrToStringUTF8(message)}"); }
                            finally { LLVMDisposeErrorMessage(message); }
                        }
                    }'''.replace("\n", newline.decode()).encode()
    return original.replace(anchor, anchor+addition)


def patch_append_test(original):
    # Keep both sides of the append-only isolation test on the same global CSE
    # pipeline; its unmarked-function and attribute-restoration assertions stay.
    anchor = b'optimize, "default<O2>");'
    if original.count(anchor) != 2:
        raise ValueError("Expected the two original append isolation baselines")
    return original.replace(anchor, b'optimize, "default<O2>,function(early-cse<memssa>)");')


if __name__ == "__main__":
    import argparse

    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("original", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    with args.destination.open("xb") as target:
        target.write(patch(args.original.read_bytes()))
