using System;
using System.Runtime.CompilerServices;

public static class Api
{
    static T Identity<T>(T value) => value;
    [MethodImpl(MethodImplOptions.NoInlining)]
    static T Choose<T>(T first, T second, bool takeFirst) => takeFirst ? first : second;
    static T First<T>(ReadOnlySpan<T> values) where T : unmanaged => values[0];
    static void Swap<T>(ref T left, ref T right)
    {
        T temporary = left;
        left = right;
        right = temporary;
    }
    public static int Keep(int value) => Identity(value);
    public static int Pick(int first, int second, int selector) => Choose(first, second, selector != 0);
    public static int Swapped(int first, int second)
    {
        Swap(ref first, ref second);
        return unchecked((first << 16) ^ second);
    }
    public static int HeadByte(ReadOnlySpan<byte> values) => values.Length == 0 ? 0 : First(values);
    public static int HeadChar(ReadOnlySpan<char> values) => values.Length == 0 ? 0 : First(values);
}
