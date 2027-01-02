using System;

static class Program
{
    static int Main()
    {
        string line = " \tGET /health\r\n";
        ReadOnlySpan<byte> bytes = line.AsBytes();
        ReadOnlySpan<byte> separators = [32, 9, 13, 10];
        ReadOnlySpan<byte> token = bytes.Trim(separators);
        if (token.Length != 11 || !token.StartsWith([(byte)71, (byte)69, (byte)84])) return 1;

        ReadOnlySpan<char> text = ['\u3000', '7', '\u00A0'];
        var digit = text.Trim();
        if (digit.Length != 1 || digit[0] != '7') return 2;

        Span<int> values = stackalloc int[] { 0, 1, 7, 0 };
        {
            var middle = values.Trim(trimElement: 0);
            middle[0] = 3;
        }
        return values[1] == 3 && values[2] == 7 ? 0 : 3;
    }
}
