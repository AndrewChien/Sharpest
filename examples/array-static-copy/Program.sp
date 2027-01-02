using System;

static class Program
{
    static void Transfer<T>(in T[] source, ref T[] destination) where T : unmanaged
    {
        Array.Copy(source, destination, source.Length);
    }

    static int Main()
    {
        int[] source = { 1, 2, 7, 9 };
        int[] destination = { 8, 8, 8, 8, 8 };
        Array.Copy(source, 1, destination, 2, 2);
        if (destination[0] != 8 || destination[2] != 2 || destination[3] != 7 || destination[4] != 8) return 1;

        int[] overlapping = { 1, 2, 3, 7 };
        Array.Copy(overlapping, 0, overlapping, 1, 3);
        if (overlapping[0] != 1 || overlapping[1] != 1 || overlapping[2] != 2 || overlapping[3] != 3) return 2;

        Array.Copy(destinationArray: overlapping, sourceArray: overlapping,
            sourceIndex: 1, destinationIndex: 0, length: 3);
        if (overlapping[0] != 1 || overlapping[1] != 2 || overlapping[2] != 3) return 3;

        (int Key, bool Active)[] rows = { (7, true) };
        (int Id, bool Enabled)[] renamed = new (int, bool)[1];
        Array.Copy(rows, renamed, 1);
        if (renamed[0].Id != 7 || !renamed[0].Enabled) return 4;

        short[] small = { 1, 7 };
        short[] output = new short[2];
        Transfer(in small, ref output);

        int[] empty = Array.Empty<int>();
        Array.Copy(empty, empty, 0);
        source[2] = 3;
        return output[1] == 7 && destination[3] == 7 ? 0 : 5;
    }
}
