using System;
using System.IO;

static class Program
{
    static int Copy(StreamReader input, in string path, bool useTry, bool skipLine)
    {
        using StreamReader reader = input;
        if (skipLine)
        {
            if (useTry)
            {
                if (!reader.TryReadLine(out string? ignored)) return 1;
            }
            else reader.ReadLine();
        }
        string contents = "";
        if (useTry)
        {
            if (!reader.TryReadToEnd(out contents)) return 1;
        }
        else contents = reader.ReadToEnd();
        if (reader.ReadToEnd().ByteLength != 0) return 3;
        if (!reader.TryReadToEnd(out string empty) || empty.ByteLength != 0) return 3;
        if (!reader.TryReadLine(out string? line) || line != null) return 3;
        if (useTry) return File.TryWriteAllText(path, contents) ? 0 : 1;
        File.WriteAllText(path, contents);
        return 0;
    }

    static int Main(string[] args)
    {
        if (args.Length != 3) return 2;
        bool useTry = args[0] == "--try" || args[0] == "--try-after-line";
        bool skipLine = args[0] == "--after-line" || args[0] == "--try-after-line";
        if (!useTry && !skipLine && args[0] != "--read") return 2;
        if (useTry)
        {
            if (!StreamReader.TryOpen(args[1], out StreamReader? reader)) return 1;
            return Copy((StreamReader)reader, args[2], true, skipLine);
        }
        return Copy(new StreamReader(args[1]), args[2], false, skipLine);
    }
}
