using System;

sealed class Leaf
{
    public int Value;

    public Leaf() { Value = 7; }
}

struct Counter
{
    public int Value;

    public Counter() { Value = 7; }
}

struct Factory<T> where T : new()
{
    public T Create() => new T();
}

static class Program
{
    static T Make<T>() where T : new() => new T();
    static T CreateValue<T>() where T : unmanaged => new T();

    public static int Main()
    {
        Leaf leaf = Make<Leaf>();
        if (leaf.Value != 7)
            return 1;

        Counter constructed = CreateValue<Counter>();
        Counter zero = default;
        if (constructed.Value != 7 || zero.Value != 0)
            return 2;

        Factory<Leaf> factory = default;
        Leaf other = factory.Create();
        if (other.Value != 7)
            return 3;

        Func<Counter> create = Make<Counter>;
        return create().Value == 7 ? 0 : 4;
    }
}
