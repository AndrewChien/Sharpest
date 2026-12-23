using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class BorrowedIterationProbe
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
        long value=0;
        for(long i=0;i<count;i++)
        {
            long x=(seed+i*17)&65535,y=(seed-i*3)&65535;
            if(export=="integers") value+=x;
            else if(export=="mutate" && i>=count/4) value+=((3*x+y)&65535)^y;
            else if(export=="nodes" && i<(seed&15)) value+=(i+1)*x;
        }
        if(export=="nodes") value+=count+(count>0 ? seed&65535 : 0);
        return (int)(value&65535);
    }

    public static List<Output> Run(string path,string implementation)
    {
        var outputs=new List<Output>();
        var handle=NativeLibrary.Load(path);
        try
        {
            foreach(var export in new[] { "integers","mutate","nodes" })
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
