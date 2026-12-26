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

        // Default TinyCsvParser bool tokens are exact, ordinal and case-insensitive.
        // Unlike bool.TryParse, this does not trim whitespace or trailing NULs.
        public static bool TryParseBoolean(ReadOnlySpan<char> data, out bool value)
        {
            value=false;
            if(data.Length==4 && (data[0]|32)=='t' && (data[1]|32)=='r' &&
                (data[2]|32)=='u' && (data[3]|32)=='e')
            {
                value=true;
                return true;
            }
            return data.Length==5 && (data[0]|32)=='f' && (data[1]|32)=='a' &&
                (data[2]|32)=='l' && (data[3]|32)=='s' && (data[4]|32)=='e';
        }

        public static bool TryParseNullableBoolean(ReadOnlySpan<char> data, out bool? value)
        {
            value=null;
            if(IsFieldWhiteSpace(data)) return true;
            bool parsed;
            if(!TryParseBoolean(data,out parsed)) return false;
            value=parsed;
            return true;
        }

        public static bool TryParseNullableInt32(ReadOnlySpan<char> data, out int? value)
        {
            value=null;
            if(IsFieldWhiteSpace(data)) return true;
            int parsed;
            if(!TryParseInt32(data,out parsed)) return false;
            value=parsed;
            return true;
        }

        // Configured ordinal tokens preserve every UTF-16 code unit. True wins ties.
        public static bool TryParseBooleanOrdinal(ReadOnlySpan<char> data,
            ReadOnlySpan<char> trueValue, ReadOnlySpan<char> falseValue, out bool value)
        {
            value=false;
            return !IsFieldWhiteSpace(data) && TryParseBooleanOrdinalCore(data,trueValue,falseValue,out value);
        }

        private static bool TryParseBooleanOrdinalCore(ReadOnlySpan<char> data,
            ReadOnlySpan<char> trueValue, ReadOnlySpan<char> falseValue, out bool value)
        {
            value=false;
            if(EqualsOrdinal(data,trueValue))
            {
                value=true;
                return true;
            }
            return EqualsOrdinal(data,falseValue);
        }

        public static bool TryParseNullableBooleanOrdinal(ReadOnlySpan<char> data,
            ReadOnlySpan<char> trueValue, ReadOnlySpan<char> falseValue, out bool? value)
        {
            value=null;
            if(IsFieldWhiteSpace(data)) return true;
            bool parsed;
            if(!TryParseBooleanOrdinalCore(data,trueValue,falseValue,out parsed)) return false;
            value=parsed;
            return true;
        }

        private static bool EqualsOrdinal(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
        {
            if(left.Length!=right.Length) return false;
            for(int i=0;i<left.Length;i++) if(left[i]!=right[i]) return false;
            return true;
        }

        private static bool IsFieldWhiteSpace(ReadOnlySpan<char> data)
        {
            for(int i=0;i<data.Length;i++)
            {
                char value=data[i];
                if(!(value>='\t' && value<='\r' || value==' ' || value==(char)0x85 || value==(char)0xa0 ||
                    value==(char)0x1680 || value>=(char)0x2000 && value<=(char)0x200a ||
                    value==(char)0x2028 || value==(char)0x2029 || value==(char)0x202f ||
                    value==(char)0x205f || value==(char)0x3000)) return false;
            }
            return true;
        }
    }
}
