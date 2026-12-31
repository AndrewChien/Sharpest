interface IAddition<T> where T : struct, IAddition<T>
{
    static abstract T operator +(T left, T right);
}

readonly record struct Distance(int Value) : IAddition<Distance>
{
    public static Distance operator +(Distance left, Distance right)
        => new(left.Value + right.Value);

    public static Distance operator -(Distance value) => new(-value.Value);
}

static class Program
{
    static T? Add<T>(T? left, T? right) where T : struct, IAddition<T>
        => left + right;

    static int Main()
    {
        Distance? first = new Distance(3);
        Distance? second = new Distance(4);
        Distance? sum = Add(first, second);
        Distance? reversed = -first;
        Distance? missing = Add<Distance>(first, null);
        return sum.Value.Value == 7 && reversed.Value.Value == -3 && !missing.HasValue ? 0 : 1;
    }
}
