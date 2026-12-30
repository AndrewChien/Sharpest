"""Add range facts to split internal array/list length parameters only."""
from pathlib import Path


def patch(original):
    changes = [
        (
            '            ? new[] { $"ptr nocapture readonly %a{i}_data", $"i32 %a{i}_length", $"i32 %a{i}_capacity" }',
            '            ? new[] { $"ptr nocapture readonly %a{i}_data", $"i32 range(i32 0, -2147483648) %a{i}_length", $"i32 range(i32 0, -2147483648) %a{i}_capacity" }',
        ),
        (
            '            : symbol.PassesArrayParts(i) ? new[] { $"ptr nocapture readonly %a{i}_data", $"i32 %a{i}_length" }',
            '            : symbol.PassesArrayParts(i) ? new[] { $"ptr nocapture readonly %a{i}_data", $"i32 range(i32 0, -2147483648) %a{i}_length" }',
        ),
    ]
    result = original
    for before, after in changes:
        forms = {before.encode(), before.replace("\n", "\r\n").encode()}
        if sum(result.count(form) for form in forms) != 1:
            raise ValueError("Expected one sequence-length insertion: " + before.strip())
        matched = next(form for form in forms if form in result)
        end = result.index(b"\n", result.index(matched))
        newline = "\r\n" if result[end - 1 : end] == b"\r" else "\n"
        result = result.replace(matched, after.replace("\n", newline).encode())
    return result


def signature_tests(original):
    # This one existing test deliberately compares complete textual signatures.
    # Adapt expectations in the isolated checkout; never edit production tests.
    result = original
    for before, after, count in [
        (b"i32 %a2_length", b"i32 range(i32 0, -2147483648) %a2_length", 2),
        (b"i32 %a2_capacity", b"i32 range(i32 0, -2147483648) %a2_capacity", 1),
    ]:
        if result.count(before) != count:
            raise ValueError("Expected isolated multi-input signature assertion")
        result = result.replace(before, after)
    return result


if __name__ == "__main__":
    import argparse

    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("original", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    with args.destination.open("xb") as target:
        target.write(patch(args.original.read_bytes()))
