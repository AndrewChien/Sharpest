"""Return Add growth data/capacity by value, without exposing the list location."""
import importlib.util
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("list_location_growth", HERE/"list-add-cold-growth.py")
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)


def patch(original):
    result = base.patch(original)
    newline = b"\r\n" if b"\r\n" in result else b"\n"

    def replace(before, after):
        nonlocal result
        before = before.replace("\n", newline.decode()).encode()
        after = after.replace("\n", newline.decode()).encode()
        if result.count(before) != 1:
            raise ValueError("Expected one split-growth anchor: "+before.decode())
        result = result.replace(before, after)

    replace('''            Line($"define internal void @sharpest_list_grow{id}(ptr noalias nocapture %list) noinline cold {{");
            Line("entry:");
            Line("  %old = load %sharpest.list, ptr %list");
            Line("  %data = extractvalue %sharpest.list %old, 0");
            Line("  %count = extractvalue %sharpest.list %old, 1");
            Line("  %capacity = extractvalue %sharpest.list %old, 2");
            Line("  %limit = icmp eq i32 %count, 2147483647");''',
        '''            // Only Add's full branch calls this helper: Count equals Capacity.
            Line($"define internal {{ ptr, i32 }} @sharpest_list_grow{id}(ptr %data, i32 %capacity) noinline cold {{");
            Line("entry:");
            Line("  %limit = icmp eq i32 %capacity, 2147483647");''')
    replace('''            Line("  %with_data = insertvalue %sharpest.list %old, ptr %allocation, 0");
            Line("  %resized = insertvalue %sharpest.list %with_data, i32 %new_capacity, 2");
            Line("  store %sharpest.list %resized, ptr %list");
            Line("  ret void");
            Line("}");
            Line($"define internal void @sharpest_list_add''',
        '''            Line("  %pair_data = insertvalue { ptr, i32 } poison, ptr %allocation, 0");
            Line("  %pair = insertvalue { ptr, i32 } %pair_data, i32 %new_capacity, 1");
            Line("  ret { ptr, i32 } %pair");
            Line("}");
            Line($"define internal void @sharpest_list_add''')
    replace('''            Line($"  call void @sharpest_list_grow{id}(ptr %list)");
            Line("  %updated = load %sharpest.list, ptr %list");
            Line("  %allocation = extractvalue %sharpest.list %updated, 0");''',
        '''            Line($"  %grown_pair = call {{ ptr, i32 }} @sharpest_list_grow{id}(ptr %data, i32 %capacity)");
            Line("  %allocation = extractvalue { ptr, i32 } %grown_pair, 0");
            Line("  %new_capacity = extractvalue { ptr, i32 } %grown_pair, 1");
            Line("  %with_data = insertvalue %sharpest.list %old, ptr %allocation, 0");
            Line("  %resized = insertvalue %sharpest.list %with_data, i32 %new_capacity, 2");
            Line("  store %sharpest.list %resized, ptr %list");''')
    return result


if __name__ == "__main__":
    import argparse

    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("original", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    with args.destination.open("xb") as target:
        target.write(patch(args.original.read_bytes()))
