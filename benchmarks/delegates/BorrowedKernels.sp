using System;
using System.Runtime.CompilerServices;
using Sharpest.CompilerServices;

[return:BorrowedFrom("input")]
delegate ReadOnlySpan<int> View(ReadOnlySpan<int> input);

static class Kernels
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static ReadOnlySpan<int> First(ReadOnlySpan<int> input) => input.Slice(0, 1);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static ReadOnlySpan<int> Tail(ReadOnlySpan<int> input) => input.Slice(1);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static ReadOnlySpan<int> Apply(View callback, ReadOnlySpan<int> input) => callback(input);

    public static int Select(int selector, int index)
    {
        ReadOnlySpan<int> input = [3, 7, 11, 13];
        View callback = selector == 0 ? First : Tail;
        var selected = Apply(callback, input);
        if (index < 0 || index >= selected.Length) return -1;
        return selected[index];
    }
}
