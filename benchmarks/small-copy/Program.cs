using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Sharpest.Compiler;
using Sharpest.MemoryPrimitives;

string mode=args[0],root=Path.GetFullPath(args[1]),implementation=args[2];
int index=int.Parse(args[3]);
var metadata=new Dictionary<string,object?>
{
    ["PrimaryBaseline"]="Rust",["FullAcceptance"]=false,["Mode"]=mode,["Implementation"]=implementation,["ProcessIndex"]=index,
    ["PID"]=Environment.ProcessId,["ProcessStartUtc"]=Process.GetCurrentProcess().StartTime.ToUniversalTime().ToString("o"),
    ["RecordedAt"]=DateTimeOffset.Now.ToString("o"),["HostSHA256"]=Hash(typeof(SmallCopyBench).Assembly.Location),
    ["CompilerSHA256"]=Hash(typeof(Compilation).Assembly.Location),["HostRuntime"]=RuntimeInformation.FrameworkDescription,
    ["StopwatchFrequency"]=Stopwatch.Frequency,["TieredCompilation"]=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
    ["TieredPGO"]=Environment.GetEnvironmentVariable("DOTNET_TieredPGO"),["ServerGC"]=System.Runtime.GCSettings.IsServerGC
};
if(mode=="build")
{
    var builds=new List<object>();
    var compilation=Compilation.CreateLibrary(new SourceFile("append.sp",File.ReadAllText(Path.Combine(root,"sources/benchmarks/strings/AppendKernels.sp"))));
    var exports=new[]{"append","concat_loop","self_append","dynamic_append"}.Zip(new[]{"Append","ConcatLoop","SelfAppend","DynamicAppend"},
        (name,method)=>new NativeExport(name,"Sharpest.StringBench.AppendKernels."+method)).ToArray();
    foreach(bool optimize in new[]{false,true})
    {
        string level=optimize ? "O2" : "O0",directory=Path.Combine(root,"native/Candidate",level);
        Directory.CreateDirectory(directory);
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory,"append.dll"),exports,optimize);
        string guard=await SmallCopyProbe.BuildAsync(Path.Combine(directory,"guard.dll"),optimize);
        builds.Add(new {Level=level,BinarySHA256=Hash(build.LibraryPath),ObjectSHA256=Hash(build.ObjectPath),GuardSHA256=Hash(guard)});
    }
    metadata["Builds"]=builds;
}
else if(mode=="check")
{
    metadata["Observations"]=new[]{"O0","O2"}.Select(level=>new
    {
        Level=level,BinarySHA256=Hash(Path.Combine(root,$"native/Candidate/{level}/append.dll")),
        GuardSHA256=Hash(Path.Combine(root,$"native/Candidate/{level}/guard.dll")),
        Strings=StringAppendProbe.Run(Path.Combine(root,$"native/Candidate/{level}/append.dll"),implementation),
        Buffers=SmallCopyProbe.Run(Path.Combine(root,$"native/Candidate/{level}/guard.dll"))
    }).ToArray();
}
else if(mode=="costs")
{
    string binary=Path.Combine(root,"native",implementation,implementation=="Candidate" ? "O2/append.dll" : "append.dll");
    string timingHost=Path.Combine(root,"timing-host/Host.dll");
    metadata["BinarySHA256"]=Hash(binary);metadata["TimingHostSHA256"]=Hash(timingHost);
    metadata["WarmupsPerCase"]=10;metadata["SamplesPerCase"]=15;
    metadata["Samples"]=Assembly.LoadFrom(timingHost).GetType("AppendMeasure")!.GetMethod("Timing")!.Invoke(null,[binary,index]);
}
else throw new ArgumentException("build|check|costs required.");
metadata["CompletedAt"]=DateTimeOffset.Now.ToString("o");
using var file=new FileStream(args[4],FileMode.CreateNew);
using var gzip=new GZipStream(file,CompressionLevel.Optimal);
JsonSerializer.Serialize(gzip,metadata);
static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
static class SmallCopyBench { }
