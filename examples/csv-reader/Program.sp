using System;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

static class Program
{
    static int Main()
    {
        char[] input={'#','"','\r','\n','h',';','v','\n','"','a','\n','b','"',';','7','\r','\n','x',';','8'};
        var options=CsvOptions.Rfc4180 with {SkipHeader=true,CommentCharacter='#'};
        var reader=CsvBufferReader.Create(input,options,1);
        CsvMappingError? error;
        if(!reader.MoveNext(out error)||reader.CurrentKind()!=CsvRecordKind.Comment||reader.CurrentRecordIndex()!=-1)return 1;
        if(!reader.MoveNext(out error)||error is not null||reader.CurrentRecordIndex()!=0||reader.CurrentLineNumber()!=3)return 2;
        var text=reader.CurrentText();var fields=reader.CurrentRanges();
        if(text.Length!=7||fields.Length!=2||!fields[0].IsQuoted||fields[0].Length!=5)return 3;
        if(!reader.MoveNext(out error)||error is not null||reader.CurrentLineNumber()!=5||reader.CurrentRecordIndex()!=1)return 4;
        if(reader.CurrentRanges().Length!=2||reader.MoveNext(out error)||reader.HasCurrent())return 5;
        return 0;
    }
}
