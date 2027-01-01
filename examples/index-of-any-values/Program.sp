using System;

static class Program
{
    static int FirstSeparator(ReadOnlySpan<char> text) => text.IndexOfAny('\r', '\n', ';');

    static int Main()
    {
        ReadOnlySpan<char> text = ['a', ';', 'b', '\n'];
        if (FirstSeparator(text) != 1) return 1;

        ReadOnlySpan<char> separators = ['\n', ';'];
        if (text.IndexOfAny(values: separators) != 1) return 2;
        if (text[2..].IndexOfAny(separators) != 1) return 3;

        Span<byte> packet = stackalloc byte[] { 1, 2, 0, 3 };
        ReadOnlySpan<byte> terminators = [255, 0];
        if (packet.IndexOfAny(terminators) != 2) return 4;
        return packet.IndexOfAny(ReadOnlySpan<byte>.Empty) == -1 ? 0 : 5;
    }
}
