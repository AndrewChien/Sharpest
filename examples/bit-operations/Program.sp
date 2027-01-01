using System;
using System.Numerics;

static class Program
{
    static int Main()
    {
        uint occupied = 0x94u; // Bits 2, 4 and 7 are set.
        if (BitOperations.PopCount(occupied) != 3) return 1;
        if (BitOperations.LeadingZeroCount(occupied) != 24) return 2;
        if (BitOperations.TrailingZeroCount(occupied) != 2) return 3;

        int indexSum = 0;
        while (occupied != 0)
        {
            indexSum += BitOperations.TrailingZeroCount(occupied);
            occupied &= occupied - 1;
        }
        if (indexSum != 13 || BitOperations.TrailingZeroCount(occupied) != 32) return 4;

        nuint capacity = BitOperations.RoundUpToPowerOf2((nuint)33);
        if (capacity != 64 || !BitOperations.IsPow2(capacity) || BitOperations.Log2(capacity) != 6) return 5;
        if (BitOperations.RoundUpToPowerOf2(uint.MaxValue) != 0) return 6;
        if (BitOperations.RotateLeft(1u, -1) != 0x80000000u) return 7;
        if (BitOperations.RotateRight(1UL, 64) != 1UL) return 8;
        if (BitOperations.IsPow2(int.MinValue) || BitOperations.TrailingZeroCount(long.MinValue) != 63) return 9;

        Func<uint, int> count = BitOperations.PopCount;
        ReadOnlySpan<int> counts = [count(127u), BitOperations.PopCount(ulong.MaxValue)];
        return counts[0] == 7 && counts[1] == 64 ? 0 : 10;
    }
}
