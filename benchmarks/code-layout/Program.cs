using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

string mode=args[0], root=Path.GetFullPath(args[1]), implementation=args[2];
int index=int.Parse(args[3]);
string binary=Path.Combine(root,"native",implementation,"append.dll");
var metadata=new Dictionary<string,object?>
{
    ["PrimaryBaseline"]="Rust",["FullAcceptance"]=false,["CompilerChanged"]=false,
    ["Mode"]=mode,["Implementation"]=implementation,["ProcessIndex"]=index,
    ["PID"]=Environment.ProcessId,["ProcessStartUtc"]=Process.GetCurrentProcess().StartTime.ToUniversalTime().ToString("o"),
    ["RecordedAt"]=DateTimeOffset.Now.ToString("o"),["HostSHA256"]=Hash(typeof(LayoutProbe).Assembly.Location),
    ["BinarySHA256"]=Hash(binary),["HostRuntime"]=RuntimeInformation.FrameworkDescription,
    ["StopwatchFrequency"]=Stopwatch.Frequency,["TieredCompilation"]=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
    ["TieredPGO"]=Environment.GetEnvironmentVariable("DOTNET_TieredPGO"),["ServerGC"]=System.Runtime.GCSettings.IsServerGC
};
nint module=NativeLibrary.Load(binary);
try
{
    metadata["Before"]=State();
    if(mode=="check") metadata["Outputs"]=StringAppendProbe.Run(binary,implementation);
    else if(mode=="costs")
    {
        string host=Path.Combine(root,"timing-host/Host.dll");
        metadata["WarmupsPerCase"]=10;metadata["SamplesPerCase"]=15;metadata["TimingHostSHA256"]=Hash(host);
        metadata["Samples"]=Assembly.LoadFrom(host).GetType("AppendMeasure")!.GetMethod("Timing")!.Invoke(null,[binary,index]);
    }
    else throw new ArgumentException("check|costs required.");
    metadata["After"]=State();
}
finally { NativeLibrary.Free(module); }
metadata["CompletedAt"]=DateTimeOffset.Now.ToString("o");
using var file=new FileStream(args[4],FileMode.CreateNew);
using var gzip=new GZipStream(file,CompressionLevel.Optimal);
JsonSerializer.Serialize(gzip,metadata);

object? State()
{
    if(implementation=="Rust") return null;
    string mapping=File.ReadAllText(Path.ChangeExtension(binary,".map"));
    int Read(string name)
    {
        long address=Convert.ToInt64(Regex.Match(mapping,@"\b"+name+@"\s+([0-9a-fA-F]{16})").Groups[1].Value,16);
        return Marshal.ReadInt32(module+(nint)(address-0x180000000));
    }
    return new {IsaAvailable=Read("__isa_available"),Favor=Read("__favor")};
}
static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
static class LayoutProbe { }
