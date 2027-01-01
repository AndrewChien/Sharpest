using System;
using System.Collections.Generic;

class Leaf
{
    public int Value;
}

static class Program
{
    static void SetFirst(ref (int code, bool enabled)[] data)
    {
        data[0] = (9, true);
    }

    static int ReadLast(in (int id, bool active)[] data) => data[2].active ? data[2].id : 0;

    static (Leaf, int)[] Create() => new (Leaf, int)[] { (new Leaf { Value = 7 }, 0) };

    static int ReadOwned((Leaf child, int tag)[] data) => data[0].child.Value;

    static int Main()
    {
        List<(int id, bool active)> values = new() { (1, false), (7, true) };
        (int value, bool valid)[] target = new (int, bool)[3];
        values.CopyTo(target, 1);
        if (target[1].value != 1 || !target[2].valid || ReadLast(in target) != 7) return 1;

        SetFirst(ref target);
        if (target[0].value != 9) return 2;

        Span<(int code, bool enabled)> view = target;
        view[1] = (3, true);
        if (target[1].value != 3 || !target[1].valid) return 3;

        (int, bool)[] moved = target;
        if (moved[2].Item1 != 7 || ReadOwned(Create()) != 7) return 4;
        return 0;
    }
}
