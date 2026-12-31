interface IArithmetic<T> where T : IArithmetic<T>
{
    static abstract T operator +(T left, T right);
    static abstract T operator -(T value);
}

readonly record struct Distance(int Value) : IArithmetic<Distance>
{
    public static Distance operator +(Distance left, Distance right)
        => new(left.Value + right.Value);

    public static Distance operator -(Distance value) => new(-value.Value);
}

static class Program
{
    static T Add<T>(T left, T right) where T : IArithmetic<T> => left + right;
    static T Negate<T>(T value) where T : IArithmetic<T> => -value;

    static int Main()
    {
        Distance total = Add(new Distance(3), new Distance(4));
        return total.Value == 7 && Negate(total).Value == -7 ? 0 : 1;
    }
}
