delegate int Read(params int[] values);

struct Total
{
    public int Value;
    public Total(params int[] values)
    {
        Value = 0;
        foreach (int value in values) Value += value;
    }
}

static class Program
{
    static int Sum(params int[] values)
    {
        int result = 0;
        foreach (int value in values) result += value;
        return result;
    }

    static int Add(int seed = 7, params int[] values) => seed + Sum(values);
    static T First<T>(params T[] values) where T : unmanaged => values[0];
    static int[] Pack(params int[] values) => values;

    static int Main()
    {
        if (Sum() != 0 || Sum(1, 2, 4) != 7) return 1;
        int[] values = [1, 2, 4];
        if (Sum(values) != 7) return 2;
        if (Sum(values: [1, 2, 4]) != 7 || Add() != 7) return 3;
        if (First(7, 1L) != 7 || First([7, 1L]) != 7) return 4;
        Read read = Sum;
        var natural = (params int[] items) => Sum(items);
        if (read(1, 2, 4) != 7 || natural(1, 2, 4) != 7) return 5;
        Total total = new(1, 2, 4);
        int[] packed = Pack(total.Value, Add(3, 1, 3));
        return packed[0] == 7 && packed[1] == 7 ? 0 : 6;
    }
}
