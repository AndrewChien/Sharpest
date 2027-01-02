using System;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.WriteLine("Hello from Sharpest 中😀");
            return 0;
        }
        for (int index = 0; index < args.Length; index++)
            Console.WriteLine(args[index]);
        return 0;
    }
}
