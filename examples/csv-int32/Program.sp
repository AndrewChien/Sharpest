using System;
using Sharpest.Text;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

static class Program
{
    static int Main()
    {
        // Header, signed boundary values, escaped invalid field and trailing NUL.
        char[] input={'A',';','B','\n','"',' ','+','2','1','4','7','4','8','3','6','4','7',' ','"',';','-','2','1','4','7','4','8','3','6','4','8','\n',
            '"','1','2','"','"','3','"',';','7','\n','1','\0',';','"',' ','4','2',' ','"'};
        var reader=CsvBufferReader.Create(input,new(';','"','"',SkipHeader:true),2);
        char[] scratch=new char[16];
        CsvMappingError? error;
        int first=123,second=123;
        if(!reader.MoveNext(out error)||error is not null)return 1;
        if(!Utf16Parser.TryParseInt32(reader.CurrentField(0,scratch),out first)||first!=2147483647)return 2;
        if(!Utf16Parser.TryParseInt32(reader.CurrentField(1,scratch),out second)||second!=-2147483648)return 3;
        if(!reader.MoveNext(out error)||error is not null)return 4;
        if(Utf16Parser.TryParseInt32(reader.CurrentField(0,scratch),out first)||first!=0)return 5;
        scratch[0]='x';
        if(!Utf16Parser.TryParseInt32(reader.CurrentField(1,scratch),out second)||second!=7)return 6;
        if(!reader.MoveNext(out error)||error is not null)return 7;
        if(!Utf16Parser.TryParseInt32(reader.CurrentField(0,scratch),out first)||first!=1)return 8;
        if(!Utf16Parser.TryParseInt32(reader.CurrentField(1,scratch),out second)||second!=42)return 9;
        if(reader.MoveNext(out error)||error is not null)return 10;
        reader.Reset(new char[]{'A',';','B','\n','-','7',';','+'});
        if(!reader.MoveNext(out error)||error is not null)return 11;
        if(!Utf16Parser.TryParseInt32(reader.CurrentField(0,scratch),out first)||first!=-7)return 12;
        if(Utf16Parser.TryParseInt32(reader.CurrentField(1,scratch),out second)||second!=0)return 13;
        return reader.MoveNext(out error)?14:0;
    }
}
