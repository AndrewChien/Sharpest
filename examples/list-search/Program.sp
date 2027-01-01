using System.Collections.Generic;

static class Program
{
    static bool HasSeven(in List<int> values) => values.Contains(item: 7);

    public static int Main()
    {
        List<int> numbers = new(40);
        for (int value = 0; value < 17; value++)
            numbers.Add(value * 3);
        if (numbers.IndexOf(item: 42) != 14 || !numbers.Contains(42))
            return 1;

        numbers.RemoveRange(12, 5);
        if (numbers.IndexOf(42) != -1 || numbers.Contains(42))
            return 2;
        numbers.Clear();
        numbers.Add(7);
        if (!HasSeven(in numbers) || numbers.Contains(42) || numbers.Capacity != 40)
            return 3;

        List<byte> bytes = new(20) { 0, 128, 255 };
        List<char> chars = new(20) { '\0', '\uD800', '\uFFFF' };
        List<bool> flags = new(20) { false, false, true };
        return bytes.IndexOf(255) == 2 && bytes.Contains(128)
            && chars.IndexOf('\uFFFF') == 2 && chars.Contains('\uD800')
            && flags.IndexOf(true) == 2 && flags.Contains(false) ? 0 : 4;
    }
}
