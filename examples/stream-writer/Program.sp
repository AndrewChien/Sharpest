using System.IO;

static class Program
{
    static int Write(StreamWriter destination, in string text, bool useTry)
    {
        using StreamWriter writer = destination;
        if (useTry)
        {
            if (!writer.TryWrite(text) || !writer.TryWriteLine() || !writer.TryWrite("tail\0end")) return 1;
            return writer.TryFlush() ? 0 : 1;
        }
        writer.Write(text);
        writer.WriteLine();
        writer.Write("tail\0end");
        return 0;
    }

    static int Main(string[] args)
    {
        if (args.Length != 3) return 2;
        bool append = args[0] == "--append" || args[0] == "--try-append";
        bool useTry = args[0] == "--try" || args[0] == "--try-append";
        if (!append && !useTry && args[0] != "--write") return 2;
        if (useTry)
        {
            if (!StreamWriter.TryOpen(args[1], append, out StreamWriter? writer)) return 1;
            return Write((StreamWriter)writer, args[2], true);
        }
        return Write(new StreamWriter(args[1], append), args[2], false);
    }
}
