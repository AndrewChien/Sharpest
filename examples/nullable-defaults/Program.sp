static class Program
{
    static int Count(ref int calls)
    {
        calls++;
        return 3;
    }

    static int Change(ref int? value)
    {
        value = 7;
        return 0;
    }

    static T Read<T>(T? value, T fallback) where T : struct => value.GetValueOrDefault(fallback);

    public static int Main()
    {
        int? present = 7;
        int? missing = null;
        int calls = 0;
        int first = present.GetValueOrDefault(Count(ref calls));
        int second = missing.GetValueOrDefault(defaultValue: Count(ref calls));
        if (first != 7 || second != 3 || calls != 2)
            return 1;

        if (missing.GetValueOrDefault() != 0)
            return 2;

        int? mutable = 0;
        if (mutable.GetValueOrDefault(Change(ref mutable)) != 7)
            return 3;

        return Read<int>(null, 7) == 7 ? 0 : 4;
    }
}
