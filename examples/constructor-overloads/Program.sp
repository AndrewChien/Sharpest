using System;

readonly struct Ticket
{
    public int Value { get; }
    public Ticket() { Value = 0; }
    public Ticket(int value) { Value = value; }
    public Ticket(ref int next, out int previous)
    {
        previous = next;
        Value = next;
        next++;
    }
}

readonly ref struct Row<T> where T : unmanaged
{
    public ReadOnlySpan<T> Values { get; }
    public Row(ReadOnlySpan<T> values) { Values = values; }
    public Row(int tag, in T[] input) { Values = input; }
}

static class Program
{
    static int Main()
    {
        int next = 7;
        Ticket empty = new();
        Ticket direct = new(value: 7);
        Ticket issued = new(previous: out var old, next: ref next);
        int[] input = [3, 4];
        Row<int> row = new(0, in input);
        int sum = row.Values[0] + row.Values[1];
        input[0] = 9;
        return empty.Value == 0 && direct.Value == 7 && issued.Value == 7 &&
            old == 7 && next == 8 && sum == 7 && input[0] == 9 ? 0 : 1;
    }
}
