using System;
using System.Collections.Generic;

readonly record struct Row(int Key);
readonly record struct Box<T>(T Value);

static class Program
{
    static bool Same<T>(T left, T right) where T : unmanaged, IEquatable<T>
        => left.Equals(right);

    static Box<T> Make<T>(T value) => new(value);

    static int Main()
    {
        Row[] rows = { new(7), new(1), new(7) };
        if (Array.IndexOf(rows, new Row(7), 1) != 2) return 1;
        if (Array.LastIndexOf(rows, new Row(7), 1) != 0) return 2;

        ReadOnlySpan<Row> view = rows;
        if (!view.Contains(new Row(1)) || !view.SequenceEqual(view)) return 3;

        List<Row> list = new(3) { new(7), new(1), new(7) };
        if (!list.Remove(new Row(7)) || list.Count != 2 || list[0].Key != 1) return 4;

        Box<int> left = Make(7), right = Make(7);
        return Same(left, right) && Same(new Row(7), new Row(7)) ? 0 : 5;
    }
}
