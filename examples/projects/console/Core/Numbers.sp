using System;

namespace Demo
{
    static class Numbers
    {
        public static int Sum(ReadOnlySpan<int> values)
        {
            int result = 0;
            foreach (int value in values) result += value;
            return result;
        }
    }
}
