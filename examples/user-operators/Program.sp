readonly record struct Distance(int Value)
{
    public static Distance operator +(Distance left, Distance right)
        => new(left.Value + right.Value);

    public static Distance operator -(Distance value) => new(-value.Value);
}

static class Program
{
    static int Main()
    {
        Distance first = new(3);
        Distance second = new(4);
        Distance total = first + second;
        Distance reversed = -first;
        return total.Value == 7 && reversed.Value == -3 ? 0 : 1;
    }
}
