using System;

static class Program
{
    static int Main()
    {
        ReadOnlySpan<char> text = [' ', 'a', ' ', ',', ' ', ',', ' ', '7', ' ', ',', 'b'];
        Span<Range> fields = stackalloc Range[4];
        int count = text.Split(fields, ',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (count != 3 || text[fields[1]].Length != 1 || text[fields[1]][0] != '7') return 1;

        Span<Range> limited = stackalloc Range[2];
        int limitedCount = text.Split(limited, ',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var remainder = text[limited[1]];
        if (limitedCount != 2 || remainder[0] != '7' || remainder[^1] != 'b' || remainder.IndexOf(',') < 0) return 2;

        ReadOnlySpan<char> words = ['\u3000', 'a', '\t', '7', '\u00A0'];
        int wordCount = words.SplitAny(fields, ReadOnlySpan<char>.Empty, StringSplitOptions.RemoveEmptyEntries);
        return wordCount == 2 && words[fields[1]][0] == '7' ? 0 : 3;
    }
}
