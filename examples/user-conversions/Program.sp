readonly record struct Distance(int Value)
{
    public static implicit operator Distance(int value) => new(value);

    public static explicit operator int(Distance value) => value.Value;
}

static class Program
{
    static int Main()
    {
        Distance first = 3;
        int? input = 4;
        Distance? second = input;
        int total = (int)first + (int)second.Value;

        int? empty = null;
        Distance? missing = empty;
        return total == 7 && !missing.HasValue ? 0 : 1;
    }
}
