using System;
using Sharpest.Text;

public static class CsvConversions
{
    // bool: status 1 = value. Nullable: status 1 = null, 2 = value. 0 = failure.
    public static int Convert(ReadOnlySpan<char> input,int mode,out int value)
    {
        value=0;
        if(mode==0)
        {
            bool parsed;
            bool success=Utf16Parser.TryParseBoolean(input,out parsed);
            value=parsed?1:0;
            return success?1:0;
        }
        if(mode==1)
        {
            bool? parsed;
            if(!Utf16Parser.TryParseNullableBoolean(input,out parsed)) return 0;
            if(parsed is null) return 1;
            value=parsed.Value?1:0;
            return 2;
        }
        if(mode==2)
        {
            int? parsed;
            if(!Utf16Parser.TryParseNullableInt32(input,out parsed)) return 0;
            if(parsed is null) return 1;
            value=parsed.Value;
            return 2;
        }
        return -1;
    }

    // Caller allocation control; keep it separate from borrowed conversion.
    public static int Buffer(int length,int mode)
    {
        if(length<0) return -1;
        char[] input=new char[length];
        for(int i=0;i<length;i++) input[i]=' ';
        int value;
        return Convert(input,mode,out value);
    }
}
