using System;

static class Program
{
    static int Main()
    {
        string request = "GET /health HTTP/1.1\r\nX-Trace: demo\r\n\r\n";
        ReadOnlySpan<byte> bytes = request.AsBytes();
        ReadOnlySpan<byte> newline = [13, 10];
        ReadOnlySpan<byte> path = [47, 104, 101, 97, 108, 116, 104];
        if (bytes.IndexOf(path) != 4) return 1;
        if (bytes.IndexOf(newline) < 0 || bytes.LastIndexOf(value: newline) != bytes.Length - 2) return 2;

        ReadOnlySpan<char> repeated = ['甲', '乙', '甲', '乙', '甲'];
        ReadOnlySpan<char> value = ['甲', '乙', '甲'];
        return repeated.IndexOf(value) == 0 && repeated.LastIndexOf(value) == 2 ? 0 : 3;
    }
}
