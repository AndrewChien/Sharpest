sealed class Leaf
{
    public int Value;
}

static class Program
{
    static T Keep<T>(T value) => value;
    static int Read(in Leaf value) => value.Value;

    public static int Main()
    {
        var advance = Keep((ref int item) => item += 1);
        int value = 6;
        if (advance(arg: ref value) != 7 || value != 7)
            return 1;

        var create = static (out Leaf item) => { item = new() { Value = 7 }; };
        create(out Leaf leaf);
        var read = Read;
        return read(in leaf) == 7 ? 0 : 2;
    }
}
