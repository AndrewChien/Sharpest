using System;

readonly record struct Point(int X, int Y);

static class Program
{
    static ReadOnlySpan<int> Table() => [1, 3, 4, 9];
    static ReadOnlySpan<Point> Points() => [new(3, 4), new(8, 9)];

    static ReadOnlySpan<int> Middle()
    {
        var table = Table();
        return table[1..^1];
    }

    static int Main()
    {
        var values = Middle();
        if (values.Length != 2 || values[0] + values[1] != 7) return 1;

        var points = Points();
        if (points[0].X + points[0].Y != 7) return 2;

        int dynamicValue = 3;
        ReadOnlySpan<int> local = [dynamicValue, 4];
        Span<int> writable = [3, 4];
        writable[0] = 5;
        return local[0] + local[1] == 7 && writable[0] == 5 ? 0 : 3;
    }
}
