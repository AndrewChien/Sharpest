using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

public static class SpanProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int count,int seed);
    public sealed class Output
    {
        public string Implementation { get; set; } = "";
        public string Export { get; set; } = "";
        public int Count { get; set; }
        public int Seed { get; set; }
        public int Expected { get; set; }
        public int Actual { get; set; }
    }
    public static int Oracle(string export,int count,int seed)
    {
        if(count<0) return -1;
        int first=count/4;
        if(export=="integers") return (int)(((long)(count-first)*seed+17L*(count*(long)(count-1)-first*(long)(first-1))/2)&65535);
        long sum=0;
        for(long i=first;i<count;i++) sum+=(seed+17*i & 65535)^(seed-3*i & 65535);
        return (int)(sum&65535);
    }
    public static List<Output> Run(string path,string implementation)
    {
        var outputs=new List<Output>();
        var handle=NativeLibrary.Load(path);
        try
        {
            foreach(var export in new[] { "integers","points" })
            {
                var kernel=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,export));
                foreach(var count in new[] { -1,0,1,2,31,257,4096 })
                foreach(var seed in new[] { int.MinValue,-17,0,7,int.MaxValue })
                {
                    int expected=Oracle(export,count,seed),actual=kernel(count,seed);
                    if(actual!=expected) throw new InvalidOperationException(implementation+"/"+export+": wrong output");
                    outputs.Add(new Output { Implementation=implementation,Export=export,Count=count,Seed=seed,Expected=expected,Actual=actual });
                }
            }
        }
        finally { NativeLibrary.Free(handle); }
        return outputs;
    }
}
