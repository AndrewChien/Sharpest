using System;
using System.Collections.Generic;

static class Program
{
    static int Main()
    {
        ReadOnlySpan<int> keys = [1, 3, 7, 9];
        if (keys.BinarySearch(comparable: 3) != 1) return 1;

        int result = keys.BinarySearch(5);
        if (result >= 0 || ~result != 2) return 2;
        if (keys[2..].BinarySearch(9) != 1) return 3;

        List<int> list = new(8) { 1, 3, 7 };
        list.RemoveAt(2);
        if (list.BinarySearch(item: 7) != ~2) return 4;

        Span<byte> packet = stackalloc byte[] { 0, 128, 255 };
        if (packet.BinarySearch((byte)255) != 2) return 5;

        ReadOnlySpan<double> ordered = [double.NaN, double.NegativeInfinity, -0.0, double.PositiveInfinity];
        if (ordered.BinarySearch(double.NaN) != 0) return 6;
        return ordered.BinarySearch(0.0) == 2 ? 0 : 7;
    }
}
