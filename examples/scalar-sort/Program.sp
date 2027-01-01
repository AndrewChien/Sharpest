using System;
using System.Collections.Generic;

static class Program
{
    static void Order<T>(Span<T> values) where T : unmanaged
    {
        values.Sort();
    }

    static int Main()
    {
        Span<int> keys = stackalloc int[] { 99, 7, 1, 3, 88 };
        Order(keys[1..^1]);
        if (keys[0] != 99 || keys[1] != 1 || keys[2] != 3 || keys[3] != 7 || keys[4] != 88) return 1;
        if (keys[1..^1].BinarySearch(3) != 1) return 2;

        List<byte> packet = new(8) { 255, 0, 128 };
        packet.Sort();
        if (packet[0] != 0 || packet[1] != 128 || packet[2] != 255 || packet.Capacity != 8) return 3;

        Span<double> values = stackalloc double[] { 1, double.NaN, 0.0, double.NegativeInfinity, -0.0 };
        values.Sort();
        if (!double.IsNaN(values[0]) || values[1] != double.NegativeInfinity || values[2] != 0 || values[3] != 0 || values[4] != 1) return 4;
        return 0;
    }
}
