using M = System.Math;

static class Program
{
    static int Main()
    {
        int quotient = M.DivRem(23, 7, out int remainder);
        var negative = M.DivRem(-23, 7);
        short left = short.MinValue, right = -1;
        var wrapped = M.DivRem(left, right);
        return quotient == 3 && remainder == 2 &&
            negative.Quotient == -3 && negative.Remainder == -2 &&
            wrapped.Quotient == short.MinValue && wrapped.Remainder == 0 ? 0 : 1;
    }
}
