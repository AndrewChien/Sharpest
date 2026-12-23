using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

public static class ArrayProbe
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
    public sealed class Sample
    {
        public string Export { get; set; } = "";
        public int Count { get; set; }
        public int Seed { get; set; }
        public int Expected { get; set; }
        public int[] Actual { get; set; } = new int[0];
        public double BatchElapsedMs { get; set; }
    }
    public static int Oracle(string export,int count,int seed)
    {
        if(count<0) return -1;
        if(export=="integers") return (int)(((long)count*seed+17L*count*(count-1)/2)&65535);
        long sum=0;
        for(long i=0;i<count;i++) sum+=(seed+17*i & 65535)^(seed-3*i & 65535);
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
    public static List<Sample> Measure(string path)
    {
        const int count=65536,batch=32;
        var samples=new List<Sample>();
        var handle=NativeLibrary.Load(path);
        try
        {
            foreach(var export in new[] { "integers","points" })
            {
                var kernel=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,export));
                int warmExpected=Oracle(export,count,7);
                for(int i=0;i<10;i++) if(kernel(count,7)!=warmExpected) throw new InvalidOperationException("warmup output mismatch");
                for(int i=0;i<15;i++)
                {
                    int seed=7+i*7919,expected=Oracle(export,count,seed);
                    var actual=new int[batch];
                    var watch=Stopwatch.StartNew();
                    for(int j=0;j<batch;j++) actual[j]=kernel(count,seed);
                    watch.Stop();
                    foreach(var value in actual) if(value!=expected) throw new InvalidOperationException("timed output mismatch");
                    samples.Add(new Sample { Export=export,Count=count,Seed=seed,Expected=expected,Actual=actual,BatchElapsedMs=watch.Elapsed.TotalMilliseconds });
                }
            }
        }
        finally { NativeLibrary.Free(handle); }
        return samples;
    }
}
