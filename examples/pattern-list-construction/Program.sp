using System;
using System.Collections.Generic;

struct Numbers
{
    public int Count;
    public int Calls;
    public Cursor GetEnumerator()
    {
        Calls++;
        return new Cursor { Count = Count };
    }
}

struct Cursor
{
    public int Count;
    int next;
    public bool MoveNext() { next++; return next <= Count; }
    public readonly int Current => next;
}

static class Program
{
    public static int Main()
    {
        Numbers source = new() { Count = 3 };
        List<int> values = new(collection: source) { 9 };
        Console.WriteLine(values.Count);
        Console.WriteLine(values.Capacity);
        Console.WriteLine(values[0] + values[3]);
        Console.WriteLine(source.Calls);

        List<int> longer = new(new Numbers { Count = 5 });
        Console.WriteLine(longer.Count);
        Console.WriteLine(longer.Capacity);
        return 0;
    }
}
