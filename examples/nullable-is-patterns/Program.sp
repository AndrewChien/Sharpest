readonly record struct Error(int Code, int Position);

class Leaf
{
    public int Value;
}

static class Program
{
    static int PositiveOrZero(int? value)
    {
        if (value is not (int number and >0)) return 0;
        return number;
    }

    static int ReadError(Error? error)
    {
        return error is { } detail ? detail.Code + detail.Position : 0;
    }

    static Leaf? Make() => new Leaf { Value = 7 };

    static int ReadTemporary(bool expected)
    {
        if ((Make() is Leaf) == expected && PositiveOrZero(7) is var number)
            return number;
        return 0;
    }

    static int Main()
    {
        int? missing = null;
        int? value = 7;
        if (!(missing is null or >0) || !(missing is not >0)) return 1;
        if (!(value is >0 and var number) || number != 7) return 2;
        if (!(missing is var whole) || whole is not null) return 3;
        if (PositiveOrZero(7) != 7 || PositiveOrZero(null) != 0 || PositiveOrZero(-1) != 0) return 4;
        if (ReadError(new Error(3, 4)) != 7 || ReadError(null) != 0) return 5;
        return ReadTemporary(true) == 7 && ReadTemporary(false) == 0 ? 0 : 6;
    }
}
