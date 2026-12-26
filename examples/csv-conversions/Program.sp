using System;
using Sharpest.Text;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

static class Program
{
    static int Main()
    {
        // bool, nullable bool, nullable int; whitespace is significant for bool.
        char[] input={'A',';','B',';','C','\n',
            'T','r','U','e',';',';','"',' ',(char)0xa0,' ','"','\n',
            'f','a','l','s','e',';','F','A','L','S','E',';','-','2','1','4','7','4','8','3','6','4','8','\n',
            '"',' ','t','r','u','e',' ','"',';','"','t','r','"','"','u','e','"',';','1','\0'};
        var reader=CsvBufferReader.Create(input,new(';','"','"',SkipHeader:true),3);
        char[] scratch=new char[16];
        CsvMappingError? error;
        bool flag=true;
        bool? optionalFlag=true;
        int? number=123;
        if(!reader.MoveNext(out error)||error is not null) return 1;
        if(!Utf16Parser.TryParseBoolean(reader.CurrentField(0,scratch),out flag)||!flag) return 2;
        if(!Utf16Parser.TryParseNullableBoolean(reader.CurrentField(1,scratch),out optionalFlag)||optionalFlag is not null) return 3;
        if(!Utf16Parser.TryParseNullableInt32(reader.CurrentField(2,scratch),out number)||number is not null) return 4;
        if(!reader.MoveNext(out error)||error is not null) return 5;
        if(!Utf16Parser.TryParseBoolean(reader.CurrentField(0,scratch),out flag)||flag) return 6;
        if(!Utf16Parser.TryParseNullableBoolean(reader.CurrentField(1,scratch),out optionalFlag)||optionalFlag is null||optionalFlag.Value) return 7;
        if(!Utf16Parser.TryParseNullableInt32(reader.CurrentField(2,scratch),out number)||number is null||number.Value!=-2147483648) return 8;
        if(!reader.MoveNext(out error)||error is not null) return 9;
        if(Utf16Parser.TryParseBoolean(reader.CurrentField(0,scratch),out flag)||flag) return 10;
        if(Utf16Parser.TryParseNullableBoolean(reader.CurrentField(1,scratch),out optionalFlag)||optionalFlag is not null) return 11;
        scratch[0]='x';
        if(!Utf16Parser.TryParseNullableInt32(reader.CurrentField(2,scratch),out number)||number is null||number.Value!=1) return 12;
        reader.Reset(new char[]{'A',';','B',';','C','\n','t','r','u','e',';',' ',(char)0x3000,';','+'});
        if(!reader.MoveNext(out error)||error is not null) return 13;
        if(!Utf16Parser.TryParseNullableBoolean(reader.CurrentField(1,scratch),out optionalFlag)||optionalFlag is not null) return 14;
        if(Utf16Parser.TryParseNullableInt32(reader.CurrentField(2,scratch),out number)||number is not null) return 15;
        return reader.MoveNext(out error)?16:0;
    }
}
