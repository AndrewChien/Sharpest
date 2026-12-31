using System;

class Leaf
{
    public int Value;
}

static class Program
{
    static Leaf Make(int value) => new Leaf { Value = value };

    static int Main()
    {
        int left = 3;
        int right = 4;
        (left, right) = (right, left);
        if (left != 4 || right != 3) return 1;

        var result = ((left, right) = (7, 9));
        left = 0;
        if (result.left != 7 || result.right != 9) return 2;

        int[] values = { 3, 4 };
        Span<int> view = values;
        (view[0], view[1]) = (view[1], view[0]);
        if (view[0] != 4 || view[1] != 3) return 3;

        int tag = 0;
        ((left, right), tag) = ((3, 4), 7);
        if (left + right != tag) return 4;

        Leaf first = Make(3);
        Leaf second = Make(4);
        (first, second) = (second, first);
        if (first.Value != 4 || second.Value != 3) return 5;

        (first, _) = (Make(7), Make(9));
        if (first.Value != 7) return 6;
        return 0;
    }
}
