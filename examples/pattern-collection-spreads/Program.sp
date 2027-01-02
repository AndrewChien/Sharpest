using System;
using System.Collections.Generic;

struct Numbers
{
    public int Count;
    public Cursor GetEnumerator() => new Cursor { Count = Count };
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
        int[] prefix = { 7, 8 };
        int[] array = [0, ..prefix, ..new Numbers { Count = 3 }, 9];
        Console.WriteLine(array.Length);
        Console.WriteLine(array[3] + array[5]);

        List<long> list = [..new Numbers { Count = 3 }];
        Console.WriteLine(list.Count);
        Console.WriteLine(list.Capacity);
        Console.WriteLine(list[0] + list[2]);
        return 0;
    }
}
