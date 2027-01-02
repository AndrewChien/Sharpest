using System;

static class Program
{
    static int Main()
    {
        int count = 0;
        while (true)
        {
            string? line = Console.ReadLine();
            if (line is null) break;
            string text = line ?? "";
            Console.WriteLine(text);
            count++;
        }
        Console.Error.Write("lines=");
        Console.Error.WriteLine(count);
        return 0;
    }
}
