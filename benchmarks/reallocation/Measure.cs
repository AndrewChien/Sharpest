using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

public static class ReallocationMeasure
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int count,int seed);
    public sealed class Sample
    {
        public string Export { get; set; }="";
        public int Count { get; set; }
        public int Seed { get; set; }
        public int Index { get; set; }
        public double Milliseconds { get; set; }
        public int[] Outputs { get; set; }=Array.Empty<int>();
    }
    public static List<Sample> Run(string path,int process)
    {
        var handle=NativeLibrary.Load(path);
        try
        {
            var kernels=new Dictionary<string,Kernel>();
            foreach(var name in new[] { "grow","shrink" })
                kernels[name]=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,name));
            var cases=new List<(string Name,int Count)>();
            foreach(var name in kernels.Keys) foreach(var n in new[] { 257,65536 }) cases.Add((name,n));
            foreach(var c in cases) for(int i=0;i<10;i++)
                if(kernels[c.Name](c.Count,7)!=ReallocationProbe.Oracle(c.Name,c.Count,7)) throw new Exception("warmup output");
            var random=new Random(173+process);
            var result=new List<Sample>();
            var outputs=new int[32];
            for(int sample=0;sample<15;sample++)
            foreach(var c in cases.OrderBy(_=>random.Next()))
            {
                int seed=7+sample*13;
                var kernel=kernels[c.Name];
                long start=Stopwatch.GetTimestamp();
                for(int call=0;call<outputs.Length;call++) outputs[call]=kernel(c.Count,seed);
                long elapsed=Stopwatch.GetTimestamp()-start;
                int expected=ReallocationProbe.Oracle(c.Name,c.Count,seed);
                if(outputs.Any(x=>x!=expected)) throw new Exception("timed output");
                result.Add(new Sample { Export=c.Name,Count=c.Count,Seed=seed,Index=sample,
                    Milliseconds=elapsed*1000.0/Stopwatch.Frequency,Outputs=outputs.ToArray() });
            }
            return result;
        }
        finally { NativeLibrary.Free(handle); }
    }
}
