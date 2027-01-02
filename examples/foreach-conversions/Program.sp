using System;

struct Meters
{
    public long Value;
    public static implicit operator Meters(int value) => new Meters { Value = value };
}

static class Program
{
    public static int Main()
    {
        int[] data = { 257, 258 };
        long wide = 0;
        foreach (long value in data) wide += value;
        Console.WriteLine(wide);

        int lowBytes = 0;
        unchecked
        {
            foreach (byte value in data) lowBytes += value;
        }
        Console.WriteLine(lowBytes);

        long distance = 0;
        foreach (Meters value in data) distance += value.Value;
        Console.WriteLine(distance);
        return 0;
    }
}
