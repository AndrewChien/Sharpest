using System;
using Sharpest;

readonly record struct Point(int X, int Y);

class Leaf
{
    public int Value;
}

class Branch
{
    public Leaf? Child;
}

readonly struct Maker
{
    public Leaf Fresh => new() { Value = 7 };
}

static class Program
{
    static int Main()
    {
        Point point = new(3, 4);
        if (point is not Point(var x, var y) { X: >0 }) return 1;
        if (x + y != 7) return 2;

        Branch branch = new() { Child = new Leaf { Value = 7 } };
        if (branch is not { Child.Value: var number }) return 3;
        if (number != 7) return 4;

        int sum = point switch
        {
            { X: >0 and var left, Y: var right } when left < 10 => left + right,
            _ => 0
        };
        if (sum != 7) return 5;

        int[] data = { 3, 4 };
        Span<int> view = data;
        switch (view)
        {
            case { Length: 2 }:
                if (view[0] + view[1] != 7) return 6;
                break;
            default:
                return 7;
        }

        Option<Leaf> item = Option<Leaf>.Some(new Leaf { Value = 7 });
        if (item is not { IsSome: true, Value: { Value: var payload } }) return 8;
        if (payload != 7 || !item.IsSome) return 9;

        Maker maker = new();
        return maker is { Fresh.Value: 7 } ? 0 : 10;
    }
}
