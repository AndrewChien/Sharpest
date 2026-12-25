using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using TinyCsvParser.TypeConverters;

public static class Utf16Int32Probe
{
    public delegate bool Parser(ReadOnlySpan<char> input,out int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int NativeParser(nint input,int length,nint output);
    public sealed record Report(string Implementation,int Inputs,int Accepted,int Rejected,string ResultsSHA256);

    public static IEnumerable<string> Inputs()
    {
        foreach(string value in Boundaries()) yield return value;
        // Every code unit in each position, including all unpaired surrogates.
        for(int code=0;code<=char.MaxValue;code++)
        {
            string unit=new((char)code,1);
            yield return unit;
            yield return unit+"1";
            yield return "1"+unit;
            yield return "1"+unit+"\0";
            yield return "-"+unit+"1";
            yield return "1\0"+unit;
        }
        char[] alphabet=['0','1','9','+','-',' ','\t','\n','\r','\v','\f','\0','x','\u00a0','\u2000','\ud800','\udfff'];
        foreach(char a in alphabet) foreach(char b in alphabet) foreach(char c in alphabet)
            yield return new string([a,b,c]);
        for(long offset=-64;offset<=64;offset++)
        {
            yield return (int.MinValue+offset).ToString(CultureInfo.InvariantCulture);
            yield return (int.MaxValue+offset).ToString(CultureInfo.InvariantCulture);
        }
        uint state=0x1470057;
        uint Next() {state=unchecked(state*1664525u+1013904223u);return state;}
        for(int i=0;i<8192;i++)
        {
            string value=unchecked((int)Next()).ToString(CultureInfo.InvariantCulture);
            yield return value;
            yield return " \t"+(value[0]=='-'?"-000"+value[1..]:"+000"+value)+"\r\n\0\0";
            char[] units=new char[Next()%25];
            for(int j=0;j<units.Length;j++) units[j]=(char)(Next()>>16);
            yield return new string(units);
            char[] digits=new char[1+Next()%32];
            for(int j=0;j<digits.Length;j++) digits[j]=(char)('0'+Next()%10);
            yield return new string(digits);
        }
        foreach(int length in new[]{17,255,256,257,4096,65536})
        {
            string zeros=new('0',length);
            yield return zeros;
            yield return "-"+zeros+"2147483648";
            yield return zeros+"2147483648";
            yield return " \t+"+zeros+"7\n\0\0";
            yield return zeros+"\ud800";
        }
    }

    public static IEnumerable<string> Boundaries() => new[]{"","0","-0","+0","7","-7","+7","000000000000000007",
        "-000000000000000007","2147483647","2147483648","-2147483648","-2147483649","+2147483647","+2147483648",
        "0002147483647","-0002147483648","99999999999999999999","-99999999999999999999","+","-","++1","--1","+-1","-+1",
        " 1","1 ","\t\n\v\f\r +1\t\n\v\f\r "," \t"," + 1","- 1","1 2","1\0","1\0\0","1 \0","1\0 ","1\0 \0",
        "\01","\0","\0\0"," \0","1_0","1.0","1e2","0x10","１２","١٢","−1","\uFEFF1","\u00a01","1\u00a0",
        "\u00851","1\u0085","\u20001","1\u2000","\ud800","\udfff","1\ud800","\udfff1","😀","2147483647\0","-2147483648\r\n\0"};

    public static Report Validate(Parser parser,string implementation,Stream? records=null)
    {
        var original=new Int32Converter();
        int count=0,accepted=0;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var encoded=new MemoryStream();
        using var writer=new BinaryWriter(encoded);
        foreach(string input in Inputs())
        {
            bool expected=original.TryConvert(input.AsSpan(),out int expectedValue);
            int value=123456789;
            bool ok=parser(input.AsSpan(),out value);
            if(ok!=expected||value!=expectedValue)
                throw new InvalidOperationException(implementation+" differs from original default Int32Converter at input "+count);
            encoded.Position=0;encoded.SetLength(0);
            writer.Write(input.Length);
            foreach(char unit in input)writer.Write((ushort)unit);
            writer.Write(ok?1:0);writer.Write(value);writer.Flush();
            var record=encoded.GetBuffer().AsSpan(0,checked((int)encoded.Length));
            hash.AppendData(record);records?.Write(record);
            count++;if(ok)accepted++;
        }
        return new(implementation,count,accepted,count-accepted,Convert.ToHexString(hash.GetHashAndReset()));
    }

    public static Report Run(string path,string implementation,Stream? records=null)
    {
        nint module=NativeLibrary.Load(path),output=Marshal.AllocHGlobal(4);
        try
        {
            var parse=Marshal.GetDelegateForFunctionPointer<NativeParser>(NativeLibrary.GetExport(module,"parse_utf16"));
            bool Call(ReadOnlySpan<char> input,out int value)
            {
                char[] data=input.ToArray();var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
                try
                {
                    Marshal.WriteInt32(output,123456789);
                    int status=parse(data.Length==0?0:pin.AddrOfPinnedObject(),data.Length,output);
                    if(status is not (0 or 1)||!input.SequenceEqual(data))throw new InvalidOperationException("Invalid native status/input modification");
                    value=Marshal.ReadInt32(output);return status==1;
                }
                finally {pin.Free();}
            }
            var report=Validate(Call,implementation,records);
            CheckAliasing(parse);
            return report;
        }
        finally {Marshal.FreeHGlobal(output);NativeLibrary.Free(module);}
    }

    private static void CheckAliasing(NativeParser parse)
    {
        nint buffer=Marshal.AllocHGlobal(16);
        try
        {
            foreach(string text in new[]{"123","bad","-7"})foreach(int offset in new[]{0,4})
            {
                for(int i=0;i<16;i++)Marshal.WriteByte(buffer,i,0x5a);
                for(int i=0;i<text.Length;i++)Marshal.WriteInt16(buffer,i*2,(short)text[i]);
                bool ok=new Int32Converter().TryConvert(text,out int value);
                if(parse(buffer,text.Length,buffer+offset)!=(ok?1:0)||Marshal.ReadInt32(buffer+offset)!=value||Marshal.ReadInt32(buffer+12)!=0x5a5a5a5a)
                    throw new InvalidOperationException("Overlapping foreign output differs");
            }
        }
        finally {Marshal.FreeHGlobal(buffer);}
    }
}
