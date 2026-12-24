using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class ByteProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int count, int seed);
    public sealed class Output
    {
        public string Implementation { get; set; } = "";
        public string Export { get; set; } = "";
        public int Count { get; set; }
        public int Seed { get; set; }
        public int Expected { get; set; }
        public int Actual { get; set; }
    }
    public static int Oracle(string export, int count, int seed)
    {
        if (count<0) return -1;
        long sum=0,number=0;
        for (long i=0;i<count;i++)
        {
            if (export=="checksum") sum+=(seed+i*17)&255;
            else if ((i&7)!=7) number=(number*10+((i+seed)&7))&65535;
            else { sum+=number; number=0; }
        }
        return (int)((sum+number)&65535);
    }
    public static List<Output> Run(string path, string implementation)
    {
        var outputs=new List<Output>();
        var handle=NativeLibrary.Load(path);
        try
        {
            foreach (var export in new[] {"checksum","parse"})
            {
                var kernel=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,export));
                foreach (var count in new[] {-1,0,1,2,7,8,9,31,257,65536})
                foreach (var seed in new[] {int.MinValue,-17,0,7,int.MaxValue})
                {
                    int expected=Oracle(export,count,seed),actual=kernel(count,seed);
                    if (actual!=expected) throw new InvalidOperationException(implementation+"/"+export+": wrong output");
                    outputs.Add(new Output { Implementation=implementation,Export=export,Count=count,Seed=seed,Expected=expected,Actual=actual });
                }
            }
        }
        finally { NativeLibrary.Free(handle); }
        return outputs;
    }
}
