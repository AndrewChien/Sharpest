using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if (args.Length != 5) throw new ArgumentException("check|costs|heap|memory binary|- implementation index output");
var (mode,binary,implementation,index,output) = (args[0],args[1],args[2],int.Parse(args[3]),args[4]);
if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64 || !BitConverter.IsLittleEndian)
    throw new PlatformNotSupportedException("Windows x64 required.");
if (File.Exists(output)) throw new IOException("Evidence already exists.");
var metadata = new Dictionary<string,object?> {
    ["PrimaryBaseline"]="Rust",["FullAcceptance"]=false,["Mode"]=mode,["Implementation"]=implementation,
    ["ProcessIndex"]=index,["PID"]=Environment.ProcessId,["RecordedAt"]=DateTimeOffset.Now.ToString("o"),
    ["HostSHA256"]=Bench.Hash(typeof(Bench).Assembly.Location),["BinarySHA256"]=binary=="-" ? null : Bench.Hash(binary),
    ["HostRuntime"]=RuntimeInformation.FrameworkDescription,["HostArchitecture"]="X64",
    ["ServerGC"]=System.Runtime.GCSettings.IsServerGC,
    ["TieredCompilation"]=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
    ["TieredPGO"]=Environment.GetEnvironmentVariable("DOTNET_TieredPGO")
};
switch(mode)
{
    case "check":
    case "heap":
        var rows=new List<object>();
        nint checkModule=NativeLibrary.Load(binary);
        try {
            foreach(string name in Bench.Exports)
            foreach(int count in new[]{-1,0,1,2,31,257,4096,65536,262144})
            foreach(int seed in new[]{int.MinValue,-17,0,7,int.MaxValue}) {
                int actual=Bench.Load(checkModule,name)(count,seed);
                if(actual!=Bench.Expected(name,count,seed)) throw new Exception("Boundary output mismatch.");
                int? csharp=mode=="check" ? name switch {
                    "scalar"=>Sharpest.MultiSourceBorrows.Kernels.Scalar(count,seed),
                    "fields"=>Sharpest.MultiSourceBorrows.Kernels.Fields(count,seed),
                    "owned"=>Sharpest.MultiSourceBorrows.Kernels.Owned(count,seed),
                    _=>Sharpest.MultiSourceBorrows.RetainedKernels.Retained(count,seed)
                } : null;
                if(csharp is not null && csharp!=actual) throw new Exception("Shared C# source output mismatch.");
                object? heap=mode=="heap" ? HeapObservation.RunBuffer(binary,name,count,seed) : null;
                rows.Add(new {Export=name,Count=count,Seed=seed,Actual=actual,CSharpActual=csharp,Heap=heap});
            }
        } finally { NativeLibrary.Free(checkModule); }
        metadata["Rows"]=rows;
        break;
    case "costs":
        metadata["StopwatchFrequency"]=Stopwatch.Frequency;
        metadata["WarmupsPerCase"]=10; metadata["SamplesPerCase"]=15;
        metadata["Samples"]=Bench.Timing(binary,index);
        break;
    case "memory":
        metadata["Observations"]=Bench.Memory(binary);
        break;
    default: throw new ArgumentException("Unknown mode.");
}
metadata["CompletedAt"]=DateTimeOffset.Now.ToString("o");
using var file=new FileStream(output,FileMode.CreateNew);
using var gzip=new GZipStream(file,CompressionLevel.Optimal);
JsonSerializer.Serialize(gzip,metadata);

