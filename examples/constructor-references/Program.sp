using System;

readonly ref struct Row
{
    public ReadOnlySpan<int> Values { get; }
    public Row(in int[] input) { Values = input; }
}

readonly struct Advance
{
    public int Value { get; }
    public Advance(ref int next, out int previous)
    {
        previous = next;
        Value = next;
        next++;
    }
}

static class Program
{
    static int Main()
    {
        int[] input = [3, 4];
        Row row = new(in input);
        int sum = row.Values[0] + row.Values[1];
        input[0] = 9;
        int next = 7;
        Advance value = new(previous: out var old, next: ref next);
        return sum == 7 && input[0] == 9 && value.Value == 7 && old == 7 && next == 8 ? 0 : 1;
    }
}
