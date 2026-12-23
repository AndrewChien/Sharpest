using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

public static class BorrowedIterationMeasure
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int count,int seed);
    public sealed class Sample
    {
        public string Export { get; set; }="";
        public int Count { get; set; }
        public int Seed { get; set; }
        public int Index { get; set; }
        public int Calls { get; set; }
        public long ElapsedTicks { get; set; }
        public string OutputsLittleEndianBase64 { get; set; }="";
    }
    public static List<Sample> Run(string path,int process,int samples)
    {
        if(!BitConverter.IsLittleEndian) throw new Exception("Little-endian output recording required.");
        var handle=NativeLibrary.Load(path);
        try
        {
            var kernels=new Dictionary<string,Kernel>();
            foreach(var name in new[] { "integers","mutate","nodes" })
                kernels[name]=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,name));
            var cases=new List<(string Name,int Count,int Calls)>();
            foreach(var name in new[] { "integers","mutate" })
            {
                cases.Add((name,257,8192));
                cases.Add((name,65536,64));
            }
            cases.Add(("nodes",257,128));
            cases.Add(("nodes",4096,8));
            foreach(var c in cases) for(int i=0;i<10;i++)
                if(kernels[c.Name](c.Count,7)!=BorrowedIterationProbe.Oracle(c.Name,c.Count,7)) throw new Exception("warmup output");
            var random=new Random(5173+process);
            var result=new List<Sample>();
            for(int sample=0;sample<samples;sample++)
            foreach(var c in cases.OrderBy(_=>random.Next()))
            {
                int seed=7+sample*13;
                var outputs=new int[c.Calls];
                var kernel=kernels[c.Name];
                long start=Stopwatch.GetTimestamp();
                for(int call=0;call<outputs.Length;call++) outputs[call]=kernel(c.Count,seed);
                long elapsed=Stopwatch.GetTimestamp()-start;
                int expected=BorrowedIterationProbe.Oracle(c.Name,c.Count,seed);
                if(outputs.Any(x=>x!=expected)) throw new Exception("timed output");
                var bytes=new byte[outputs.Length*4];
                Buffer.BlockCopy(outputs,0,bytes,0,bytes.Length);
                result.Add(new Sample { Export=c.Name,Count=c.Count,Seed=seed,Index=sample,Calls=c.Calls,
                    ElapsedTicks=elapsed,OutputsLittleEndianBase64=Convert.ToBase64String(bytes) });
            }
            return result;
        }
        finally { NativeLibrary.Free(handle); }
    }
}
