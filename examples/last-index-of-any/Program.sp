using System;

struct Row : IEquatable<Row>
{
    public int Key, Tag;
    public readonly bool Equals(Row other) => Key == other.Key;
}

static class Program
{
    static int Main()
    {
        ReadOnlySpan<char> text = ['a', ',', 'b', ';', 'c', '|', 'd'];
        ReadOnlySpan<char> separators = [',', ';', '|'];
        if (text.LastIndexOfAny(',', ';') != 3) return 1;
        if (text.LastIndexOfAny(',', ';', '|') != 5) return 2;
        if (text.LastIndexOfAny(values: separators) != 5) return 3;
        if (text[1..5].LastIndexOfAny(separators) != 2) return 4;
        if (ReadOnlySpan<char>.Empty.LastIndexOfAny(separators) != -1) return 5;

        Span<Row> rows = stackalloc Row[]
        {
            new() { Key = 1, Tag = 10 },
            new() { Key = 3, Tag = 30 },
            new() { Key = 7, Tag = 70 }
        };
        ReadOnlySpan<Row> needles = [new() { Key = 7, Tag = 99 }, new() { Key = 1 }];
        return rows.LastIndexOfAny(needles) == 2 && rows.IndexOfAny(needles) == 0 && rows[2].Tag == 70 ? 0 : 6;
    }
}
