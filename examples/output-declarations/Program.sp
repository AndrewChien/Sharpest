using System.Collections.Generic;

class Item { public int Value; }

static class Program
{
    static bool TryBuild(int count, out List<Item> values)
    {
        values = new(count);
        for (int i = 0; i < count; i++) values.Add(new() { Value = i + 1 });
        return count != 0;
    }

    static void Number(out int value) { value = 7; }

    public static int Main()
    {
        if (!TryBuild(3, out var values)) return 1;
        int sum = 0;
        foreach (var item in values) sum += item.Value;
        if (sum != 6) return 2;
        Number(out int number);
        if (number != 7) return 3;
        Number(out _);
        TryBuild(2, out var _);
        return 0;
    }
}
