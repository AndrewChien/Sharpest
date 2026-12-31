using System;

static class Program
{
    static ReadOnlySpan<int> Choose(ReadOnlySpan<int> first, ReadOnlySpan<int> second, int key)
        => key switch { 0 => first, _ => second };

    static int Main()
    {
        int[] first = [3, 4];
        int[] second = [7, 8];
        var selected = Choose(first, second, 1);
        if (selected[0] != 7) return 1;

        var writable = (true, 1) switch
        {
            (true, 1) => second.AsSpan(),
            _ => first.AsSpan()
        };
        writable[0] = 9;
        int value = writable[0];
        // After the final view use, both owners can be accessed again.
        first[0] = 1;
        return value == 9 && second[0] == 9 && first[0] == 1 ? 0 : 2;
    }
}
