using System;
using System.Collections.Generic;
using Sharpest.Collections;

class Leaf
{
    public int Value;
}

static class Program
{
    static (int Left, int Right)[] Numbers() =>
        new (int Left, int Right)[] { (1, 2), (3, 4) };

    static (int Left, int Right)[] Once(ref int calls)
    {
        calls++;
        return Numbers();
    }

    static List<(Leaf Child, int Tag)> Owned() => new(2)
    {
        (new Leaf { Value = 3 }, 4),
        (new Leaf { Value = 5 }, 6)
    };

    static int Read(in Leaf value) => value.Value;
    static int Take(Leaf value) => value.Value;

    static int Main()
    {
        int calls = 0;
        int sum = 0;
        foreach (var (left, right) in Once(ref calls)) sum += left + right;
        if (sum != 10 || calls != 1) return 1;

        var numbers = Numbers();
        ReadOnlySpan<(int Left, int Right)> view = numbers;
        sum = 0;
        foreach ((int left, int right) in view.Slice(1)) sum += left + right;
        if (sum != 7) return 2;

        var nested = new ((int, int), int)[] { ((3, 4), 7) };
        sum = 0;
        foreach (var ((left, right), tag) in nested) sum += left + right + tag;
        if (sum != 14) return 3;

        var items = Owned();
        sum = 0;
        foreach (var (child, tag) in items) sum += Read(in child) + tag;
        if (sum != 18 || items.Count != 2) return 4;

        sum = 0;
        foreach (var (child, tag) in items.IntoIter())
        {
            child.Value++;
            sum += Take(child) + tag;
        }
        if (sum != 20) return 5;

        sum = 0;
        foreach (var (_, tag) in Owned().IntoIter()) sum += tag;
        if (sum != 10) return 6;
        return 0;
    }
}
