using System;
using Sharpest.CompilerServices;

interface IWindow
{
    [ReadOnlyReceiver, BorrowedFrom("this")]
    ReadOnlySpan<int> Values { get; }
}

class Window : IWindow
{
    public int[] Data;
    [ReadOnlyReceiver]
    public ReadOnlySpan<int> Values => Data;
}

static class Program
{
    static ReadOnlySpan<int> Read<T>(in T window) where T : IWindow => window.Values;

    public static int Main()
    {
        Window window = new() { Data = new int[] { 2, 7, 11 } };
        ReadOnlySpan<int> values = Read(in window);
        int answer = values[0] + values[1] + values[2];
        // The view's last use ends its borrow; replacing its owner is now safe.
        window.Data = new int[] { 20 };
        return answer - window.Data[0];
    }
}
