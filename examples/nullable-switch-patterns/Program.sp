class Leaf
{
    public int Value;
}

static class Program
{
    static int Classify(int? value) => value switch
    {
        null => 0,
        <= 0 => 1,
        > 0 and var number when number < 10 => number,
        _ => 2
    };

    static int Flag(bool? value) => value switch
    {
        true => 1,
        false => 2,
        null => 3
    };

    static bool IsNegative(in Leaf value) => value.Value < 0;

    static Leaf Extract(Leaf? value) => value switch
    {
        Leaf and var observed when IsNegative(in observed) => observed,
        Leaf and var taken => taken,
        null => new() { Value = 0 }
    };

    static int Main()
    {
        Leaf? value = new Leaf { Value = 7 };
        Leaf moved = Extract(value);
        if (moved.Value != 7 || Classify(7) != 7) return 1;
        if (Classify(null) != 0 || Classify(-1) != 1 || Classify(10) != 2) return 2;
        return Flag(true) == 1 && Flag(false) == 2 && Flag(null) == 3 ? 0 : 3;
    }
}
