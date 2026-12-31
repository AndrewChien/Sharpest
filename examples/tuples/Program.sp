class Leaf
{
    public int Value;
}

static class Program
{
    static (T Value, int Tag) Wrap<T>(T value, int tag) => (value, tag);

    static (Leaf Child, int Tag) MakeOwned()
    {
        return (new Leaf { Value = 3 }, 4);
    }

    static int Main()
    {
        var source = (X: (byte)3, Y: (char)4);
        (int Left, int Right) renamed = source;
        renamed.Left = 9;
        if (source.X + source.Y != 7 || renamed.Right != 4) return 1;

        var point = (Position: (X: 3, Y: 4), Tag: 7);
        var ((x, y), tag) = point;
        if (x + y != 7 || tag != 7) return 2;

        (int? missing, int number) = (null, 7);
        if (missing is not null || number != 7) return 3;

        var owner = MakeOwned();
        (Leaf Value, int Code) moved = owner;
        var (child, code) = moved;
        if (child.Value + code != 7) return 4;

        var (_, onlyTag) = MakeOwned();
        if (onlyTag != 4) return 5;

        var generic = Wrap(new Leaf { Value = 7 }, 4);
        if (generic.Value.Value != 7 || generic.Tag != 4) return 6;

        (int A, int B)[] values = new (int A, int B)[] { (3, 4), (7, 0) };
        if (values[0].A + values[0].B != values[1].A) return 7;

        (int A, int B)? optional = (3, 4);
        if ((optional?.A ?? 0) + (optional?.B ?? 0) != 7) return 8;
        return 0;
    }
}
