using System;

interface ISource<E> { E GetEnumerator(); }
interface ICursor { bool MoveNext(); int Current { get; } }

readonly struct Numbers : ISource<NumberEnumerator>
{
    public int Start { get; }
    public int Count { get; }
    public Numbers(int start, int count) { Start = start; Count = count; }
    public NumberEnumerator GetEnumerator() => new(Start, Count);
}

struct NumberEnumerator : ICursor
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
    static int Sum<S,E>(ref S source) where S : ISource<E> where E : ICursor
    {
        int sum = 0;
        foreach (var value in source) sum += value;
        return sum;
    }

    public static int Main()
    {
        Numbers numbers = new(3, 4);
        Console.WriteLine(Sum<Numbers,NumberEnumerator>(ref numbers));
        return 0;
    }
}
