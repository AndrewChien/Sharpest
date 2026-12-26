using System;
using System.Collections.Generic;
using Sharpest.Text;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

static class Program
{
    static int Main()
    {
        var options=CsvOptions.Rfc4180;
        var reader=CsvBufferReader.Create(new char[]{'"','a','"','"','b','"',';','x','\r','\n','y',';','z'},options,1);
        char[] scratch=new char[3];List<Utf16String> saved=new();
        CsvMappingError? error;int count=0;
        while(reader.MoveNext(out error))
        {
            if(error is not null)return 1;
            CsvRow row=new(reader.CurrentText(),reader.CurrentRanges(),options,reader.CurrentRecordIndex(),reader.CurrentLineNumber());
            if(row.Count!=2||row.RecordIndex!=count||row.LineNumber!=count+1)return 2;
            for(int i=0;i<row.Count;i++)
            {
                var view=row.GetSpan(i,scratch);
                if(view.Length!=row.GetSpanLength(i))return 3;
                saved.Add(row.GetString(i));
            }
            count++;
        }
        reader.Reset(new char[0]);
        if(count!=2||saved.Count!=4)return 4;
        int position=0;
        foreach(var text in saved)
        {
            if(position==0&&(text.Length!=3||text[0]!='a'||text[1]!='"'||text[2]!='b'))return 5;
            if(position==1&&(text.Length!=1||text[0]!='x'))return 6;
            if(position==2&&(text.Length!=1||text[0]!='y'))return 7;
            if(position==3&&(text.Length!=1||text[0]!='z'))return 8;
            position++;
        }
        return 0;
    }
}
