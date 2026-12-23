using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class OwnedArrayProbe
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
        long sum=seed&65535;
        for(long i=0;i<count;i++)
        {
            long n=(seed+i*17)&65535;
            long value=export=="nodes" ? n+3*((n+3)&65535)+5*((n+2)&65535)
                : n+3*((n+1)&65535)+5*((n+6)&65535)+7*((n+4)&65535)+((n+2)&65535)+((n+5)&65535);
            sum=(sum+512*value+83+((n+(export=="nodes" ? 1 : 3))&65535))&65535;
        }
        return (int)sum;
    }
    public static List<Output> Run(string path,string implementation)
    {
        var outputs=new List<Output>();
        var handle=NativeLibrary.Load(path);
        try
        {
            foreach(var export in new[] { "nodes","entries" })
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
