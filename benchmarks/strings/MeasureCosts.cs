using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

public static class StringCostMeasure
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int length,int kind);
    public sealed record Sample(string Export,int Length,int Kind,int Index,int Calls,long ElapsedTicks,
        string OutputsLittleEndianBase64,long ManagedAllocatedBytes,int[] ManagedCollections);

    public static List<Sample> Run(string path,int process)
    {
        if(!BitConverter.IsLittleEndian) throw new Exception("Little-endian output recording required.");
        var module=NativeLibrary.Load(path);
        try
        {
            var kernels=new Dictionary<string,Kernel>();
            foreach(string name in new[] {"scan","compare"})
                kernels[name]=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,name));
            var cases=(from name in kernels.Keys from length in new[] {252,65532}
                       from kind in Enumerable.Range(0,name=="scan" ? 5 : 4)
                       select (Name:name,Length:length,Kind:kind,Calls:length==252 ? 4096 : 32,
                               Expected:Expected(name,length,kind))).ToArray();
            foreach(var c in cases)
                for(int i=0;i<10;i++)
                    if(kernels[c.Name](c.Length,c.Kind)!=c.Expected) throw new Exception("warmup output");
            var random=new Random(271933+process);
            var results=new List<Sample>();
            for(int sample=0;sample<15;sample++)
            foreach(var c in cases.OrderBy(_=>random.Next()))
            {
                var outputs=new int[c.Calls];
                var kernel=kernels[c.Name];
                int gc0=GC.CollectionCount(0),gc1=GC.CollectionCount(1),gc2=GC.CollectionCount(2);
                long allocated=GC.GetAllocatedBytesForCurrentThread();
                long start=Stopwatch.GetTimestamp();
                for(int i=0;i<outputs.Length;i++) outputs[i]=kernel(c.Length,c.Kind);
                long elapsed=Stopwatch.GetTimestamp()-start;
                allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
                int[] collections={GC.CollectionCount(0)-gc0,GC.CollectionCount(1)-gc1,GC.CollectionCount(2)-gc2};
                if(outputs.Any(value=>value!=c.Expected)) throw new Exception("timed output");
                var bytes=new byte[outputs.Length*4];
                Buffer.BlockCopy(outputs,0,bytes,0,bytes.Length);
                results.Add(new(c.Name,c.Length,c.Kind,sample,c.Calls,elapsed,Convert.ToBase64String(bytes),allocated,collections));
            }
            return results;
        }
        finally {NativeLibrary.Free(module);}
    }

    public static int Expected(string name,int length,int kind) => name=="compare"
        ? length<0 ? -1 : length==0 || kind==0 ? 1 : 0
        : Utf8Probe.CountOracle(Utf8Probe.Input(length,kind),false);
}
