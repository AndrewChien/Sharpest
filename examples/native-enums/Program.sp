using System;
using System.Runtime.InteropServices;

enum WireState : ushort { Ready = 1, Done = 2 }

static class Native
{
    [DllImport("enum_math.dll", EntryPoint = "next_state")]
    public static extern WireState Next(WireState value);
}

static class Program
{
    static unsafe int Main()
    {
        WireState done = Native.Next(WireState.Ready);
        WireState unknown = Native.Next((WireState)77);
        Console.WriteLine((int)done);
        Console.WriteLine((int)unknown);
        return done == WireState.Done && (ushort)unknown == 60000 ? 0 : 1;
    }
}
