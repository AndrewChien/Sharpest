using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Sharpest.Compiler;

string mode=args[0],root=Path.GetFullPath(args[1]),implementation=args[2];
int index=int.Parse(args[3]);
string output=args[4];
var metadata=new Dictionary<string,object?>
{
    ["PrimaryBaseline"]="Rust",["FullAcceptance"]=false,["Mode"]=mode,["Implementation"]=implementation,["ProcessIndex"]=index,
    ["PID"]=Environment.ProcessId,["ProcessStartUtc"]=Process.GetCurrentProcess().StartTime.ToUniversalTime().ToString("o"),
    ["RecordedAt"]=DateTimeOffset.Now.ToString("o"),["HostSHA256"]=Bench.Hash(typeof(Bench).Assembly.Location),
    ["CompilerSHA256"]=Bench.Hash(typeof(Compilation).Assembly.Location),["HostRuntime"]=RuntimeInformation.FrameworkDescription,
    ["StopwatchFrequency"]=Stopwatch.Frequency,["TieredCompilation"]=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
    ["TieredPGO"]=Environment.GetEnvironmentVariable("DOTNET_TieredPGO"),["ServerGC"]=System.Runtime.GCSettings.IsServerGC
};
string native=Path.Combine(root,"native",implementation);
string binary=Path.Combine(native,"O2/length.dll");
if(mode=="build")
{
    string source=File.ReadAllText(Path.Combine(root,"sources/benchmarks/append-lengths/Kernels.sp"));
    string rust=File.ReadAllText(Path.Combine(root,"sources/benchmarks/append-lengths/kernels.rs"));
    foreach(bool optimize in new[]{false,true})
    {
        string directory=Path.Combine(native,optimize ? "O2" : "O0");Directory.CreateDirectory(directory);
        if(implementation=="Rust")
            await Bench.Rust(Path.Combine(root,"sources/benchmarks/append-lengths/kernels.rs"),directory,"cdylib",optimize ? "2" : "0","length");
        else
        {
            var compilation=Compilation.CreateLibrary(new SourceFile("Kernels.sp",source));
            await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory,"length.dll"),[new("append_length","LengthKernels.Run")],optimize);
        }
    }
    foreach(var c in Bench.MemoryCases)
    {
        Directory.CreateDirectory(native);
        string path=Path.Combine(native,c.Name);
        if(implementation=="Rust")
        {
            string body=c.Name=="scalar" ? "let mut value=0; for i in 0..10000000 { value=(value+i)%97; } value" : $"run({c.Count},{c.Length})";
            await File.WriteAllTextAsync(path+".rs",rust+"\nfn main() { let result: i32 = { "+body+" }; std::process::exit(result); }\n");
            await Bench.Rust(path+".rs",native,"bin","2",c.Name);
        }
        else
        {
            string body=c.Name=="scalar" ? "int value=0; for(int i=0;i<10000000;i++) value=(value+i)%97; return value;" : $"return LengthKernels.Run({c.Count},{c.Length});";
            string main="static class Program { static int Main() { "+body+" } }";
            await File.WriteAllTextAsync(path+".sp",main);
            await NativeBuild.BuildAsync(Compilation.Create(new SourceFile("Kernels.sp",source),new SourceFile(c.Name+".sp",main)),path+".exe",true);
        }
    }
    metadata["Binaries"]=Directory.GetFiles(native,"*",SearchOption.AllDirectories)
        .Where(p=>p.EndsWith(".exe") || p.EndsWith(".dll")).ToDictionary(p=>Path.GetRelativePath(native,p).Replace('\\','/'),Bench.Hash);
}
else if(mode=="check")
{
    var rows=new List<object>();
    foreach(string level in new[]{"O0","O2"})
    {
        string path=Path.Combine(native,level,"length.dll");nint module=NativeLibrary.Load(path);
        try
        {
            var kernel=Bench.Load(module);
            foreach(int length in Enumerable.Range(0,66).Concat(new[]{95,96,97,127,128,129,255,256,257}))
            foreach(int count in new[]{0,1,2,3,7,16,257,4096})
            {
                int actual=kernel(count,length);
                if(actual!=Bench.Expected(count,length)) throw new Exception("Correctness output mismatch.");
                rows.Add(new {Level=level,Count=count,Length=length,Actual=actual,BinarySHA256=Bench.Hash(path)});
            }
        }
        finally { NativeLibrary.Free(module); }
    }
    metadata["Rows"]=rows;
}
else if(mode=="costs")
{
    metadata["BinarySHA256"]=Bench.Hash(binary);metadata["WarmupsPerCase"]=10;metadata["SamplesPerCase"]=15;
    nint module=NativeLibrary.Load(binary);
    try
    {
        var kernel=Bench.Load(module);
        var cases=(from length in Bench.Lengths from count in new[]{257,4096}
                   select new {Count=count,Length=length,Calls=count==257 ? 128 : 8,Expected=Bench.Expected(count,length)}).ToArray();
        foreach(var c in cases) for(int i=0;i<10;i++)
            if(kernel(c.Count,c.Length)!=c.Expected) throw new Exception("Warmup output mismatch.");
        var rows=new List<object>();var random=new Random(950731+index);
        for(int sample=0;sample<15;sample++)
        foreach(var c in cases.OrderBy(_=>random.Next()))
        {
            var values=new int[c.Calls];int gc0=GC.CollectionCount(0),gc1=GC.CollectionCount(1),gc2=GC.CollectionCount(2);
            long allocated=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            for(int i=0;i<values.Length;i++) values[i]=kernel(c.Count,c.Length);
            long ticks=Stopwatch.GetTimestamp()-start;allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
            int[] collections=[GC.CollectionCount(0)-gc0,GC.CollectionCount(1)-gc1,GC.CollectionCount(2)-gc2];
            if(values.Any(v=>v!=c.Expected)) throw new Exception("Timed output mismatch.");
            var bytes=new byte[values.Length*4];Buffer.BlockCopy(values,0,bytes,0,bytes.Length);
            rows.Add(new {c.Count,c.Length,Index=sample,c.Calls,ElapsedTicks=ticks,ManagedAllocatedBytes=allocated,
                ManagedCollections=collections,OutputsLittleEndianBase64=Convert.ToBase64String(bytes)});
        }
        metadata["Rows"]=rows;
    }
    finally { NativeLibrary.Free(module); }
}
else if(mode=="heap")
{
    metadata["BinarySHA256"]=Bench.Hash(binary);
    var cases=(from length in Bench.Lengths from count in new[]{0,1,257,4096} select (Count:count,Length:length))
        .Concat(Bench.MemoryCases.Where(c=>c.Name!="scalar").Select(c=>(c.Count,c.Length)));
    metadata["Rows"]=cases.Select(c=>new {c.Count,c.Length,Observation=HeapObservation.RunBuffer(binary,"append_length",c.Count,c.Length)}).ToArray();
}
else if(mode=="memory")
{
    metadata["MemoryApi"]="K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX";
    var rows=new List<object>();
    foreach(var c in Bench.MemoryCases)
    {
        string path=Path.Combine(native,c.Name+".exe");
        using var child=new Process {StartInfo=new(path) {UseShellExecute=false,CreateNoWindow=true}};
        long launch=Stopwatch.GetTimestamp();child.Start();
        int pid=child.Id;string start=child.StartTime.ToUniversalTime().ToString("o");
        var samples=new List<Bench.MemorySample>();
        while(!child.HasExited)
        {
            if(Bench.TryMemory(child.Handle,out var memory)) samples.Add(Bench.Sample(memory,"Alive",launch));
            else if(child.HasExited) break;
            else throw new Exception("K32GetProcessMemoryInfo failed: "+Marshal.GetLastWin32Error());
            if(Stopwatch.GetElapsedTime(launch).TotalSeconds>30) { child.Kill();throw new Exception("Native memory child exceeded 30 seconds."); }
            Thread.Sleep(1);
        }
        bool finalQuery=Bench.TryMemory(child.Handle,out var finalMemory);
        if(finalQuery) samples.Add(Bench.Sample(finalMemory,"AfterExit",launch));
        long elapsed=Stopwatch.GetTimestamp()-launch;
        int expected=c.Name=="scalar" ? (int)(10000000L*9999999/2%97) : Bench.Expected(c.Count,c.Length);
        if(child.ExitCode!=expected || samples.Count==0) throw new Exception("Native memory child output/coverage mismatch.");
        rows.Add(new {c.Name,c.Count,c.Length,PID=pid,ProcessStartUtc=start,ExitCode=child.ExitCode,Expected=expected,
            BinarySHA256=Bench.Hash(path),ElapsedTicks=elapsed,FinalQuerySucceeded=finalQuery,Samples=samples});
    }
    metadata["Rows"]=rows;
}
else throw new ArgumentException("build|check|costs|heap|memory required.");
metadata["CompletedAt"]=DateTimeOffset.Now.ToString("o");
using var file=new FileStream(output,FileMode.CreateNew);
using var gzip=new GZipStream(file,CompressionLevel.Optimal);JsonSerializer.Serialize(gzip,metadata);

