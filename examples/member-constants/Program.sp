using System;

enum RowKind : byte { Data = Limits.DataTag }

static class Limits
{
    public const int Count = 3, Last = Count - 1;
    public const byte DataTag = 7;
    public const RowKind Expected = RowKind.Data;
}

readonly record struct Row(int Anchor, int Value = Limits.DataTag)
{
    public const int Width = Limits.Count;
}

static class Program
{
    static int Main()
    {
        Span<int> values = stackalloc int[Limits.Count] { 3, 5, Limits.DataTag };
        Row row = new(0);
        return values[Limits.Last] == row.Value && Row.Width == 3 &&
            (byte)Limits.Expected == Limits.DataTag ? 0 : 1;
    }
}
