using System.IO;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--try")
        {
            if (!File.TryReadAllBytes(args[1], out byte[] result)) return 1;
            return File.TryWriteAllBytes(args[2], result) ? 0 : 1;
        }
        if (args.Length != 2) return 2;
        byte[] bytes = File.ReadAllBytes(args[0]);
        File.WriteAllBytes(args[1], bytes);
        return 0;
    }
}
