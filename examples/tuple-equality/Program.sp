using System;

static class Program
{
    static int Mark(ref int calls, int value)
    {
        calls = calls * 10 + value;
        return value;
    }

    static (string Text, int Code) Owned() => ($"{3}", 4);

    static int Main()
    {
        var first = (X: (byte)3, Y: (char)4);
        var second = (Left: 3, Right: 4);
        if (first != second) return 1;
        if (((3, 4), true) == ((3, 5), true)) return 2;

        int calls = 0;
        bool same = (Mark(ref calls, 1), Mark(ref calls, 2)) ==
                    (Mark(ref calls, 3), Mark(ref calls, 4));
        if (same || calls != 1234) return 3;

        var snapshot = (3, 4);
        same = snapshot == (snapshot = (7, 4));
        if (same || snapshot.Item1 != 7) return 4;

        (int, int)? missing = null;
        (int, int)? present = (3, 4);
        if (missing == present || present != (3, 4)) return 5;

        var text = Owned();
        if (text != ("3", 4) || text.Text != "3") return 6;

        (string Text, int Code)? left = Owned();
        (string Text, int Code)? right = Owned();
        if (left != right || !left.HasValue || (left?.Code ?? 0) != 4) return 7;
        return 0;
    }
}
