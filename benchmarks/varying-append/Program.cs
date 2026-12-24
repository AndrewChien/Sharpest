using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sharpest.Compiler;

string mode=args[0],root=Path.GetFullPath(args[1]),implementation=args[2],output=args[4];
int index=int.Parse(args[3]);
var metadata=new Dictionary<string,object?>
{
    ["PrimaryBaseline"]="Rust",["FullAcceptance"]=false,["Mode"]=mode,["Implementation"]=implementation,["ProcessIndex"]=index,
    ["PID"]=Environment.ProcessId,["ProcessStartUtc"]=Process.GetCurrentProcess().StartTime.ToUniversalTime().ToString("o"),
    ["RecordedAt"]=DateTimeOffset.Now.ToString("o"),["HostSHA256"]=Bench.Hash(typeof(Bench).Assembly.Location),
    ["CompilerSHA256"]=Bench.Hash(typeof(Compilation).Assembly.Location),["HostRuntime"]=RuntimeInformation.FrameworkDescription,
    ["RequestedPasses"]=Environment.GetEnvironmentVariable("SHARPEST_LLVM_PASSES"),
    ["StopwatchFrequency"]=Stopwatch.Frequency,["TieredCompilation"]=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
    ["TieredPGO"]=Environment.GetEnvironmentVariable("DOTNET_TieredPGO"),["ServerGC"]=System.Runtime.GCSettings.IsServerGC
};
string native=Path.Combine(root,"native",implementation);
string binary=Path.Combine(native,"O2/render.dll");
if(mode=="build")
{
    string source=File.ReadAllText(Path.Combine(root,"sources/benchmarks/varying-append/Kernels.sp"));
    foreach(bool optimize in new[]{false,true})
    {
        string directory=Path.Combine(native,optimize ? "O2" : "O0");Directory.CreateDirectory(directory);
        if(implementation=="Rust")
        {
            var result=await ProcessRunner.RunAsync("rustc",[Path.Combine(root,"sources/benchmarks/varying-append/kernels.rs"),
                "--crate-name","render","--crate-type","cdylib","--edition","2024","--target","x86_64-pc-windows-msvc",
                "-C","opt-level="+(optimize ? "2" : "0"),"-C","panic=abort","-C","target-cpu=x86-64",
                "--emit=link,llvm-ir,asm","--out-dir",directory]);
            if(result.ExitCode!=0) throw new Exception(result.StandardOutput+result.StandardError);
        }
        else
        {
            var compilation=Compilation.CreateLibrary(new SourceFile("Kernels.sp",source));
            if(!compilation.Success) throw new Exception(string.Join("\n",compilation.Diagnostics));
            await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory,"render.dll"),[new("render","VaryingKernels.Run")],optimize);
        }
    }
    if(implementation=="Current")
    {
        Directory.CreateDirectory(Path.Combine(root,"backend-inputs"));
        foreach(string kind in new[]{"scalar","dynamic"})
        foreach(int functions in Bench.ModuleSizes)
        {
            string key=kind+"-"+functions;
            string wrappers="public static class Many { "+string.Join(" ",Enumerable.Range(0,functions).Select(i=>
                $"public static int Run{i}(int n,int p) => {(kind=="dynamic" ? "LengthKernels" : "ScalarKernels")}.Run(n+{i},p);"))+" }";
            var compilation=Compilation.CreateLibrary(new("Kernels.sp",source),new("Many.sp",wrappers),
                new("LengthKernels.sp",File.ReadAllText(Path.Combine(root,"sources/benchmarks/append-lengths/Kernels.sp"))),
                new("ScalarKernels.sp","public static class ScalarKernels { public static int Run(int n,int p) { int sum=0; for(int i=0;i<n;i++) sum=(sum+i)^p; return sum; } }"));
            if(!compilation.Success) throw new Exception(string.Join("\n",compilation.Diagnostics));
            await File.WriteAllTextAsync(Path.Combine(root,$"backend-inputs/{key}.sp"),wrappers);
            await File.WriteAllTextAsync(Path.Combine(root,$"backend-inputs/{key}.ll"),compilation.EmitLibraryLlvm(
                Enumerable.Range(0,functions).Select(i=>new NativeExport("run"+i,"Many.Run"+i)).ToArray()));
        }
    }
    metadata["Binaries"]=new[]{"O0","O2"}.ToDictionary(level=>level+"/render.dll",level=>Bench.Hash(Path.Combine(native,level,"render.dll")));
}
else if(mode=="check")
{
    var rows=new List<object>();
    foreach(string level in new[]{"O0","O2"})
    {
        string path=Path.Combine(native,level,"render.dll");nint module=NativeLibrary.Load(path);
        try
        {
            var kernel=Bench.Load(module);
            foreach(int profile in Enumerable.Range(0,4))
            foreach(int count in Enumerable.Range(0,34).Concat(new[]{63,64,65,127,128,129,257,4096}))
            {
                int actual=kernel(count,profile);
                if(actual!=Bench.Expected(count,profile)) throw new Exception("Correctness output mismatch.");
                rows.Add(new {Level=level,Count=count,Profile=profile,Actual=actual,BinarySHA256=Bench.Hash(path)});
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
        var cases=(from profile in Enumerable.Range(0,4) from count in new[]{257,4096}
                   select new {Count=count,Profile=profile,Calls=count==257 ? 128 : 8,Expected=Bench.Expected(count,profile)}).ToArray();
        foreach(var c in cases) for(int i=0;i<10;i++)
            if(kernel(c.Count,c.Profile)!=c.Expected) throw new Exception("Warmup output mismatch.");
        var rows=new List<object>();var random=new Random(710893+index);
        for(int sample=0;sample<15;sample++)
        foreach(var c in cases.OrderBy(_=>random.Next()))
        {
            var values=new int[c.Calls];int[] before=Bench.Collections();
            long allocated=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            for(int i=0;i<values.Length;i++) values[i]=kernel(c.Count,c.Profile);
            long ticks=Stopwatch.GetTimestamp()-start;allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
            int[] collections=Bench.Collections().Zip(before,(a,b)=>a-b).ToArray();
            if(values.Any(v=>v!=c.Expected)) throw new Exception("Timed output mismatch.");
            var bytes=new byte[values.Length*4];Buffer.BlockCopy(values,0,bytes,0,bytes.Length);
            rows.Add(new {c.Count,c.Profile,Index=sample,c.Calls,ElapsedTicks=ticks,ManagedAllocatedBytes=allocated,
                ManagedCollections=collections,OutputsLittleEndianBase64=Convert.ToBase64String(bytes)});
        }
        metadata["Rows"]=rows;
    }
    finally { NativeLibrary.Free(module); }
}
else if(mode=="heap")
{
    metadata["BinarySHA256"]=Bench.Hash(binary);
    metadata["Rows"]=(from profile in Enumerable.Range(0,4) from count in new[]{0,1,2,7,8,9,257,4096}
        select new {Count=count,Profile=profile,Observation=HeapObservation.RunBuffer(binary,"render",count,profile)}).ToArray();
}
else if(mode=="backend")
{
    metadata["WarmupsPerCase"]=2;metadata["SamplesPerCase"]=5;
    metadata["RequestedPasses"]=Environment.GetEnvironmentVariable("SHARPEST_LLVM_PASSES");
    string directory=Path.Combine(root,"backend",index+"-"+implementation);Directory.CreateDirectory(directory);
    var inputs=(from kind in new[]{"scalar","dynamic"} from n in Bench.ModuleSizes select kind+"-"+n)
        .ToDictionary(key=>key,key=>File.ReadAllText(Path.Combine(root,$"backend-inputs/{key}.ll")));
    var selected=new Dictionary<string,int>();
    foreach(var (key,ir) in inputs)
    {
        for(int warm=0;warm<2;warm++)
            NativeLlvm.EmitObject(ir,Path.Combine(directory,$"warm-{key}.obj"),true,
                codegenIrPath:warm==1 ? Path.Combine(directory,$"{key}.codegen.ll") : null);
        string codegen=File.ReadAllText(Path.Combine(directory,$"{key}.codegen.ll"));
        selected[key]=Regex.Matches(codegen,@"^define .*?^\}",RegexOptions.Multiline|RegexOptions.Singleline)
            .Count(m=>m.Value.Contains("!sharpest.dynamic.append"));
        if((selected[key]>0)!=key.StartsWith("dynamic-")) throw new Exception("Backend marker coverage mismatch.");
    }
    var rows=new List<object>();var random=new Random(230719+index);
    for(int sample=0;sample<5;sample++)
    foreach(string key in inputs.Keys.OrderBy(_=>random.Next()))
    {
        string path=Path.Combine(directory,$"{key}-{sample}.obj");int[] before=Bench.Collections();
        long allocated=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
        NativeLlvm.EmitObject(inputs[key],path,true);
        long ticks=Stopwatch.GetTimestamp()-start;allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
        int[] collections=Bench.Collections().Zip(before,(a,b)=>a-b).ToArray();
        rows.Add(new {Module=key,SelectedFunctions=selected[key],Index=sample,ElapsedTicks=ticks,
            ManagedAllocatedBytes=allocated,ManagedCollections=collections,
            InputSHA256=Bench.Hash(Path.Combine(root,$"backend-inputs/{key}.ll")),ObjectSHA256=Bench.Hash(path),ObjectBytes=new FileInfo(path).Length});
    }
    metadata["Rows"]=rows;
}
else throw new ArgumentException("build|check|costs|heap|backend required.");
metadata["CompletedAt"]=DateTimeOffset.Now.ToString("o");
using var file=new FileStream(output,FileMode.CreateNew);
using var gzip=new GZipStream(file,CompressionLevel.Optimal);JsonSerializer.Serialize(gzip,metadata);

static class Bench
{
    public static readonly int[] ModuleSizes=[1,8,32];
    public static readonly string[][] Pieces=[
        ["","INFO"," ","worker","=","42","\n","job=ok"],
        ["","中","任务完成","😀","e\u0301","\0","é","ok"],
        ["","a","abc","1234567","123456789","abcdefghijklmno","abcdefghijklmnop","abcdefghijklmnopq"],
        ["","abc","123456789","abcdefghijklmnopq",new('x',31),new('y',65),new('z',257),new('w',1025)]];
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int Kernel(int count,int profile);
    public static Kernel Load(nint module)=>Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"render"));
    public static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    public static int[] Collections()=>[GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)];
    public static int Expected(int count,int profile)
    {
        byte[] bytes=Encoding.UTF8.GetBytes(string.Join("|",Enumerable.Range(0,count).Select(i=>Pieces[profile][(i*5+profile)&7])));
        int hash=17;foreach(byte value in bytes) hash=unchecked(hash*16777619)^value;
        return (hash^bytes.Length)&int.MaxValue;
    }
}
