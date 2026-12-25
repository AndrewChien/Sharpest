using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class BorrowRestorationProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int count,int seed);
    public sealed record Output(string Profile,string Implementation,int Count,int Seed,int Actual,int Expected);

    public static List<Output> Run(string sharpest,string rust,string profile)
    {
        var rows=new List<Output>();
        foreach(var pair in new[]{("Sharpest",sharpest),("Rust",rust)})
        {
            var module=NativeLibrary.Load(pair.Item2);
            try
            {
                var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"restore"));
                foreach(int count in new[]{-1,0,1,2,31,257,4096})
                foreach(int seed in new[]{int.MinValue,-17,0,7,int.MaxValue})
                {
                    long a=seed&65535,b=3;
                    for(long i=0;i<count;i++)
                        if((i&1)==0) a=(17*a+i)&65535;
                        else b=(17*b+i)&65535;
                    int actual=run(count,seed),expected=(int)(a^b);
                    if(actual!=expected) throw new InvalidOperationException("Restoration output mismatch.");
                    rows.Add(new(profile,pair.Item1,count,seed,actual,expected));
                }
            }
            finally { NativeLibrary.Free(module); }
        }
        return rows;
    }
}
