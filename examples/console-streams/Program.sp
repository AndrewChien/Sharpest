using System;

static class Program
{
    static int Main()
    {
        Console.Out.Write("result=");
        Console.Out.WriteLine(42);
        var diagnostics = Console.Error;
        diagnostics.Write("diagnostic: 中😀, code=");
        diagnostics.WriteLine(7);
        return 0;
    }
}
