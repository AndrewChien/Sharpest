using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class BorrowProjectionProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int count,int seed);
    public sealed record Output(string Profile,string Implementation,string Export,int Count,int Seed,int Actual,int Expected);

    public static List<Output> Run(string sharpest,string rust,string profile)
    {
        var rows=new List<Output>();
        foreach(var pair in new[]{("Sharpest",sharpest),("Rust",rust)})
        {
            var module=NativeLibrary.Load(pair.Item2);
            try
            {
                foreach(string export in new[]{"fields","rebuild"})
                {
                    var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,export));
                    foreach(int count in new[]{-1,0,1,2,31,257,4096})
                    foreach(int seed in new[]{int.MinValue,-17,0,7,int.MaxValue})
                    {
                        long al=seed&65535,ar=3,bl=5,br=7;
                        for(long i=0;i<count;i++)
                            if((i&1)==0) { al=(17*al+i)&65535; if(export=="rebuild") ar=(ar+i+3)&65535; }
                            else { bl=(17*bl+i)&65535; if(export=="rebuild") br=(br+i+3)&65535; }
                        int actual=run(count,seed),expected=(int)(al^ar^bl^br);
                        if(actual!=expected) throw new InvalidOperationException("Projected restoration output mismatch.");
                        rows.Add(new(profile,pair.Item1,export,count,seed,actual,expected));
                    }
                }
            }
            finally { NativeLibrary.Free(module); }
        }
        return rows;
    }
}