static class Bench
{
    public static readonly string[] Exports=["scalar","fields","owned","retained"];
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int Kernel(int count,int seed);
    public static Kernel Load(nint module,string name)=>Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,name));
    public static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    public static int Expected(string name,int count,int seed)
    {
        long a=seed&65535,b=3,sum=a;
        for(long i=0;i<count;i++) {
            if(name=="retained") {
                a=(seed+13*i)&65535; b=(seed+17*i+3)&65535;
                if(((i+seed)&1)==0) a=(17*a+i)&65535; else b=(17*b+i)&65535;
                sum=(17*sum+a+3*b)&65535;
            } else if((i&1)==0) a=(17*a+i)&65535; else b=(17*b+i)&65535;
        }
        return (int)(name=="retained" ? sum : a^b);
    }
    public sealed record Sample(string Export,int Count,int Seed,int Index,int Calls,long ElapsedTicks,
        string OutputsLittleEndianBase64,long ManagedAllocatedBytes,int[] ManagedCollections);
    public static List<Sample> Timing(string binary,int processIndex)
    {
        nint module=NativeLibrary.Load(binary);
        try {
            var kernels=Exports.ToDictionary(name=>name,name=>Load(module,name));
            var cases=(from name in Exports from count in new[]{257,65536}
                       select (Name:name,Count:count,Calls:name=="retained" ? count==257 ? 32 : 1 : count==257 ? 8192 : 128)).ToArray();
            foreach(var c in cases) for(int warmup=0;warmup<10;warmup++)
                if(kernels[c.Name](c.Count,7)!=Expected(c.Name,c.Count,7)) throw new Exception("Warmup output mismatch.");
            var random=new Random(372719+processIndex);
            var result=new List<Sample>();
            for(int sample=0;sample<15;sample++)
            foreach(var c in cases.OrderBy(_=>random.Next())) {
                int seed=7+13*sample; var values=new int[c.Calls]; var kernel=kernels[c.Name];
                int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
                long allocated=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                for(int call=0;call<values.Length;call++) values[call]=kernel(c.Count,seed);
                long ticks=Stopwatch.GetTimestamp()-start;
                allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
                int[] collections=[GC.CollectionCount(0)-g0,GC.CollectionCount(1)-g1,GC.CollectionCount(2)-g2];
                int expected=Expected(c.Name,c.Count,seed);
                if(values.Any(value=>value!=expected)) throw new Exception("Timed output mismatch.");
                var bytes=new byte[4*values.Length]; Buffer.BlockCopy(values,0,bytes,0,bytes.Length);
                result.Add(new(c.Name,c.Count,seed,sample,c.Calls,ticks,Convert.ToBase64String(bytes),allocated,collections));
            }
            return result;
        } finally { NativeLibrary.Free(module); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct MemoryCounters
    {
        public uint Bytes,PageFaults;
        public nuint PeakWorkingSet,WorkingSet,PeakPagedPool,PagedPool,PeakNonPagedPool,NonPagedPool,Pagefile,PeakPagefile,PrivateUsage;
    }
    [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool K32GetProcessMemoryInfo(nint process,ref MemoryCounters counters,uint bytes);
    public sealed record Snapshot(string Stage,long WorkingSet,long PeakWorkingSet,long PrivateBytes,long PeakPrivateCommit);
    public static object Memory(string binary)
    {
        using var process=Process.GetCurrentProcess();
        var snapshots=new List<Snapshot>();
        Capture("probe"); snapshots.Clear(); Capture("BeforeLoad");
        nint module=binary=="-" ? 0 : NativeLibrary.Load(binary);
        try {
            Kernel? kernel=module==0 ? null : Load(module,"retained");
            Capture("AfterLoad");
            int reference=kernel is null ? 7 : Expected("retained",262144,7);
            if((kernel?.Invoke(1,7)??7)!=(kernel is null ? 7 : Expected("retained",1,7))) throw new Exception("Memory warmup mismatch.");
            Capture("AfterWarmup");
            int actual=kernel?.Invoke(262144,7)??7;
            Capture("AfterWork");
            if(actual!=reference) throw new Exception("Memory output mismatch.");
            return new {Export="retained",Count=262144,Seed=7,Warmups=1,Actual=actual,Snapshots=snapshots};
        } finally { if(module!=0) NativeLibrary.Free(module); }
        void Capture(string stage) {
            var counters=new MemoryCounters {Bytes=(uint)Marshal.SizeOf<MemoryCounters>()};
            if(!K32GetProcessMemoryInfo(process.Handle,ref counters,counters.Bytes)) throw new Exception("Process memory query failed.");
            snapshots.Add(new(stage,checked((long)counters.WorkingSet),checked((long)counters.PeakWorkingSet),
                checked((long)counters.PrivateUsage),checked((long)counters.PeakPagefile)));
        }
    }
}
