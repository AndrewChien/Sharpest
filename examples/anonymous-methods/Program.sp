using System;

delegate void Create(out Leaf value);

sealed class Leaf
{
    public int Value;
}

static class Program
{
    static T Keep<T>(T value) => value;

    public static int Main()
    {
        const int Target = 7;
        var advance = Keep(delegate(ref int item) { item++; return item; });
        int value = 6;
        if (advance(ref value) != Target || value != Target)
            return 1;

        Create create = delegate(out Leaf item) { item = new() { Value = Target }; };
        create(out Leaf leaf);
        if (leaf.Value != Target)
            return 2;

        Func<Leaf, int> ignore = static delegate { return Target; };
        return ignore(leaf) == Target ? 0 : 3;
    }
}
