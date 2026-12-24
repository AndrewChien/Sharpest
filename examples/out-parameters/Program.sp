using System.Collections.Generic;

class Item { public int Value; }

static class Program
{
    static bool TryBuild(int count, int failAt, out List<Item> values)
    {
        values = new();
        for (int i = 0; i < count; i++)
        {
            if (i == failAt)
            {
                values = new();
                return false;
            }
            values.Add(new() { Value = i + 1 });
        }
        return true;
    }

    public static int Main()
    {
        List<Item> values;
        if (!TryBuild(3, -1, out values)) return 1;
        int sum = 0;
        foreach (var item in values) sum += item.Value;
        if (sum != 6) return 2;
        if (TryBuild(5, 2, out values)) return 3;
        return values.Count;
    }
}
