using System;

static partial class Program
{
    static partial void Trace(int value);
    private static partial T Echo<T>(T value) where T : unmanaged;
    private static partial int Read(int value = 7);

    static int Change(ref int value)
    {
        value = 99;
        return value;
    }

    static int Main()
    {
        int untouched = 7;
        Trace(Change(ref untouched));
        int result = Echo(Read());
        Console.WriteLine(result);
        return result == 7 && untouched == 7 ? 0 : 1;
    }
}
