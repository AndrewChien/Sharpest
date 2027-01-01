using System;

readonly ref struct Window
{
    public readonly ReadOnlySpan<int> Values;

    public Window(ReadOnlySpan<int> values)
    {
        Values = values;
    }
}

static class Program
{
    static T Peek<T>(in T value) where T : unmanaged
    {
        scoped ref readonly T alias = ref value;
        return alias;
    }

    static int Main()
    {
        int count = 3;
        for (scoped ref int current = ref count; current < 7; current++) { }
        if (count != 7) return 1;

        scoped Span<int> scratch = stackalloc int[] { 3, 4 };
        scoped ref int first = ref scratch[0];
        first += 4;
        if (Peek(in first) != 7) return 2;

        scoped ReadOnlySpan<int> view = scratch;
        scoped var copy = view;
        scoped Window window = new(copy);
        return window.Values[0] == 7 && window.Values[1] == 4 ? 0 : 3;
    }
}
