using System;

readonly ref struct Window
{
    public readonly ReadOnlySpan<int> Values;

    public Window(ReadOnlySpan<int> values, scoped ReadOnlySpan<int> scratch)
    {
        Values = values;
    }
}

delegate int Read(scoped ReadOnlySpan<int> values);

static class Program
{
    static int First(scoped ReadOnlySpan<int> values) => values[0];

    static ReadOnlySpan<int> Select(scoped Span<int> scratch, ReadOnlySpan<int> values)
    {
        scratch[0] = values.Length;
        return values;
    }

    static T Peek<T>(scoped in T value) where T : unmanaged => value;

    static int Main()
    {
        int[] values = [3, 4];
        Span<int> scratch = stackalloc int[] { 0 };
        ReadOnlySpan<int> selected = Select(scratch, values);
        scratch[0] = 9;
        if (selected[0] + selected[1] != 7 || scratch[0] != 9) return 1;

        Window window = new(values, new int[] { 0 });
        if (window.Values[0] + window.Values[1] != 7) return 2;

        Read read = First;
        if (read(new int[] { 7 }) != 7) return 3;
        var advance = (scoped ref int value) => value += 4;
        int input = 3;
        return advance(ref input) == 7 && Peek(in input) == 7 ? 0 : 4;
    }
}
