using System;

readonly struct Ticket
{
    public int Value { get; }
    public Ticket() { Value = 0; }
    public Ticket(int value) { Value = value; }
    public Ticket(bool value) { Value = value ? 7 : 0; }
    public Ticket(ref int next, out int previous)
    {
        previous = next;
        Value = next;
        next++;
    }
}

readonly struct Ranked<T>
{
    public int Tag { get; }
    public Ranked(T input) { Tag = 3; }
    public Ranked(int input) { Tag = 7; }
}

readonly ref struct Row<T> where T : unmanaged
{
    public ReadOnlySpan<T> Values { get; }
    public Row(ReadOnlySpan<T> values) { Values = values; }
    public Row(int tag, in T[] input) { Values = input; }
}

static class Program
{
    static Ranked<T> Make<T>(T input) => new(input);

    static int Main()
    {
        int next = 7;
        Ticket empty = new();
        Ticket direct = new(value: 7);
        Ticket flag = new(true);
        Ranked<int> exact = new(7);
        Ranked<int> forwarded = Make(7);
        Ticket issued = new(previous: out var old, next: ref next);
        int[] input = [3, 4];
        Row<int> row = new(0, in input);
        int sum = row.Values[0] + row.Values[1];
        input[0] = 9;
        return empty.Value == 0 && direct.Value == 7 && flag.Value == 7 && issued.Value == 7 &&
            exact.Tag == 7 && forwarded.Tag == 3 &&
            old == 7 && next == 8 && sum == 7 && input[0] == 9 ? 0 : 1;
    }
}
