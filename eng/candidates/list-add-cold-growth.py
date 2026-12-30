"""Outline only List.Add growth, preserving the observable capacity policy."""
from pathlib import Path
import re


def patch(original):
    newline = b"\r\n" if b"\r\n" in original else b"\n"
    source = original.replace(b"\r\n", b"\n").decode("utf-8")
    start = source.index('            Line($"define internal void @sharpest_list_add{id}')
    end = source.index('\n        }\n    }', start)
    method = source[start:end]
    grow = method.index('            Line("grow:");')
    append = method.index('            Line("append:");')
    slow = method[grow:append]
    if slow.count('            Line("  br label %append");') != 1:
        raise ValueError("Expected exactly one Add growth exit")
    # The slow helper receives the actual list location. Only its data and
    # capacity change; the caller still publishes the newly initialized slot.
    helper = '''            Line($"define internal void @sharpest_list_grow{id}(ptr noalias nocapture %list) noinline cold {{");
            Line("entry:");
            Line("  %old = load %sharpest.list, ptr %list");
            Line("  %data = extractvalue %sharpest.list %old, 0");
            Line("  %count = extractvalue %sharpest.list %old, 1");
            Line("  %capacity = extractvalue %sharpest.list %old, 2");
'''
    helper += slow[slow.index('\n')+1:].replace('            Line("  br label %append");', '            Line("  ret void");')
    helper += '            Line("}");\n'
    replacement = '''            Line("grow:");
            Line($"  call void @sharpest_list_grow{id}(ptr %list)");
            Line("  %updated = load %sharpest.list, ptr %list");
            Line("  %allocation = extractvalue %sharpest.list %updated, 0");
            Line("  br label %append");
'''
    hot = method[:grow] + replacement + method[append:]
    anchor = '[ %allocation, %install ]'
    if hot.count(anchor) != 1:
        raise ValueError("Expected one Add storage phi")
    hot = hot.replace(anchor, '[ %allocation, %grow ]')
    if '@sharpest_list_grow' in source:
        raise ValueError("Growth candidate already applied")
    # Leave all other source bytes (including its mixed newline suffix) alone.
    pattern = b'\r?\n'.join(re.escape(line.encode()) for line in method.split('\n'))
    matches = list(re.finditer(pattern, original))
    after = (helper+hot).replace('\n', newline.decode()).encode()
    if len(matches) != 1:
        raise ValueError("Expected an exact, unique original Add helper")
    matched = matches[0]
    return original[:matched.start()]+after+original[matched.end():]


if __name__ == "__main__":
    import argparse

    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("original", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    with args.destination.open("xb") as target:
        target.write(patch(args.original.read_bytes()))
