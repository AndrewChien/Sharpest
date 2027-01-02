using System;

namespace Demo
{
    static class Api
    {
        public static int Sum(ReadOnlySpan<int> values) => Numbers.Sum(values);
    }
}
