using System;

readonly struct Numbers
{
    public int Start { get; }
    public int Count { get; }
    public Numbers(int start, int count) { Start = start; Count = count; }
    public NumberEnumerator GetEnumerator() => new(Start, Count);
}

struct NumberEnumerator
{
    int next;
    int end;
    public NumberEnumerator(int start, int count) { next = start; end = start + count; }
    public bool MoveNext()
    {
        if (next >= end) return false;
        next++;
        return true;
    }
    public readonly int Current => next - 1;
}

static class Program
{
    public static int Main()
    {
        int sum = 0;
        foreach (var number in new Numbers(3, 4)) sum += number;
        Console.WriteLine(sum);
        return 0;
    }
}
