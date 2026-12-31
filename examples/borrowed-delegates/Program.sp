using System;
using Sharpest.CompilerServices;

[return:BorrowedFrom("input")]
delegate ReadOnlySpan<T> View<T>(ReadOnlySpan<T> input) where T : unmanaged;

[return:BorrowedFrom("value")]
delegate ref int Reference(ref int value);

static class Program
{
    static ReadOnlySpan<T> Tail<T>(ReadOnlySpan<T> input) where T : unmanaged => input.Slice(1);

    static int Main()
    {
        int[] values = [3, 7];
        View<int> read = Tail;
        var selected = read(values);
        if (selected[0] != 7) return 1;

        int item = 1;
        Reference identity = static (ref int value) => ref value;
        identity(ref item) = 7;
        // The last use of selected has ended its borrow of values.
        values[0] = item;
        return values[0] == 7 ? 0 : 2;
    }
}
