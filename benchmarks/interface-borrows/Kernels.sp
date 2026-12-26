using System;
using Sharpest.CompilerServices;

public interface ISelector
{
    [ReadOnlyReceiver]
    [return: BorrowedFrom("first", "second")]
    ReadOnlySpan<char> Select(ReadOnlySpan<char> first, ReadOnlySpan<char> second, int which);
}

public readonly struct Selector : ISelector
{
    public ReadOnlySpan<char> Select(ReadOnlySpan<char> a, ReadOnlySpan<char> b, int which)
    {
        if (which == 0) return a;
        if (which == 1) return b;
        return ReadOnlySpan<char>.Empty;
    }
}

public interface IBuffer
{
    [ReadOnlyReceiver, BorrowedFrom("this")]
    ReadOnlySpan<char> View { get; }
}

public class Buffer : IBuffer
{
    public char[] Data;
    [ReadOnlyReceiver]
    public ReadOnlySpan<char> View => Data;
}

public static class BorrowProbe
{
    static ReadOnlySpan<char> Select<T>(in T selector, ReadOnlySpan<char> a, ReadOnlySpan<char> b, int which)
        where T : ISelector => selector.Select(a, b, which);

    static ReadOnlySpan<char> View<T>(in T buffer) where T : IBuffer => buffer.View;

    static int Fold(ReadOnlySpan<char> value)
    {
        int result = value.Length;
        for (int i = 0; i < value.Length; i++) result = (result * 31) ^ (int)value[i];
        return result;
    }

    public static int Choose(ReadOnlySpan<char> a, ReadOnlySpan<char> b, int which, int start)
    {
        Selector selector = new();
        return Fold(Select(in selector, a, b, which).Slice(start));
    }

    public static int Direct(ReadOnlySpan<char> a, ReadOnlySpan<char> b, int which, int start)
    {
        Selector selector = new();
        return Fold(selector.Select(a, b, which).Slice(start));
    }

    public static int Owned(int length, int seed)
    {
        Buffer buffer = new() { Data = new char[length] };
        for (int i = 0; i < length; i++) buffer.Data[i] = (char)((seed + i * 31) & 65535);
        return Fold(View(in buffer));
    }
}
