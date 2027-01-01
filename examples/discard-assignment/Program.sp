using System;

class Leaf
{
    public int Value;
}

static class Program
{
    static Leaf Make(int value) => new Leaf { Value = value };
    static int Mark(ref int trace, int digit) { trace = trace * 10 + digit; return digit; }
    static int Sum(int left, int right) => left + right;
    static Span<int> Pass(Span<int> data) => _ = data;

    static int ExistingName(int _)
    {
        _ = 7;
        return _;
    }

    static int Main()
    {
        int trace = 0;
        _ = Sum(_ = Mark(ref trace, 3), _ = Mark(ref trace, 4));
        if (trace != 34) return 1;

        Leaf removed = Make(1);
        _ = removed;

        Leaf retained = Make(2);
        _ = (retained = Make(7));
        if (retained.Value != 7) return 2;

        (Leaf child, int tag)[] data = new (Leaf, int)[] { (Make(3), 0) };
        _ = ((Leaf item, int code)[])data;

        int[] numbers = { 1 };
        Span<int> view = (_ = Pass(numbers));
        view[0] = ExistingName(0);
        return numbers[0] == 7 ? 0 : 3;
    }
}
