using System;
using System.IO;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length != 2) return 2;
        if (!FileStream.TryOpen(args[0], FileMode.Open, FileAccess.Read, FileShare.Read, out FileStream? source)) return 1;
        using FileStream input = (FileStream)source;
        if (!FileStream.TryOpen(args[1], FileMode.Create, FileAccess.Write, FileShare.None, out FileStream? target)) return 1;
        using FileStream output = (FileStream)target;
        Span<byte> buffer = stackalloc byte[4096];
        while (true)
        {
            if (!input.TryRead(buffer, out int count)) return 1;
            if (count == 0) return 0;
            if (!output.TryWrite(buffer.Slice(0, count))) return 1;
        }
    }
}
