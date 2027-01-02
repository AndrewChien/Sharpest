namespace Sharpest.Native;

public static class Api
{
    public static long Accumulate(in long input, ref long total, out long previous)
    {
        previous = total;
        total += input;
        return total;
    }

    public static long Shared(in long first, in long second) => first + second;
}
