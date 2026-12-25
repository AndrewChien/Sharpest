using System;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

static class Program
{
    static int Main()
    {
        var reader=CsvBufferReader.Create(new char[]{'"','a','"','"','b','"',';','7','\n','x',';','8'},CsvOptions.Rfc4180,2);
        char[] scratch=new char[3];
        CsvMappingError? error;
        if(!reader.MoveNext(out error)||error is not null||reader.CurrentFieldCount()!=2)return 1;
        if(reader.CurrentFieldLength(0)!=3)return 2;
        var escaped=reader.CurrentField(0,scratch);
        if(escaped.Length!=3||escaped[0]!='a'||escaped[1]!='"'||escaped[2]!='b')return 3;
        var number=reader.CurrentField(1,scratch);
        if(number.Length!=1||number[0]!='7')return 4;
        if(!reader.MoveNext(out error)||error is not null||reader.CurrentField(0,scratch)[0]!='x')return 5;
        if(reader.MoveNext(out error)||reader.CurrentFieldCount()!=0)return 6;
        return 0;
    }
}
