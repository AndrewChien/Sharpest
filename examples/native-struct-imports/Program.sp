using System;
using Sharpest.Interop;

static class Program
{
    static int Main()
    {
        int result = Scenario.Run();
        Console.WriteLine(result);
        return result;
    }
}
