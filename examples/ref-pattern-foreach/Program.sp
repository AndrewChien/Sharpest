using System;
using Sharpest.CompilerServices;

interface ISource<E> { E GetEnumerator(); }
interface ICursor<T>
{
    bool MoveNext();
    [BorrowedFrom("this")]
    ref T Current { get; }
}

struct Numbers : ISource<NumberEnumerator>
{
    public int[] Values;
    public NumberEnumerator GetEnumerator()
    {
        int[] moved = Values;
        Values = new int[0];
        return new NumberEnumerator { Values = moved };
    }
}

struct NumberEnumerator : ICursor<int>
{
    public int[] Values;
    int next;
    public bool MoveNext()
    {
        if (next >= Values.Length) return false;
        next++;
        return true;
    }
    public ref int Current => ref Values[next - 1];
}

static class Program
{
    static int Increment<S,E>(ref S source) where S : ISource<E> where E : ICursor<int>
    {
        int sum = 0;
        foreach (ref var value in source)
        {
            value += 10;
            sum += value;
        }
        return sum;
    }

    public static int Main()
    {
        Numbers numbers = new() { Values = new int[] { 1, 2, 3 } };
        Console.WriteLine(Increment<Numbers,NumberEnumerator>(ref numbers));
        Console.WriteLine(numbers.Values.Length);
        return 0;
    }
}
