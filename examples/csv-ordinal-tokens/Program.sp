using System;
using Sharpest.Text;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

static class Program
{
    static OrdinalBoolConverter Echo(OrdinalBoolConverter value)=>value;
    static int Main()
    {
        char[] truth={'Y','e','s'},falsehood={'N','o'};
        var converter=new OrdinalBoolConverter(truth,falsehood);
        var copy=Echo(converter);
        char[] input={'F','l','a','g','\n','Y','e','s','\n','"','N','o','"','\n',
            '"',' ','"','\n','y','e','s','\n','"','N','"','"','o','"'};
        var reader=CsvBufferReader.Create(input,new(';','"','"',SkipHeader:true),1);
        char[] scratch=new char[8];
        CsvMappingError? error;
        bool value=false;
        bool? optional=true;
        if(!reader.MoveNext(out error)||error is not null) return 1;
        if(!copy.TryConvert(reader.CurrentField(0,scratch),out value)||!value) return 2;
        if(!reader.MoveNext(out error)||!converter.TryConvert(reader.CurrentField(0,scratch),out value)||value) return 3;
        if(!reader.MoveNext(out error)||!copy.TryConvertNullable(reader.CurrentField(0,scratch),out optional)||optional is not null) return 4;
        if(!reader.MoveNext(out error)||converter.TryConvert(reader.CurrentField(0,scratch),out value)||value) return 5;
        if(!reader.MoveNext(out error)||copy.TryConvertNullable(reader.CurrentField(0,scratch),out optional)||optional is not null) return 6;
        scratch[0]='x';
        reader.Reset(new char[]{'F','\n','Y','e','s'});
        if(!reader.MoveNext(out error)||!converter.TryConvert(reader.CurrentField(0,scratch),out value)||!value) return 7;
        // All converter uses have ended; token owners may be changed again.
        truth[0]='x';falsehood[0]='x';
        return reader.MoveNext(out error)?8:0;
    }
}
