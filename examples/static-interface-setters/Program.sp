interface IThreshold
{
    static abstract int Value { get; set; }
}

struct Threshold : IThreshold
{
    public static int Value
    {
        get => 3;
        set
        {
            if (value != 7)
            {
                int zero = 0;
                _ = 1 / zero;
            }
            value = 99;
        }
    }
}

struct Pipeline<C> where C : IThreshold
{
    public int Apply<T>(T ignored) => C.Value += 4;
}

static class Program
{
    static int Assign<C>(int value) where C : IThreshold => C.Value = value;

    static int Main()
    {
        if (Assign<Threshold>(7) != 7)
            return 1;

        Pipeline<Threshold> pipeline = new();
        int result = pipeline.Apply(false);
        return result == 7 && Threshold.Value == 3 ? 0 : 1;
    }
}
