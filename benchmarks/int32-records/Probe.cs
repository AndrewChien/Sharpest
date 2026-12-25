using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

public static class Int32RecordsProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int Kernel(nint data,int length,int part);
    public sealed record Output(bool Success,int Sum,int Count,int ErrorOffset);
    public sealed record Report(string Implementation,int Inputs,int Accepted,int Rejected,string ResultsSHA256);

    public static IEnumerable<byte[]> Inputs()
    {
        foreach(string value in new[]{"","a\t0","a\t7\n","a\t-0\r\n","中\t-2147483648","😀\t2147483647\r\n",
            "a\t2147483648","a\t-2147483649","a\t+0007\nb\t-0002","a\t2147483647\nb\t1",
            "a\t-2147483648\nb\t-1","a\t2147483647\nb\t-2147483648\nc\t1","\n","\r\n","\t1","a",
            "a\t","a\t+","a\t1\r","a\t1\r\r\n","a\t1\n\n","a\t1\nb\t0x10","a\t1\nb\t 2",
            "a\0\t1","a\rb\t1","a\t1\t2","a\t1\nb\t2\r\n","a\t1\nb\t-1\nc\t0",
            "é\t1","\uFEFFa\t1","\0\t0","a\t１２"}) yield return Encoding.UTF8.GetBytes(value);
        for(int b=0;b<256;b++)
        {
            yield return new[]{(byte)b,(byte)9,(byte)49};
            yield return new[]{(byte)65,(byte)9,(byte)b};
        }
        foreach(byte[] invalid in new[]{new byte[]{0xC0,0x80},new byte[]{0xED,0xA0,0x80},
            new byte[]{0xF4,0x90,0x80,0x80},new byte[]{0xE2,0x82},new byte[]{0xFF}})
        {
            var data=new byte[invalid.Length+2];invalid.CopyTo(data,0);data[^2]=9;data[^1]=49;yield return data;
        }
        uint state=0x5EED4129;
        uint Next() {state=unchecked(state*1664525u+1013904223u);return state;}
        for(int i=0;i<2048;i++)
        {
            int count=(int)(Next()%9);
            var text=new StringBuilder();
            for(int j=0;j<count;j++)
            {
                string label=new[]{"temperature","中","😀","é"}[Next()%4];
                int value=unchecked((int)Next());
                text.Append(label).Append('\t').Append(value.ToString(CultureInfo.InvariantCulture));
                if(j<count-1 || (i&1)!=0) text.Append((Next()&1)==0?"\n":"\r\n");
            }
            byte[] data=Encoding.UTF8.GetBytes(text.ToString());
            yield return data;
            if(data.Length==0) yield return new byte[]{0};
            else
            {
                byte[] damaged=(byte[])data.Clone();
                damaged[Next()%(uint)damaged.Length]=(byte)(Next()>>24);
                yield return damaged;
            }
        }
        for(int i=0;i<1024;i++)
        {
            var data=new byte[Next()%65];
            for(int j=0;j<data.Length;j++) data[j]=(byte)(Next()>>24);
            yield return data;
        }
        yield return Encoding.UTF8.GetBytes("中\t"+new string('0',65536)+"7\n");
        yield return Encoding.UTF8.GetBytes(new string('a',65536)+"\t1\r\n");
    }

    public static Output Oracle(byte[] data)
    {
        int offset=0,records=0;
        long total=0;
        while(offset<data.Length)
        {
            int start=offset;
            int newline=Array.IndexOf(data,(byte)10,start);
            int end=newline<0?data.Length:newline;
            if(newline>=0 && end>start && data[end-1]==13) end--;
            int tab=Array.IndexOf(data,(byte)9,start,end-start);
            if(tab<=start) return new(false,0,0,start);
            for(int i=start;i<tab;i++) if(data[i]==0||data[i]==13) return new(false,0,0,start);
            try { _=new UTF8Encoding(false,true).GetString(data,start,tab-start); }
            catch(DecoderFallbackException) { return new(false,0,0,start); }
            int digitStart=tab+1;
            if(digitStart<end && (data[digitStart]==43||data[digitStart]==45)) digitStart++;
            if(digitStart==end) return new(false,0,0,start);
            for(int i=digitStart;i<end;i++) if(data[i]<48||data[i]>57) return new(false,0,0,start);
            if(!long.TryParse(Encoding.ASCII.GetString(data,tab+1,end-tab-1),NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,out long value)||value<int.MinValue||value>int.MaxValue) return new(false,0,0,start);
            total+=value;
            if(total<int.MinValue||total>int.MaxValue) return new(false,0,0,start);
            records++;
            if(newline<0) break;
            offset=newline+1;
        }
        return new(true,(int)total,records,-1);
    }

    public static Report Run(string path,string label,Stream? records=null)
    {
        nint module=NativeLibrary.Load(Path.GetFullPath(path));
        try {return Validate(Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"summarize")),label,records);}
        finally {NativeLibrary.Free(module);}
    }

    public static Report Validate(Kernel kernel,string label,Stream? records=null)
    {
        int count=0,accepted=0;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach(var input in Inputs())
        {
            byte[] before=(byte[])input.Clone();
            var pin=GCHandle.Alloc(input,GCHandleType.Pinned);
            Output actual;
            try
            {
                nint pointer=input.Length==0?0:pin.AddrOfPinnedObject();
                int ok=kernel(pointer,input.Length,0);
                if(ok!=0&&ok!=1) throw new InvalidOperationException("Invalid success representation.");
                actual=new(ok==1,kernel(pointer,input.Length,1),kernel(pointer,input.Length,2),kernel(pointer,input.Length,3));
            }
            finally {pin.Free();}
            if(actual!=Oracle(input)||!input.AsSpan().SequenceEqual(before)) throw new InvalidOperationException(label+" wrong record/input: "+count);
            using var buffer=new MemoryStream();
            using(var writer=new BinaryWriter(buffer,Encoding.UTF8,leaveOpen:true))
            {
                writer.Write(input.Length);writer.Write(input);writer.Write(actual.Success?1:0);
                writer.Write(actual.Sum);writer.Write(actual.Count);writer.Write(actual.ErrorOffset);
            }
            byte[] record=buffer.ToArray();hash.AppendData(record);records?.Write(record);
            count++;if(actual.Success) accepted++;
        }
        return new(label,count,accepted,count-accepted,Convert.ToHexString(hash.GetHashAndReset()));
    }
}
