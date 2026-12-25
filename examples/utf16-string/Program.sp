using System;
using Sharpest.Text;
using TinyCsvParser.Native;
using TinyCsvParser.Models;

static class Program
{
    static int Main()
    {
        var reader=CsvBufferReader.Create(new char[]{'"',(char)0xd800,'"','"','b','"','\n','x'},CsvOptions.Rfc4180,1);
        CsvMappingError? error;
        if(!reader.MoveNext(out error)||error is not null)return 1;
        var saved=CsvFieldValues.ReadOwned(in reader,0);
        if(!reader.MoveNext(out error)||error is not null)return 2;
        reader.Reset(new char[0]);
        if(saved.Length!=3||saved[0]!=(char)0xd800||saved[1]!='"'||saved[2]!='b')return 3;
        var clone=saved.Clone();
        char[] detached=Utf16String.IntoArray(saved);
        detached[2]='x';
        return clone[2]=='b'&&clone.AsSpan().Length==3&&Utf16String.Empty.Length==0?0:4;
    }
}
