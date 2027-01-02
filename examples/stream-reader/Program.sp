using System;
using System.IO;

static class Program
{
    static int Copy(StreamReader input, in string path, bool useTry)
    {
        using StreamReader reader = input;
        FileStream? destination = null;
        if (useTry)
        {
            if (!FileStream.TryOpen(path, FileMode.Create, FileAccess.Write, FileShare.None, out destination)) return 1;
        }
        else destination = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using FileStream output = (FileStream)destination;
        while (true)
        {
            string? maybe = null;
            if (useTry)
            {
                if (!reader.TryReadLine(out maybe)) return 1;
            }
            else maybe = reader.ReadLine();
            if (maybe == null) return 0;
            string line = (string)maybe;
            if (useTry)
            {
                if (!output.TryWrite(line.AsBytes()) || !output.TryWrite([10])) return 1;
            }
            else
            {
                output.Write(line.AsBytes());
                output.Write([10]);
            }
        }
    }

    static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--try")
        {
            if (!StreamReader.TryOpen(args[1], out StreamReader? reader)) return 1;
            return Copy((StreamReader)reader, args[2], true);
        }
        if (args.Length != 2) return 2;
        return Copy(new StreamReader(args[0]), args[1], false);
    }
}
