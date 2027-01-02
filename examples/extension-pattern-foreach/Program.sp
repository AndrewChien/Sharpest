using System;
using Enumeration;

struct Numbers
{
    public int Start;
    public int Count;
}

struct NumberEnumerator
{
    public int Next;
    public int End;

    public bool MoveNext()
    {
        if (Next >= End) return false;
        Next++;
        return true;
    }

    public readonly int Current => Next - 1;
}

namespace Enumeration
{
    static class NumberExtensions
    {
        public static NumberEnumerator GetEnumerator(this in Numbers numbers)
            => new NumberEnumerator { Next = numbers.Start, End = numbers.Start + numbers.Count };
    }
}

static class Program
{
    public static int Main()
    {
        Numbers numbers = new() { Start = 3, Count = 4 };
        int sum = 0;
        foreach (var value in numbers) sum += value;
        Console.WriteLine(sum);
        Console.WriteLine(numbers.Count);
        return 0;
    }
}
