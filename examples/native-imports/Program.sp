using System;
using System.Runtime.InteropServices;

static class Program
{
    [DllImport("kernel32.dll", EntryPoint = "GetCurrentProcessId", ExactSpelling = true)]
    private static extern uint ProcessId();

    static unsafe int Main()
    {
        uint process = ProcessId();
        Console.WriteLine(process);
        return process != 0u ? 0 : 1;
    }
}
