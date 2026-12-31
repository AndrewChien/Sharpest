interface INext<T> where T : INext<T>
{
    static abstract T operator ++(T value);
}

readonly record struct Count(int Value) : INext<Count>
{
    public static Count operator ++(Count value) => new(value.Value + 1);
    public static Count operator --(Count value) => new(value.Value - 1);
}

class Counter
{
    public int Value;

    public static Counter operator ++(in Counter value)
        => new() { Value = value.Value + 1 };
}

static class Program
{
    static void Advance<T>(ref T value) where T : INext<T>
    {
        value++;
    }

    static int Main()
    {
        Count count = new(3);
        Count old = count++;
        Advance(ref count);
        Count current = --count;
        Count? optional = new Count(6);
        ++optional;
        Counter counter = new() { Value = 3 };
        Counter previous = counter++;
        return old.Value == 3 && current.Value == 4 && optional.Value.Value == 7
            && previous.Value + counter.Value == 7 ? 0 : 1;
    }
}
