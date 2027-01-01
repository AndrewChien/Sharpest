using System;
using Arrays = System.Array;

class Owner
{
    public int Value;
    public Owner(int value) { Value = value; }
}

static class Program
{
    static T[] MakeEmpty<T>() => Array.Empty<T>();

    static int Main()
    {
        int[] values = Arrays.Empty<int>();
        ReadOnlySpan<int> view = values;
        if (view.Length != 0 || view.IndexOf(7) != -1) return 1;

        Owner[] owners = MakeEmpty<Owner>();
        foreach (Owner item in owners) return 2;

        Func<int[]> make = Array.Empty<int>;
        int[] another = make();
        int[] moved = another;
        return owners.Length == 0 && moved.Length == 0 ? 0 : 3;
    }
}
