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
        List<int> values = new(8) { 7, 9 };
        Numbers source = new() { Count = 3 };
        values.InsertRange(collection: source, index: 1);
        Console.WriteLine(values.Count);
        Console.WriteLine(values.Capacity);
        Console.WriteLine(values[0]);
        Console.WriteLine(values[1]);
        Console.WriteLine(values[4]);
        Console.WriteLine(source.Calls);

        values.InsertRange(values.Count, new Numbers { Count = 2 });
        Console.WriteLine(values.Count);
        Console.WriteLine(values[6]);
        return 0;
    }
}
