using System;

class Leaf { public int Value; }
class Cache { public Leaf? Item { get; set; } }

static class Program
{
    static int Next(ref int count) { count++; return 7; }
    static int Read(in Leaf value) => value.Value;
    static ReadOnlySpan<int> Ensure(ref int[]? values) => values ??= new int[] { 7 };

    static int Main()
    {
        int? number = null;
        int count = 0;
        int selected = number ??= Next(ref count);
        number ??= Next(ref count);
        if (selected != 7 || number.Value != 7 || count != 1) return 1;

        int?[] slots = { null, 3 };
        int index = 0;
        slots[index++] ??= 7;
        if (index != 1 || slots[0].Value != 7) return 2;

        Leaf? owner = null;
        owner ??= new Leaf { Value = 7 };
        int observed = Read(owner ??= new Leaf());
        Leaf moved = owner ??= new Leaf();
        if (observed != 7 || moved.Value != 7) return 3;

        Cache cache = new();
        if (Read(cache.Item ??= new Leaf { Value = 7 }) != 7) return 4;
        if (cache.Item is null) return 5;

        int[]? values = null;
        ReadOnlySpan<int> view = Ensure(ref values);
        return view[0] == 7 ? 0 : 6;
    }
}
