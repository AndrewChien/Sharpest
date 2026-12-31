using System;

readonly ref struct Row
{
    public ReadOnlySpan<int> Values { get; }
    public Row(ReadOnlySpan<int> values) { Values = values; }
}

readonly ref struct Message
{
    public Row Header { get; }
    public Row Body { get; }
    public Message(Row header, Row body) { Header = header; Body = body; }
    public int Sum() => Header.Values[0] + Body.Values[0];
}

static class Program
{
    static int Main()
    {
        ReadOnlySpan<int> input = stackalloc int[] { 3, 4 };
        Message message = new(new Row(input[..1]), new Row(input[1..]));
        Message copy = message;
        return copy.Sum() == 7 ? 0 : 1;
    }
}
