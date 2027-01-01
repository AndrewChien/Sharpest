using System;
using Arrays = System.Array;

class Owner
{
    public int Value;
}

static class Program
{
    static void Flip<T>(ref T[] values, int index, int length)
    {
        Array.Reverse(length: length, array: values, index: index);
    }

    static int Main()
    {
        int[] values = { 1, 2, 3, 7, 9 };
        Arrays.Reverse(values, index: 1, length: 3);
        if (values[0] != 1 || values[1] != 7 || values[3] != 2 || values[4] != 9) return 1;

        Owner[] owners = { new() { Value = 1 }, new() { Value = 7 } };
        Array.Reverse(owners);
        if (owners[0].Value != 7 || owners[1].Value != 1) return 2;
        Flip(ref owners, 0, owners.Length);
        if (owners[0].Value != 1 || owners[1].Value != 7) return 3;

        Array.Reverse(values, values.Length, 0);
        return 0;
    }
}
