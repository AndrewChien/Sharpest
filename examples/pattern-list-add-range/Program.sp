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
        List<int> values = new(8) { 7 };
        Numbers source = new() { Count = 3 };
        values.AddRange(collection: source);
        Console.WriteLine(values.Count);
        Console.WriteLine(values.Capacity);
        Console.WriteLine(values[0] + values[3]);
        Console.WriteLine(source.Calls);

        values.AddRange(new Numbers { Count = values.Count });
        Console.WriteLine(values.Count);
        Console.WriteLine(values[7]);
        return 0;
    }
}
