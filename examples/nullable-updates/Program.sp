enum Bits : byte { None = 0, One = 1, Seven = 7 }

class Counter
{
    public int? Value;
    public int? Number { get; set; }

    public ref int? Slot(ref int calls)
    {
        calls++;
        return ref Value;
    }
}

static class Program
{
    static int Index(ref int calls)
    {
        calls++;
        return 0;
    }

    static int? Replace(ref int? value)
    {
        value = 99;
        return 4;
    }

    static bool Output(out int value)
    {
        value = 7;
        return true;
    }

    static int Main()
    {
        byte? count = 255;
        byte? previous = count++;
        if (previous != 255 || count != 0) return 1;

        int? total = 3;
        int? result = total += Replace(ref total);
        if (total != 7 || result != 7) return 2;

        int? missing = null;
        missing++;
        missing /= 0;
        if (missing is not null) return 3;

        bool? enabled = null;
        enabled &= Output(out int output);
        if (output != 7 || enabled is not null) return 4;
        enabled &= false;
        if (enabled != false) return 5;

        int calls = 0;
        int?[] values = new int?[] { 3 };
        int? old = values[Index(ref calls)]++;
        values[Index(ref calls)] += 4;
        if (calls != 2 || old != 3 || values[0] != 8) return 6;

        Counter counter = new Counter { Value = 3, Number = 6 };
        counter.Slot(ref calls) += 4;
        int? number = ++counter.Number;
        if (calls != 3 || counter.Value != 7 || number != 7) return 7;

        Bits? flags = Bits.None;
        flags--;
        flags &= Bits.Seven;
        if (flags != Bits.Seven) return 8;
        flags += null;
        if (flags is not null) return 9;
        return 0;
    }
}
