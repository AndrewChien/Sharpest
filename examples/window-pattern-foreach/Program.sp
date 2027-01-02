using System;

ref struct Chunks
{
    readonly ReadOnlySpan<int> data;
    int start;
    int end;

    public Chunks(ReadOnlySpan<int> input)
    {
        data = input;
        start = 0;
        end = 0;
    }

    public readonly Chunks GetEnumerator() => this;

    public bool MoveNext()
    {
        if (end >= data.Length) return false;
        start = end;
        end = start + 2;
        if (end > data.Length) end = data.Length;
        return true;
    }

    public readonly ReadOnlySpan<int> Current => data.Slice(start, end - start);
}

static class Program
{
    public static int Main()
    {
        int[] data = { 1, 2, 3, 4, 5 };
        foreach (var chunk in new Chunks(data))
        {
            int sum = 0;
            foreach (int value in chunk) sum += value;
            Console.WriteLine(sum);
        }
        data[0] = 9;
        Console.WriteLine(data[0]);
        return 0;
    }
}
