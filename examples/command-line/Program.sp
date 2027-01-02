static class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 0) return 0;
        if (args.Length != 2 || args[0] != "--byte-length") return 64;
        return args[1].ByteLength;
    }
}
