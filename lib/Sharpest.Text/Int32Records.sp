using System;

namespace Sharpest.Text
{
    public static class Int32Records
    {
        // UTF-8 label TAB signed decimal Int32, separated by LF or CRLF.
        // Failure has no partial aggregate; errorOffset is the bad record's start.
        public static bool TrySum(ReadOnlySpan<byte> data, out int sum, out int count, out int errorOffset)
        {
            sum=0;
            count=0;
            errorOffset=-1;
            int total=0;
            int records=0;
            int offset=0;
            while (offset<data.Length)
            {
                int start=offset;
                while (offset<data.Length && data[offset]!=10) offset++;
                int end=offset;
                if (offset<data.Length && end>start && data[end-1]==13) end--;
                var line=data.Slice(start,end-start);
                int separator=0;
                while (separator<line.Length && line[separator]!=9)
                {
                    if (line[separator]==0 || line[separator]==13) break;
                    separator++;
                }
                if (separator==0 || separator==line.Length || line[separator]!=9)
                {
                    errorOffset=start;
                    return false;
                }
                int runes,badByte;
                if (!Sharpest.Text.Utf8.TryCountRunes(line.Slice(0,separator),out runes,out badByte))
                {
                    errorOffset=start;
                    return false;
                }
                int value;
                if (!Sharpest.Text.Utf8Parser.TryParseInt32(line.Slice(separator+1),out value))
                {
                    errorOffset=start;
                    return false;
                }
                if (value>0 && total>2147483647-value || value<0 && total< -2147483648-value)
                {
                    errorOffset=start;
                    return false;
                }
                total+=value;
                records++;
                // Avoid incrementing Int32.MaxValue for a final unterminated line.
                if (offset==data.Length) break;
                offset++;
            }
            sum=total;
            count=records;
            return true;
        }
    }
}
