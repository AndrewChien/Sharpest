using System;

struct Numbers
{
    public int[] Values;
    public readonly NumberEnumerator GetEnumerator() => new NumberEnumerator(Values);
}

ref struct NumberEnumerator
{
    readonly ReadOnlySpan<int> values;
    int next;

    public NumberEnumerator(ReadOnlySpan<int> input)
    {
        values = input;
        next = 0;
    }

    public bool MoveNext()
    {
        if (next >= values.Length) return false;
        next++;
        return true;
    }

    public readonly ref readonly int Current => ref values[next - 1];
}

static class Program
{
    public static int Main()
    {
        Numbers numbers = new() { Values = new int[] { 1, 2, 3 } };
        int sum = 0;
        foreach (ref readonly var value in numbers) sum += value;
        Console.WriteLine(sum);
        numbers.Values[0] = 9;
        Console.WriteLine(numbers.Values[0]);
        return 0;
    }
}
