using System;
using System.Collections.Generic;
using Sharpest.Text;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

public static class CsvRowScan
{
    private static int Mix(int hash,int value)=>hash*16777619^value;
    private static int FieldHash(int hash,ReadOnlySpan<char> field)
    {
        hash=Mix(hash,field.Length);
        for(int i=0;i<field.Length;i++)hash=Mix(hash,field[i]);
        return hash;
    }
    private static int RecordHash(int hash,in CsvBufferReader reader)
    {
        hash=Mix(hash,(int)reader.CurrentKind());
        hash=Mix(hash,reader.CurrentRecordIndex());
        hash=Mix(hash,reader.CurrentLineNumber());
        hash=Mix(hash,reader.CurrentLinesConsumed());
        return Mix(hash,reader.CurrentFieldCount());
    }
    // One complete input copy, parse, consume and release per foreign call.
    // Mode 0 consumes borrowed fields immediately; mode 1 retains every value.
    public static int Scan(ReadOnlySpan<char> source,int mode,int delimiter,int quote,int escape,
        int skip,int comment,int rangeCapacity,int scratchCapacity,int savedCapacity)
    {
        char[] input=new char[source.Length];
        for(int i=0;i<source.Length;i++)input[i]=source[i];
        var options=new CsvOptions((char)delimiter,(char)quote,(char)escape,
            SkipHeader:skip!=0,CommentCharacter:comment<0?null:(char)comment);
        var reader=CsvBufferReader.Create(input,options,rangeCapacity);
        CsvMappingError? error;
        int records=-2128831035,values=-2128831035;
        if(mode==0)
        {
            char[] scratch=new char[scratchCapacity];
            while(reader.MoveNext(out error))
            {
                records=RecordHash(records,in reader);
                CsvRow row=new(reader.CurrentText(),reader.CurrentRanges(),options,reader.CurrentRecordIndex(),reader.CurrentLineNumber());
                for(int i=0;i<row.Count;i++)values=FieldHash(values,row.GetSpan(i,scratch));
            }
            reader.Reset(new char[0]);
        }
        else
        {
            List<Utf16String> saved=new(savedCapacity);
            while(reader.MoveNext(out error))
            {
                records=RecordHash(records,in reader);
                CsvRow row=new(reader.CurrentText(),reader.CurrentRanges(),options,reader.CurrentRecordIndex(),reader.CurrentLineNumber());
                for(int i=0;i<row.Count;i++)saved.Add(row.GetString(i));
            }
            reader.Reset(new char[0]);
            foreach(var field in saved)values=FieldHash(values,field.AsSpan());
        }
        return Mix(records,values);
    }
}
