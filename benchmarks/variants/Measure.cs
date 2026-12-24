using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

public static class VariantReturnMeasure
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

    public static List<Sample> Run(string path,string recursivePath,int process,int samples)
    {
        if(!BitConverter.IsLittleEndian) throw new Exception("Little-endian output recording required.");
        var handle=NativeLibrary.Load(path);
        var recursive=NativeLibrary.Load(recursivePath);
        try
        {
            var kernels=new Dictionary<string,Kernel>();
            foreach(var name in new[] { "fields","owned" })
                kernels[name]=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,name));
            kernels["recursive"]=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(recursive,"recursive"));
            var cases=new[] { (Name:"fields",Rounds:257,Calls:8192), (Name:"fields",Rounds:65536,Calls:128),
                              (Name:"owned",Rounds:257,Calls:16), (Name:"recursive",Rounds:257,Calls:512) };
            foreach(var c in cases) for(int i=0;i<10;i++)
                if(kernels[c.Name](c.Rounds,7)!=Expected(c.Name,c.Rounds,7)) throw new Exception("warmup output");
            var random=new Random(27183+process);
            var result=new List<Sample>();
            for(int sample=0;sample<samples;sample++)
            foreach(var c in cases.OrderBy(_=>random.Next()))
            {
                int seed=7+sample*13;
                var outputs=new int[c.Calls];
                var kernel=kernels[c.Name];
                long start=Stopwatch.GetTimestamp();
                for(int call=0;call<outputs.Length;call++) outputs[call]=kernel(c.Rounds,seed);
                long elapsed=Stopwatch.GetTimestamp()-start;
                int expected=Expected(c.Name,c.Rounds,seed);
                if(outputs.Any(x=>x!=expected)) throw new Exception("timed output");
                var bytes=new byte[outputs.Length*4];
                Buffer.BlockCopy(outputs,0,bytes,0,bytes.Length);
                result.Add(new Sample { Export=c.Name,Rounds=c.Rounds,Seed=seed,Index=sample,Calls=c.Calls,
                    ElapsedTicks=elapsed,OutputsLittleEndianBase64=Convert.ToBase64String(bytes) });
            }
            return result;
        }
        finally { NativeLibrary.Free(recursive); NativeLibrary.Free(handle); }
    }

    private static int Expected(string export,int rounds,int seed)
    {
        long total=0;
        for(long step=0;step<rounds;step++)
        {
            long value=seed+17*step;
            if(export=="fields")
                total+=(value&15)==0 ? 31 : ((3*value+1)&65535)+3*((5*value+7)&65535);
            else if(export=="recursive")
            {
                long input=value&65535,depth=5+(input&3),last=input+depth;
                total+=(last&15)==0 ? 31 : ((3*last+1+depth*input+depth*(depth-1)/2)&65535)+3*((5*last+7)&65535);
            }
            else
            {
                long start=seed+step,count=3+(start&7),fail=(start>>4)&15;
                if(fail<count) total+=31;
                else for(long index=0;index<count;index++) total+=(index+1)*((start+17*index)&65535);
            }
        }
        return (int)(total&65535);
    }
}
