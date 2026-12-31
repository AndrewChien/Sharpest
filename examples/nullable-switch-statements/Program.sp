class Leaf
{
    public int Value;
}

static class Program
{
    static int Classify(int? value)
    {
        switch (value)
        {
            case null: return 0;
            case <= 0: return 1;
            case > 0 and var number when number < 10: return number;
            default: return 2;
        }
    }

    static int Flag(bool? value)
    {
        switch (value)
        {
            case true: return 1;
            case false: return 2;
            case null: return 3;
        }
    }

    static bool IsNegative(in Leaf value) => value.Value < 0;

    static int Extract(Leaf? value)
    {
        switch (value)
        {
            case Leaf observed when IsNegative(in observed): return 0;
            case not null and var whole: return ((Leaf)whole).Value;
            case null: return 0;
        }
    }

    static int Jump(int? value)
    {
        switch (value)
        {
            case 7: goto case null;
            case null: return 7;
            default: return 0;
        }
    }

    static int Main()
    {
        if (Classify(null) != 0 || Classify(-1) != 1) return 1;
        if (Classify(7) != 7 || Classify(10) != 2) return 2;
        if (Flag(true) != 1 || Flag(false) != 2 || Flag(null) != 3) return 3;
        if (Extract(new Leaf { Value = 7 }) != 7) return 4;
        return Jump(7) == 7 && Jump(null) == 7 ? 0 : 5;
    }
}
