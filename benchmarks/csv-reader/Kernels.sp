using System;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

public static class ReaderKernels
{
    private static void Observe(int value,int selector,ref int cursor,ref int result)
    {
        if(cursor==selector)result=value;
        cursor++;
    }

    public static int Probe(ReadOnlySpan<char> source,int skip,int escape,int comment,int capacity,int selector)
    {
        char[] input=new char[source.Length];
        for(int i=0;i<source.Length;i++)input[i]=source[i];
        CsvOptions options=new(';','"',(char)escape,SkipHeader:skip!=0,CommentCharacter:comment<0?null:(char)comment);
        var reader=CsvBufferReader.Create(input,options,capacity);
        CsvMappingError? error;
        int cursor=0,result=-999;
        while(reader.MoveNext(out error))
        {
            Observe((int)reader.CurrentKind(),selector,ref cursor,ref result);
            Observe(reader.CurrentRecordIndex(),selector,ref cursor,ref result);
            Observe(reader.CurrentLineNumber(),selector,ref cursor,ref result);
            Observe(reader.CurrentLinesConsumed(),selector,ref cursor,ref result);
            var text=reader.CurrentText();
            Observe(text.Length,selector,ref cursor,ref result);
            for(int i=0;i<text.Length;i++)Observe(text[i],selector,ref cursor,ref result);
            var fields=reader.CurrentRanges();
            Observe(fields.Length,selector,ref cursor,ref result);
            for(int i=0;i<fields.Length;i++)
            {
                Observe(fields[i].Start,selector,ref cursor,ref result);
                Observe(fields[i].Length,selector,ref cursor,ref result);
                Observe(fields[i].IsQuoted?1:0,selector,ref cursor,ref result);
                Observe(fields[i].NeedsUnescape?1:0,selector,ref cursor,ref result);
            }
            Observe(error is not null?1:0,selector,ref cursor,ref result);
            if(error is not null)
            {
                CsvMappingError detail=(CsvMappingError)error;
                Observe(detail.RecordIndex,selector,ref cursor,ref result);
                Observe(detail.LineNumber,selector,ref cursor,ref result);
                Observe(detail.ColumnIndex,selector,ref cursor,ref result);
                var bytes=detail.Value.AsBytes();
                Observe(bytes.Length,selector,ref cursor,ref result);
                for(int i=0;i<bytes.Length;i++)Observe(bytes[i],selector,ref cursor,ref result);
            }
        }
        Observe(reader.HasCurrent()?1:0,selector,ref cursor,ref result);
        Observe(reader.CurrentText().Length,selector,ref cursor,ref result);
        Observe(reader.CurrentRanges().Length,selector,ref cursor,ref result);
        Observe(reader.CurrentRecordIndex(),selector,ref cursor,ref result);
        Observe(reader.RangeCapacity(),selector,ref cursor,ref result);
        return selector==-1?cursor:result;
    }
}
