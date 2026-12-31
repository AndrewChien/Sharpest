interface IAddition<T> where T : IAddition<T>
{
    static abstract T operator +(T left, T right);
}

readonly record struct Distance(int Value) : IAddition<Distance>
{
    public static Distance operator +(Distance left, Distance right)
        => new(left.Value + right.Value);
}

class Counter
{
    public int Value;

    public static Counter operator +(Counter value, int amount)
        => new() { Value = value.Value + amount };
}

static class Program
{
    static void Add<T>(ref T value, T other) where T : IAddition<T>
    {
        value += other;
    }

    static int Main()
    {
        Distance distance = new(3);
        Add(ref distance, new Distance(4));
        Distance? optional = new Distance(3);
        optional += new Distance(4);
        Counter counter = new() { Value = 3 };
        counter += 4;
        return distance.Value == 7 && optional.Value.Value == 7 && counter.Value == 7 ? 0 : 1;
    }
}
