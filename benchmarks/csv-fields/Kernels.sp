using System;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

public static class FieldKernels
{
    private static void Observe(int value,int selector,ref int cursor,ref int result)
    {
        if(cursor==selector)result=value;
        cursor++;
    }

    public static int Probe(ReadOnlySpan<char> source,int delimiter,int quote,int escape,int skip,int comment,int capacity,int selector)
    {
        char[] input=new char[source.Length];
        for(int i=0;i<source.Length;i++)input[i]=source[i];
        var reader=CsvBufferReader.Create(input,new((char)delimiter,(char)quote,(char)escape,SkipHeader:skip!=0,CommentCharacter:comment<0?null:(char)comment),capacity);
        char[] scratch=new char[source.Length+3];
        CsvMappingError? error;
        int cursor=0,result=-999;
        while(reader.MoveNext(out error))
        {
            Observe((int)reader.CurrentKind(),selector,ref cursor,ref result);
            Observe(reader.CurrentRecordIndex(),selector,ref cursor,ref result);
            Observe(reader.CurrentLineNumber(),selector,ref cursor,ref result);
            Observe(reader.CurrentLinesConsumed(),selector,ref cursor,ref result);
            int count=reader.CurrentFieldCount();Observe(count,selector,ref cursor,ref result);
            for(int i=0;i<count+2;i++)
            {
                for(int k=0;k<scratch.Length;k++)scratch[k]=(char)0xabcd;
                int required=reader.CurrentFieldLength(i);Observe(required,selector,ref cursor,ref result);
                bool written=i<count&&reader.CurrentRanges()[i].NeedsUnescape;
                var value=reader.CurrentField(i,scratch);
                Observe(value.Length,selector,ref cursor,ref result);
                for(int k=0;k<value.Length;k++)Observe(value[k],selector,ref cursor,ref result);
                bool unchanged=true;
                for(int k=written?required:0;k<scratch.Length;k++)if(scratch[k]!=(char)0xabcd)unchanged=false;
                Observe(unchanged?1:0,selector,ref cursor,ref result);
            }
        }
        Observe(reader.CurrentFieldCount(),selector,ref cursor,ref result);
        Observe(reader.CurrentFieldLength(0),selector,ref cursor,ref result);
        Observe(reader.CurrentField(0,scratch).Length,selector,ref cursor,ref result);
        return selector==-1?cursor:result;
    }
}
