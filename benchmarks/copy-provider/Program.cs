using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

string mode=args[0],root=Path.GetFullPath(args[1]),implementation=args[2],output=args[4];int index=int.Parse(args[3]);
var metadata=new Dictionary<string,object?>
{
    ["PrimaryBaseline"]="Rust",["FullAcceptance"]=false,["CompilerChanged"]=false,["Mode"]=mode,["Implementation"]=implementation,["ProcessIndex"]=index,
    ["PID"]=Environment.ProcessId,["ProcessStartUtc"]=Process.GetCurrentProcess().StartTime.ToUniversalTime().ToString("o"),
    ["RecordedAt"]=DateTimeOffset.Now.ToString("o"),["HostSHA256"]=Bench.Hash(typeof(Bench).Assembly.Location),
    ["HostRuntime"]=RuntimeInformation.FrameworkDescription,["HostArchitecture"]=RuntimeInformation.ProcessArchitecture.ToString(),["StopwatchFrequency"]=Stopwatch.Frequency,
    ["TieredCompilation"]=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
    ["TieredPGO"]=Environment.GetEnvironmentVariable("DOTNET_TieredPGO"),["ServerGC"]=System.Runtime.GCSettings.IsServerGC,
    ["SharpestSHA256"]=Bench.Hash(Path.Combine(root,"native/Sharpest.dll")),["RustSHA256"]=Bench.Hash(Path.Combine(root,"native/Rust.dll"))
};
using(var session=new ProviderSession(root,implementation))
{
    var kernel=Marshal.GetDelegateForFunctionPointer<Bench.Kernel>(NativeLibrary.GetExport(session.Module,"append_length"));
    if(mode=="check")
    {
        var rows=new List<object>();
        foreach(int length in Enumerable.Range(0,66).Concat(new[]{95,96,97,127,128,129,255,256,257}))
        foreach(int count in new[]{0,1,2,3,7,16,257,4096})
        {
            int actual=kernel(count,length);if(actual!=Bench.Expected(count,length)) throw new Exception("Output mismatch.");
            rows.Add(new {Count=count,Length=length,Actual=actual});
        }
        metadata["Rows"]=rows;
    }
    else if(mode=="heap")
    {
        string binary=Path.Combine(root,"native",implementation=="Sharpest" ? "Sharpest.dll" : "Rust.dll");
        metadata["Rows"]=(from length in Bench.Lengths from count in new[]{0,1,257,4096}
            select new {Count=count,Length=length,Observation=HeapObservation.RunBuffer(binary,"append_length",count,length)}).ToArray();
    }
    else if(mode=="guard") metadata["Guard"]=ProviderGuard.Run(session.CopyAddress);
    else if(mode=="costs")
    {
        metadata["WarmupsPerCase"]=10;metadata["SamplesPerCase"]=15;
        var cases=(from length in Bench.Lengths from count in new[]{257,4096}
                   select new {Count=count,Length=length,Calls=count==257 ? 128 : 8,Expected=Bench.Expected(count,length)}).ToArray();
        foreach(var c in cases) for(int i=0;i<10;i++) if(kernel(c.Count,c.Length)!=c.Expected) throw new Exception("Warmup mismatch.");
        var rows=new List<object>();var random=new Random(950731+index);
        for(int sample=0;sample<15;sample++)
        foreach(var c in cases.OrderBy(_=>random.Next()))
        {
            int[] values=new int[c.Calls];int[] before=Bench.Collections();
            long allocated=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            for(int i=0;i<values.Length;i++) values[i]=kernel(c.Count,c.Length);
            long ticks=Stopwatch.GetTimestamp()-start;allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
            int[] collections=Bench.Collections().Zip(before,(a,b)=>a-b).ToArray();
            if(values.Any(v=>v!=c.Expected)) throw new Exception("Timed output mismatch.");
            byte[] bytes=new byte[values.Length*4];Buffer.BlockCopy(values,0,bytes,0,bytes.Length);
            rows.Add(new {c.Count,c.Length,Index=sample,c.Calls,ElapsedTicks=ticks,ManagedAllocatedBytes=allocated,
                ManagedCollections=collections,OutputsLittleEndianBase64=Convert.ToBase64String(bytes)});
        }
        metadata["Rows"]=rows;
    }
    else throw new ArgumentException("check|heap|guard|costs required.");
    metadata["Provider"]=session.Finish();
}
metadata["CompletedAt"]=DateTimeOffset.Now.ToString("o");
using var file=new FileStream(output,FileMode.CreateNew);
using var gzip=new GZipStream(file,CompressionLevel.Optimal);JsonSerializer.Serialize(gzip,metadata);

static class Bench
{
    public static readonly int[] Lengths=[0,1,2,3,4,7,8,9,15,16,17,31,32,33,63,64,65,255,256,257];
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int Kernel(int count,int length);
    public static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    public static int[] Collections()=>[GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)];
    public static int Expected(int count,int length)
    {
        int hash=17;for(int i=0;i<count;i++) for(int j=0;j<length;j++) hash=unchecked(hash*16777619)^(j%90+32);
        return (hash^checked(count*length))&int.MaxValue;
    }
}
