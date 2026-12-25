using System;

namespace Sharpest.Text
{
    public static class Utf16Parser
    {
        // Invariant NumberStyles.Integer semantics, including trailing NULs.
        public static bool TryParseInt32(ReadOnlySpan<char> data, out int value)
        {
            value=0;
            int index=0;
            while (index<data.Length && IsIntegerWhiteSpace(data[index])) index++;
            if (index==data.Length) return false;
            bool negative=false;
            if (data[index]=='+' || data[index]=='-')
            {
                negative=data[index]=='-';
                index++;
            }
            int digits=index;
            int limit=negative ? -2147483648 : -2147483647;
            int number=0;
            for (;index<data.Length;index++)
            {
                int digit=data[index]-'0';
                if (digit<0 || digit>9) break;
                if (number< -214748364) return false;
                number*=10;
                if (number<limit+digit) return false;
                number-=digit;
            }
            if (digits==index) return false;
            while (index<data.Length && IsIntegerWhiteSpace(data[index])) index++;
            while (index<data.Length && data[index]=='\0') index++;
            if (index!=data.Length) return false;
            value=negative ? number : -number;
            return true;
        }

        private static bool IsIntegerWhiteSpace(char value) => value==' ' || value>='\t' && value<='\r';
    }
}
