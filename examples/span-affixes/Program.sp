using System;

static class Program
{
    static int Main()
    {
        string request = "GET /health\r\n";
        ReadOnlySpan<byte> bytes = request.AsBytes();
        ReadOnlySpan<byte> method = [71, 69, 84, 32];
        ReadOnlySpan<byte> newline = [13, 10];
        if (!bytes.StartsWith(value: method) || !bytes.EndsWith(newline)) return 1;
        if (!bytes.StartsWith(bytes[..4]) || !bytes.EndsWith(bytes[^2..])) return 2;

        ReadOnlySpan<char> name = ['甲', '乙', '丙'];
        return name.StartsWith(['甲']) && name.EndsWith(['乙', '丙']) ? 0 : 3;
    }
}
