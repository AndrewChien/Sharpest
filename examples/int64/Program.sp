using System;

static class Program
{
    static long Total(ReadOnlySpan<uint> readings)
    {
        long total = 0;
        for (int i = 0; i < readings.Length; i++)
            total = checked(total + readings[i]);
        return total;
    }

    static int Main()
    {
        uint[] readings = { uint.MaxValue, uint.MaxValue, 2u };
        long total = Total(readings);
        var (quotient, remainder) = Math.DivRem(total, 3L);
        string report = $"{total}:{quotient}:{remainder}";
        return report == "8589934592:2863311530:2" ? 0 : 1;
    }
}
