using System;

static class Program
{
    static int Main()
    {
        uint[] readings = { 0u, 2147483648u, uint.MaxValue };
        ReadOnlySpan<uint> data = readings;
        uint peak = 0;
        for (int i = 0; i < data.Length; i++)
            peak = Math.Max(peak, data[i]);

        var (quotient, remainder) = Math.DivRem(peak, 3u);
        string report = $"{peak}:{quotient}:{remainder}";
        return report == "4294967295:1431655765:0" ? 0 : 1;
    }
}