static class Bench
{
    public static readonly int[] Lengths=[0,1,2,3,4,7,8,9,15,16,17,31,32,33,63,64,65,255,256,257];
    public static readonly (string Name,int Count,int Length)[] MemoryCases=[("scalar",0,0),("length1",67108864,1),
        ("length16",4194304,16),("length17",3947581,17),("length257",261124,257)];
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int Kernel(int count,int length);
    public static Kernel Load(nint module)=>Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"append_length"));
    public static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    public sealed record MemorySample(string Stage,long TicksSinceLaunch,long WorkingSet,long PeakWorkingSet,long PrivateBytes,long PeakPrivateCommit);
    [StructLayout(LayoutKind.Sequential)] public struct MemoryCounters
    {
        public uint Bytes,PageFaults;
        public nuint PeakWorkingSet,WorkingSet,PeakPagedPool,PagedPool,PeakNonPagedPool,NonPagedPool,Pagefile,PeakPagefile,PrivateUsage;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool K32GetProcessMemoryInfo(nint process,ref MemoryCounters counters,uint bytes);
    public static bool TryMemory(nint process,out MemoryCounters counters)
    {
        counters=new() {Bytes=(uint)Marshal.SizeOf<MemoryCounters>()};
        return K32GetProcessMemoryInfo(process,ref counters,counters.Bytes);
    }
    public static MemorySample Sample(MemoryCounters c,string stage,long launch)=>new(stage,Stopwatch.GetTimestamp()-launch,
        checked((long)c.WorkingSet),checked((long)c.PeakWorkingSet),checked((long)c.PrivateUsage),checked((long)c.PeakPagefile));
    public static int Expected(int count,int length)
    {
        int hash=17;
        for(int i=0;i<count;i++) for(int j=0;j<length;j++) hash=unchecked(hash*16777619)^(j%90+32);
        return (hash^checked(count*length))&int.MaxValue;
    }
    public static async Task Rust(string source,string directory,string kind,string level,string name)
    {
        var result=await ProcessRunner.RunAsync("rustc",[source,"--crate-name",name,"--crate-type",kind,"--edition","2024",
            "--target","x86_64-pc-windows-msvc","-C","opt-level="+level,"-C","panic=abort","-C","target-cpu=x86-64",
            "--emit=link,llvm-ir,asm","--out-dir",directory]);
        if(result.ExitCode!=0) throw new Exception(result.StandardOutput+result.StandardError);
    }
}
