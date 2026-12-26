using System;
using TinyCsvParser.Native;

public static class InterfaceConversions
{
    public static int Convert(ReadOnlySpan<char> input, int mode, out int value)
    {
        value=0;
        if (mode==0)
        {
            BooleanFieldConverter converter=new();
            bool parsed;
            bool success=CsvFieldConversion.TryConvert<BooleanFieldConverter,bool>(in converter,input,out parsed);
            value=parsed?1:0;
            return success?1:0;
        }
        if (mode==1)
        {
            NullableBooleanFieldConverter converter=new();
            bool? parsed;
            if (!CsvFieldConversion.TryConvert<NullableBooleanFieldConverter,bool?>(in converter,input,out parsed)) return 0;
            if (parsed is null) return 1;
            value=parsed.Value?1:0;
            return 2;
        }
        if (mode==2)
        {
            NullableInt32FieldConverter converter=new();
            int? parsed;
            if (!CsvFieldConversion.TryConvert<NullableInt32FieldConverter,int?>(in converter,input,out parsed)) return 0;
            if (parsed is null) return 1;
            value=parsed.Value;
            return 2;
        }
        return -1;
    }

    public static int Buffer(int length,int mode)
    {
        if (length<0) return -1;
        char[] input=new char[length];
        for (int index=0;index<length;index++) input[index]=' ';
        int value;
        return Convert(input,mode,out value);
    }
}
