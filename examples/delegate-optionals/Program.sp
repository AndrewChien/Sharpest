using System;
using Sharpest.CompilerServices;

delegate T Choose<T>(T value, bool keep = true, T fallback = default(T)) where T : unmanaged;

[return: BorrowedFrom("input")]
delegate ReadOnlySpan<int> Window(ReadOnlySpan<int> input, int start = 1);

static class Program
{
    static T Pick<T>(T input, bool enabled, T other) where T : unmanaged => enabled ? input : other;

    static int Main()
    {
        Choose<int> choose = Pick;
        if (choose(7) != 7 || choose(7, keep: false) != 0) return 1;

        Span<int> values = stackalloc int[] { 3, 7 };
        Window window = static (input, start) => input.Slice(start);
        return window(values)[0] == 7 ? 0 : 2;
    }
}
