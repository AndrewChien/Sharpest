using System;

namespace Sharpest.Text
{
    public static class Utf8Parser
    {
        // Parse the entire ASCII decimal token. Failure always writes zero.
        public static bool TryParseInt32(ReadOnlySpan<byte> data, out int value)
        {
            value=0;
            if (data.Length==0) return false;
            int index=0;
            bool negative=false;
            int first=data[0];
            if (first==43 || first==45)
            {
                negative=first==45;
                index=1;
                if (index==data.Length) return false;
            }

            // Accumulate negatively so the asymmetric Int32 minimum fits.
            int limit=negative ? -2147483648 : -2147483647;
            int number=0;
            for (;index<data.Length;index++)
            {
                int digit=data[index]-48;
                if (digit<0 || digit>9) return false;
                if (number< -214748364) return false;
                number*=10;
                if (number<limit+digit) return false;
                number-=digit;
            }
            value=negative ? number : -number;
            return true;
        }
    }
}
