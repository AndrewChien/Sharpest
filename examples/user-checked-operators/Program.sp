interface ICounter<T> where T : ICounter<T>
{
    static abstract T operator +(T left, T right);
    static abstract T operator checked +(T left, T right);
}

readonly record struct Counter(int Value) : ICounter<Counter>
{
    public static Counter operator +(Counter left, Counter right) => new(unchecked(left.Value + right.Value));
    public static Counter operator checked +(Counter left, Counter right) => new(checked(left.Value + right.Value));
    public static Counter operator ++(Counter value) => new(unchecked(value.Value + 1));
    public static Counter operator checked ++(Counter value) => new(checked(value.Value + 1));
    public static explicit operator int(Counter value) => value.Value;
    public static explicit operator checked int(Counter value) => value.Value;
}

static class Program
{
    static T Add<T>(T left, T right) where T : ICounter<T> => checked(left + right);

    public static int Main()
    {
        Counter sum = checked(new Counter(3) + new Counter(4));
        Counter next = new(6);
        checked { next++; }
        Counter? optional = new Counter(6);
        checked { optional++; }
        Counter generic = Add(new Counter(3), new Counter(4));
        int decoded = checked((int)sum);
        if (decoded != 7 || next.Value != 7 || optional.Value.Value != 7 || generic.Value != 7)
            return 1;
        return 0;
    }
}
