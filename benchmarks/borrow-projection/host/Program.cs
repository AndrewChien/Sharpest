using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=5) throw new ArgumentException("check|costs|heap binary|- implementation index output");
var (mode,binary,implementation,index,output)=(args[0],args[1],args[2],int.Parse(args[3]),args[4]);
if(!OperatingSystem.IsWindows()||RuntimeInformation.ProcessArchitecture!=Architecture.X64||!BitConverter.IsLittleEndian)
    throw new PlatformNotSupportedException("Windows x64 required.");
if(File.Exists(output)) throw new IOException("Evidence already exists.");
var metadata=new Dictionary<string,object?> {
    ["PrimaryBaseline"]="Rust",["SupplementaryBaseline"]="DotNetJIT",["FullAcceptance"]=false,
    ["Mode"]=mode,["Implementation"]=implementation,["ProcessIndex"]=index,["PID"]=Environment.ProcessId,
    ["RecordedAt"]=DateTimeOffset.Now.ToString("o"),["HostSHA256"]=Bench.Hash(typeof(Bench).Assembly.Location),
    ["BinarySHA256"]=binary=="-"?null:Bench.Hash(binary),["HostRuntime"]=RuntimeInformation.FrameworkDescription,
    ["HostArchitecture"]="X64",["ServerGC"]=System.Runtime.GCSettings.IsServerGC,
    ["TieredCompilation"]=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
    ["TieredPGO"]=Environment.GetEnvironmentVariable("DOTNET_TieredPGO")
};
switch(mode)
{
    case "check":
    case "heap":
        var rows=new List<object>();
        nint module=NativeLibrary.Load(binary);
        try {
            foreach(string name in Bench.Exports)
            foreach(int count in mode=="heap"?new[]{-1,0,1,2,31,257,4096}:new[]{-1,0,1,2,31,257,4096,65536,262144})
            foreach(int seed in mode=="heap"?new[]{7}:new[]{int.MinValue,-17,0,7,int.MaxValue}) {
                int actual=Bench.Load(module,name)(count,seed),expected=Bench.Expected(name,count,seed);
                if(actual!=expected) throw new Exception("Boundary output mismatch.");
                int? csharp=mode=="check"?Bench.Managed(name)(count,seed):null;
                if(csharp is not null&&csharp!=expected) throw new Exception("Shared C# output mismatch.");
                object? heap=mode=="heap"?HeapObservation.RunBuffer(binary,name,count,seed):null;
                rows.Add(new {Export=name,Count=count,Seed=seed,Actual=actual,CSharpActual=csharp,Heap=heap});
            }
        } finally { NativeLibrary.Free(module); }
        metadata["Rows"]=rows;
        break;
    case "costs":
        metadata["StopwatchFrequency"]=Stopwatch.Frequency;
        metadata["WarmupsPerCase"]=10;metadata["SamplesPerCase"]=15;
        metadata["Samples"]=Bench.Timing(binary,index);
        break;
    default: throw new ArgumentException("Unknown mode.");
}
metadata["CompletedAt"]=DateTimeOffset.Now.ToString("o");
using var file=new FileStream(output,FileMode.CreateNew);
using var gzip=new GZipStream(file,CompressionLevel.Optimal);
JsonSerializer.Serialize(gzip,metadata);

static class Bench
{
    public static readonly string[] Exports=["fields","rebuild"];
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int Kernel(int count,int seed);
    public static Kernel Load(nint module,string name)=>Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,name));
    public static Kernel Managed(string name)=>name=="fields"?Sharpest.BorrowProjection.Kernels.Fields:Sharpest.BorrowProjection.Kernels.Rebuild;
    public static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    public static int Expected(string name,int count,int seed)
    {
        long al=seed&65535,ar=3,bl=5,br=7;
        for(long i=0;i<count;i++)
            if((i&1)==0) { al=(17*al+i)&65535;if(name=="rebuild") ar=(ar+i+3)&65535; }
            else { bl=(17*bl+i)&65535;if(name=="rebuild") br=(br+i+3)&65535; }
        return (int)(al^ar^bl^br);
    }
    public sealed record Sample(string Export,int Count,int Seed,int Index,int Calls,long ElapsedTicks,
        string OutputsLittleEndianBase64,long ManagedAllocatedBytes,int[] ManagedCollections);
    public static List<Sample> Timing(string binary,int processIndex)
    {
        nint module=binary=="-"?0:NativeLibrary.Load(binary);
        try {
            var kernels=Exports.ToDictionary(name=>name,name=>module==0?Managed(name):Load(module,name));
            var cases=(from name in Exports from count in new[]{257,65536}
                       select (Name:name,Count:count,Calls:count==257?2048:8)).ToArray();
            foreach(var c in cases) for(int warmup=0;warmup<10;warmup++)
                if(kernels[c.Name](c.Count,7)!=Expected(c.Name,c.Count,7)) throw new Exception("Warmup output mismatch.");
            var random=new Random(382719+processIndex);
            var result=new List<Sample>();
            for(int sample=0;sample<15;sample++)
            foreach(var c in cases.OrderBy(_=>random.Next())) {
                int seed=7+13*sample;var values=new int[c.Calls];var kernel=kernels[c.Name];
                int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
                long allocated=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                for(int call=0;call<values.Length;call++) values[call]=kernel(c.Count,seed);
                long ticks=Stopwatch.GetTimestamp()-start;
                allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
                int[] collections=[GC.CollectionCount(0)-g0,GC.CollectionCount(1)-g1,GC.CollectionCount(2)-g2];
                int expected=Expected(c.Name,c.Count,seed);
                if(values.Any(value=>value!=expected)) throw new Exception("Timed output mismatch.");
                var bytes=new byte[4*values.Length];Buffer.BlockCopy(values,0,bytes,0,bytes.Length);
                result.Add(new(c.Name,c.Count,seed,sample,c.Calls,ticks,Convert.ToBase64String(bytes),allocated,collections));
            }
            return result;
        } finally { if(module!=0) NativeLibrary.Free(module); }
    }
}
