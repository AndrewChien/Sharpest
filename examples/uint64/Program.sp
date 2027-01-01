using System;

static class Program
{
    static int Main()
    {
        ulong start = ulong.MaxValue - 4UL;
        ulong finish = 2UL;
        ulong elapsed = unchecked(finish - start);
        if (elapsed != 7UL) return 1;

        ulong[] readings = { 0UL, 9223372036854775808UL, ulong.MaxValue };
        ReadOnlySpan<ulong> data = readings;
        ulong peak = 0;
        for (int i = 0; i < data.Length; i++)
            peak = Math.Max(peak, data[i]);

        var (quotient, remainder) = Math.DivRem(peak, 3UL);
        string report = $"{peak}:{quotient}:{remainder}";
        return report == "18446744073709551615:6148914691236517205:0" ? 0 : 2;
    }
}
