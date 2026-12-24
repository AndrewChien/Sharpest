using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

public static class VariantCostMeasure
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int rounds,int seed);
    public sealed class Sample
    {
        public string Export { get; set; }="";
        public int Rounds { get; set; }
        public int Seed { get; set; }
        public int Index { get; set; }
        public int Calls { get; set; }
        public long ElapsedTicks { get; set; }
        public string OutputsLittleEndianBase64 { get; set; }="";
    }

    public static List<Sample> Run(string path,int process)
    {
        if(!BitConverter.IsLittleEndian) throw new Exception("Little-endian output recording required.");
        var handle=NativeLibrary.Load(path);
        try
        {
            var kernels=new Dictionary<string,Kernel>();
            foreach(string name in new[] { "fields","niche","both","embedded" })
                kernels[name]=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,name));
            var cases=(from name in kernels.Keys from rounds in new[] { 257,65536 }
                       select (Name:name,Rounds:rounds,Calls:rounds==257 ? 8192 : 128)).ToArray();
            foreach(var c in cases) for(int warmup=0;warmup<10;warmup++)
                if(kernels[c.Name](c.Rounds,7)!=Expected(c.Name,c.Rounds,7)) throw new Exception("warmup output");
            var random=new Random(427901+process);
            var result=new List<Sample>();
            for(int sample=0;sample<15;sample++)
            foreach(var c in cases.OrderBy(_=>random.Next()))
            {
                int seed=7+13*sample;
                var outputs=new int[c.Calls];
                var kernel=kernels[c.Name];
                long start=Stopwatch.GetTimestamp();
                for(int call=0;call<outputs.Length;call++) outputs[call]=kernel(c.Rounds,seed);
                long elapsed=Stopwatch.GetTimestamp()-start;
                int expected=Expected(c.Name,c.Rounds,seed);
                if(outputs.Any(value=>value!=expected)) throw new Exception("timed output");
                var bytes=new byte[outputs.Length*4];
                Buffer.BlockCopy(outputs,0,bytes,0,bytes.Length);
                result.Add(new Sample { Export=c.Name,Rounds=c.Rounds,Seed=seed,Index=sample,Calls=c.Calls,
                    ElapsedTicks=elapsed,OutputsLittleEndianBase64=Convert.ToBase64String(bytes) });
            }
            return result;
        }
        finally { NativeLibrary.Free(handle); }
    }

    private static int Expected(string name,int rounds,int seed)
    {
        long total=0;
        for(long step=0;step<rounds;step++)
        {
            long input=(seed+17*step)&65535;
            total+=(input&(name=="niche" ? 7 : 15))==0 ? 31
                : ((3*input+1)&65535)+(name=="niche" ? 0 : 3*((5*input+7)&65535));
        }
        return (int)(total&65535);
    }
}
