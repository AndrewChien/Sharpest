using System;

public class Item
{
    public int Value;
}

public static class Algorithms
{
    public static void Swap<T>(ref T left, ref T right)
    {
        T temporary = left;
        left = right;
        right = temporary;
    }

    public static T Replace<T>(ref T target, T value)
    {
        T previous = target;
        target = value;
        return previous;
    }

    public static void Reverse<T>(Span<T> values) where T : unmanaged
    {
        int left = 0;
        int right = values.Length - 1;
        while (left < right)
        {
            T temporary = values[left];
            values[left] = values[right];
            values[right] = temporary;
            left++;
            right--;
        }
    }
}

public static class Program
{
    public static int Main()
    {
        Item first = new() { Value = 3 };
        Item second = new() { Value = 7 };
        Algorithms.Swap(ref first, ref second);
        Item old = Algorithms.Replace(ref first, new Item { Value = 11 });
        if (old.Value != 7 || first.Value != 11 || second.Value != 3) return 1;

        int[] numbers = { 1, 2, 3, 4 };
        Algorithms.Reverse<int>(numbers);
        if (numbers[0] != 4 || numbers[3] != 1) return 2;
        byte[] bytes = { 0, 255 };
        Algorithms.Reverse<byte>(bytes);
        return bytes[0] == 255 && bytes[1] == 0 ? 0 : 3;
    }
}
