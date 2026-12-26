using System;
using Sharpest.Text;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

public static class FieldMappingProbe
{
    // Both paths construct the same two-column row and caller-owned scratch.
    public static int Map(ReadOnlySpan<char> input,int split,int column,int mode,int flags,out int value)
    {
        CsvFieldRange[] ranges={new(0,split,false,false),new(split,input.Length-split,(flags&1)!=0,(flags&2)!=0)};
        CsvRow row=new(input,ranges,CsvOptions.Default,17,23);
        char[] scratch=new char[input.Length];
        if(mode==0)
        {
            CsvFieldMapping<Int32FieldConverter,int> mapping=new(column,new());
            return CsvFieldMapping.TryMap<CsvFieldMapping<Int32FieldConverter,int>,int>(in mapping,row,scratch,out value)?2:0;
        }
        CsvFieldMapping<NullableInt32FieldConverter,int?> optional=new(column,new());
        int? parsed;
        bool success=CsvFieldMapping.TryMap<CsvFieldMapping<NullableInt32FieldConverter,int?>,int?>(in optional,row,scratch,out parsed);
        value=parsed is null?0:parsed.Value;
        return !success?0:parsed is null?1:2;
    }

    public static int Direct(ReadOnlySpan<char> input,int split,int column,int mode,int flags,out int value)
    {
        CsvFieldRange[] ranges={new(0,split,false,false),new(split,input.Length-split,(flags&1)!=0,(flags&2)!=0)};
        CsvRow row=new(input,ranges,CsvOptions.Default,17,23);
        char[] scratch=new char[input.Length];
        if(mode==0)return Utf16Parser.TryParseInt32(row.GetSpan(column,scratch),out value)?2:0;
        int? parsed;
        bool success=Utf16Parser.TryParseNullableInt32(row.GetSpan(column,scratch),out parsed);
        value=parsed is null?0:parsed.Value;
        return !success?0:parsed is null?1:2;
    }

    public static int Buffer(int length,int mode)
    {
        char[] input=new char[length];for(int i=0;i<length;i++)input[i]='7';
        int value;int status=Map(input,0,1,mode,0,out value);
        return status*3+value;
    }

    public static int DirectBuffer(int length,int mode)
    {
        char[] input=new char[length];for(int i=0;i<length;i++)input[i]='7';
        int value;int status=Direct(input,0,1,mode,0,out value);
        return status*3+value;
    }
}
