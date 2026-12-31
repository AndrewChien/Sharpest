enum Bits : byte { None = 0, One = 1, Three = 3, Seven = 7 }

static class Program
{
    static int? Next(ref int calls, int digit, int? value)
    {
        calls = calls * 10 + digit;
        return value;
    }

    static int? Replace(ref int? value)
    {
        value = 9;
        return 4;
    }

    static int Main()
    {
        byte? count = 3;
        char? delta = (char)4;
        int? total = count + delta;
        if (total != 7 || !(total < 9)) return 1;

        int calls = 0;
        int? missing = Next(ref calls, 1, null) + Next(ref calls, 2, 7);
        if (calls != 12 || missing is not null) return 2;

        int? original = 3;
        int? snapshot = original + Replace(ref original);
        if (snapshot != 7 || original != 9) return 3;

        int? zero = 0;
        if ((missing / zero) is not null) return 4;
        if (missing < total || missing >= total) return 5;

        bool? unknown = null;
        bool? disabled = unknown & false;
        bool? enabled = unknown | true;
        if (disabled != false || enabled != true || (unknown ^ true) is not null) return 6;

        Bits? flags = Bits.Three;
        Bits? combined = flags | Bits.Seven;
        byte? distance = combined - flags;
        if (distance != 4 || ((~flags) & flags) != Bits.None) return 7;

        int[]? values = new int[] { 3, 4 };
        int? projected = values?.Length + 5;
        if (projected != 7) return 8;
        return 0;
    }
}
