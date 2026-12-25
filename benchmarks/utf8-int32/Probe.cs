using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

public static class Utf8Int32Probe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int Packed(int a,int b,int c,int d,int length,int part);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int Zeros(int length,int kind);
    public sealed record Output(int Length,int Kind,int Actual);
    public sealed record Report(string Implementation,int PackedCases,int Accepted,int Rejected,string ResultsSHA256,List<Output> Outputs);

    public static IEnumerable<byte[]> Inputs()
    {
        yield return Array.Empty<byte>();
        for(int a=0;a<256;a++) yield return new[]{(byte)a};
        for(int a=0;a<256;a++) for(int b=0;b<256;b++) yield return new[]{(byte)a,(byte)b};
        foreach(string value in new[]{"2147483647","2147483648","-2147483648","-2147483649","+2147483647",
            "+2147483648","-0002147483648","000002147483647","000002147483648","9999999999999999",
            "1\0","1\0\0"," 1","1 ","\t1","1\r\n","1_0","0x10","1e2","1.0","++1","+-1","-+1","--1",
            "１２","١٢","−1","\uFEFF1"}) yield return Encoding.UTF8.GetBytes(value);
        for(long offset=-32;offset<=32;offset++)
        {
            yield return Encoding.ASCII.GetBytes((int.MinValue+offset).ToString(CultureInfo.InvariantCulture));
            yield return Encoding.ASCII.GetBytes((int.MaxValue+offset).ToString(CultureInfo.InvariantCulture));
        }
        uint state=0x51637A29;
        uint Next() { state=unchecked(state*1664525u+1013904223u); return state; }
        for(int i=0;i<8192;i++)
        {
            int number=unchecked((int)Next());
            string value=number.ToString(CultureInfo.InvariantCulture);
            yield return Encoding.ASCII.GetBytes(value);
            yield return Encoding.ASCII.GetBytes(number<0 ? "-00"+value[1..] : "+00"+value);
        }
        for(int i=0;i<8192;i++)
        {
            var data=new byte[Next()%17];
            for(int j=0;j<data.Length;j++) data[j]=(byte)(Next()>>24);
            yield return data;
        }
        for(int i=0;i<8192;i++)
        {
            var data=new byte[3+Next()%14];
            for(int j=0;j<data.Length;j++) data[j]=(byte)(48+Next()%10);
            if((i&1)!=0) data[0]=(byte)((i&2)==0?43:45);
            yield return data;
        }
    }

    public static (bool Accepted,int Value) Oracle(byte[] data)
    {
        int start=data.Length>0&&(data[0]==43||data[0]==45)?1:0;
        if(start==data.Length) return (false,0);
        for(int i=start;i<data.Length;i++) if(data[i]<48||data[i]>57) return (false,0);
        bool ok=long.TryParse(Encoding.ASCII.GetString(data),NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out long value)
            && value>=int.MinValue&&value<=int.MaxValue;
        return (ok,ok?(int)value:0);
    }

    public static int ZerosOracle(int length,int kind) => length<0?-2:
        length==0||kind==2||kind==3&&length==1?-1:kind==1?7:kind==3?-7:0;

    public static Report Run(string path,string implementation,Stream? records=null)
    {
        nint module=NativeLibrary.Load(path);
        try {
            return Validate(Marshal.GetDelegateForFunctionPointer<Packed>(NativeLibrary.GetExport(module,"packed")),
                Marshal.GetDelegateForFunctionPointer<Zeros>(NativeLibrary.GetExport(module,"zeros")),implementation,records);
        } finally { NativeLibrary.Free(module); }
    }

    public static Report Validate(Packed packed,Zeros zeros,string implementation,Stream? records=null)
    {
        int count=0,accepted=0;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var record=new byte[25];
        foreach(var data in Inputs())
        {
            if(data.Length>16) throw new InvalidOperationException("Packed probe input exceeds 16 bytes.");
            Array.Clear(record); record[0]=(byte)data.Length; data.CopyTo(record,1);
            int a=BinaryPrimitives.ReadInt32LittleEndian(record.AsSpan(1)),b=BinaryPrimitives.ReadInt32LittleEndian(record.AsSpan(5));
            int c=BinaryPrimitives.ReadInt32LittleEndian(record.AsSpan(9)),d=BinaryPrimitives.ReadInt32LittleEndian(record.AsSpan(13));
            int status=packed(a,b,c,d,data.Length,0),value=packed(a,b,c,d,data.Length,1);
            var expected=Oracle(data);
            if(status!=(expected.Accepted?1:0)||value!=expected.Value)
                throw new InvalidOperationException(implementation+" incorrect parse: "+Convert.ToHexString(data));
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(17),status);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(21),value);
            hash.AppendData(record); records?.Write(record);
            count++; accepted+=status;
        }
        var outputs=new List<Output>();
        foreach(int length in new[]{-1,0,1,2,9,10,11,16,17,257,4096,65536})
        foreach(int kind in new[]{0,1,2,3})
        {
            int actual=zeros(length,kind);
            if(actual!=ZerosOracle(length,kind)) throw new InvalidOperationException(implementation+" incorrect long input.");
            outputs.Add(new(length,kind,actual));
        }
        return new(implementation,count,accepted,count-accepted,Convert.ToHexString(hash.GetHashAndReset()),outputs);
    }
}
