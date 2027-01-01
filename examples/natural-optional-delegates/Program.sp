sealed class Leaf
{
    public int Value;
}

static class Program
{
    static T Keep<T>(T value) => value;
    static T Read<T>(T value = default(T)) where T : unmanaged => value;

    public static int Main()
    {
        var advance = Keep((ref int item, int increment = 4) => item += increment);
        int value = 3;
        if (advance(ref value) != 7 || value != 7)
            return 1;

        var sum = static (int first = 3, int second = 4) => first + second;
        if (sum(arg2: 4) != 7)
            return 2;

        var read = Read<int>;
        if (read() != 0)
            return 3;

        var create = (out Leaf item, int initial = 7) => { item = new() { Value = initial }; };
        create(out Leaf leaf);
        return leaf.Value == 7 ? 0 : 4;
    }
}
