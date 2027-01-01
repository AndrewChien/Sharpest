using System;

static class Program
{
    static int Main()
    {
        // These widths come from Sharpest's Windows x64 target.
        if (nint.Size != 8 || nuint.Size != 8) return 1;
        nuint start = nuint.MaxValue - 4;
        nuint end = 2;
        nuint elapsed = unchecked(end - start);
        if (elapsed != 7) return 2;

        nint[] offsets = { -8, 0, 16 };
        ReadOnlySpan<nint> data = offsets;
        nint total = 0;
        for (int i = 0; i < data.Length; i++) total = checked(total + data[i]);
        long signedTotal = total;
        ulong unsignedElapsed = elapsed;
        if (signedTotal != 8L || unsignedElapsed != 7UL) return 3;

        nint minimum = nint.MinValue;
        nuint maximum = nuint.MaxValue;
        string text = $"{minimum}:{maximum}:{elapsed}";
        return text == "-9223372036854775808:18446744073709551615:7" ? 0 : 4;
    }
}
