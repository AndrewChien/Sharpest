using System.IO;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--try")
        {
            if (!File.TryReadAllText(args[1], out string contents)) return 1;
            return File.TryWriteAllText(args[2], contents) ? 0 : 1;
        }
        if (args.Length != 2) return 2;
        string text = File.ReadAllText(args[0]);
        File.WriteAllText(args[1], text);
        return 0;
    }
}
