using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class StringCostProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int Five(int prefix,int packed,int width,int suffix,int padding);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int Four(int prefix,int packed,int width,int suffix);
    public static readonly int[] Prefixes={0,1,6,7,8,9,14,15,16,17,23,24,25,31,32,33,63,64,65,127,128,129,255,256,257,4096};
    public static readonly string[] Sequences={"","00","7F","C280","DFBF","E0A080","ED9FBF","E4B8AD","F0908080","F48FBFBF","F09F9880",
        "80","BF","C080","C1BF","C2","C27F","E09F80","EDA080","EDBFBF","E0A0","F08FBFBF","F4908080","F5808080","FF","F09080","F09080C0","41E4B8","C3A980","414200C2"};
    public sealed record Row(string Export,int Prefix,int Packed,int Width,int Suffix,int Padding,int Actual);
    public sealed record Comparison(int Length,int Kind,int Actual);

    public static List<Row> Validate(Five prefix,Four? construct=null)
    {
        var rows=new List<Row>();
        foreach(int n in Prefixes)
        foreach(string hex in Sequences)
        foreach(int suffix in new[] {0,1,8})
        {
            byte[] sequence=Convert.FromHexString(hex);
            int packed=0;
            for(int i=0;i<sequence.Length;i++) packed|=sequence[i]<<(8*i);
            byte[] data=new byte[n+sequence.Length+suffix];
            for(int i=0;i<data.Length;i++) data[i]=(byte)(65+(i&15));
            sequence.CopyTo(data,n);
            int expected=Utf8Probe.CountOracle(data,false);
            foreach(int padding in new[] {0,1,7,15})
            {
                int actual=prefix(n,packed,sequence.Length,suffix,padding);
                if(actual!=expected) throw new Exception($"prefix {n}/{hex}/{suffix}/{padding}: {actual}!={expected}");
                rows.Add(new("prefix",n,packed,sequence.Length,suffix,padding,actual));
            }
            if(construct!=null)
            {
                int actual=construct(n,packed,sequence.Length,suffix);
                int value=expected<0 ? expected : data.Length*8+expected;
                if(actual!=value) throw new Exception($"construct {n}/{hex}/{suffix}: {actual}!={value}");
                rows.Add(new("construct",n,packed,sequence.Length,suffix,0,actual));
            }
        }
        return rows;
    }

    public static object Run(string path)
    {
        var module=NativeLibrary.Load(path);
        try
        {
            T Get<T>(string name) where T:Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module,name));
            var rows=Validate(Get<Five>("prefix"),Get<Four>("construct"));
            var compare=Get<Utf8Probe.Two>("compare");
            var comparisons=new List<Comparison>();
            var lengths=new List<int>();
            for(int i=0;i<=65;i++) lengths.Add(i);
            lengths.AddRange(new[] {127,128,129,255,256,257,4096,65532});
            foreach(int n in lengths)
            for(int kind=0;kind<4;kind++)
            {
                int actual=compare(n,kind);
                if(actual!=(n==0 || kind==0 ? 1 : 0)) throw new Exception("comparison boundary output");
                comparisons.Add(new(n,kind,actual));
            }
            return new {Rows=rows,Comparisons=comparisons};
        }
        finally {NativeLibrary.Free(module);}
    }

    public static int ValidateInvalidBytes(Five prefix)
    {
        int checks=0;
        for(int offset=0;offset<66;offset++)
        for(int value=128;value<256;value++)
        foreach(int suffix in new[] {0,1,15,16,17})
        foreach(int padding in new[] {0,1,7,15})
        {
            int actual=prefix(offset,value,1,suffix,padding);
            if(actual!=~offset) throw new Exception($"invalid byte {offset}/{value}/{suffix}/{padding}: {actual}");
            checks++;
        }
        return checks;
    }

    public static int RunInvalidBytes(string path)
    {
        var module=NativeLibrary.Load(path);
        try {return ValidateInvalidBytes(Marshal.GetDelegateForFunctionPointer<Five>(NativeLibrary.GetExport(module,"prefix")));}
        finally {NativeLibrary.Free(module);}
    }
}
