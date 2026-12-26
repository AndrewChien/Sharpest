using System;
using Sharpest.Text;
using TinyCsvParser.Native;

public static class OrdinalConversions
{
    public static int Convert(ReadOnlySpan<char> data, ReadOnlySpan<char> truth,
        ReadOnlySpan<char> falsehood, int mode, out int value)
    {
        var converter=new OrdinalBoolConverter(truth,falsehood);
        value=0;
        if(mode==0)
        {
            bool parsed;
            bool success=converter.TryConvert(data,out parsed);
            value=parsed?1:0;
            return success?1:0;
        }
        if(mode==1)
        {
            bool? parsed;
            if(!converter.TryConvertNullable(data,out parsed)) return 0;
            if(parsed is null) return 1;
            value=parsed.Value?1:0;
            return 2;
        }
        return -1;
    }

    public static int Buffer(int length,int mode)
    {
        if(length<0) return -1;
        char[] input=new char[length];
        for(int i=0;i<length;i++) input[i]=' ';
        int value;
        return Convert(input,ReadOnlySpan<char>.Empty,ReadOnlySpan<char>.Empty,mode,out value);
    }
}
