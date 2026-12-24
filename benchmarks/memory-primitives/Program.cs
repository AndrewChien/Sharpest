using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Sharpest.Compiler;
using Sharpest.MemoryPrimitives;

if(args.Length!=3) throw new ArgumentException("Supply new native directory, Rust directory and source directory.");
string root=Path.GetFullPath(args[0]),rust=Path.GetFullPath(args[1]),source=Path.GetFullPath(args[2]);
if(Directory.Exists(root)) throw new IOException("Evidence directory already exists.");
var observations=new List<object>();
foreach(bool optimize in new[] {false,true})
{
    string mode=optimize ? "O2" : "O0",directory=Path.Combine(root,mode);
    Directory.CreateDirectory(directory);
    string kernels=await File.ReadAllTextAsync(Path.Combine(source,"Kernels.sp"));
    var compilation=Compilation.CreateLibrary(new SourceFile("kernels.sp",kernels));
    var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory,"sharpest.dll"),
        [new("source_fill","Sharpest.MemoryBench.Kernels.Fill")],optimize);
    var executable=Compilation.Create(new SourceFile("kernels.sp",kernels+
        "static class Program { public static int Main()=>Sharpest.MemoryBench.Kernels.Fill(4097,255); }"));
    var exe=await NativeBuild.BuildAsync(executable,Path.Combine(directory,"fill.exe"),optimize);
    var result=await ProcessRunner.RunAsync(exe.ExecutablePath,[]);
    if(result.ExitCode!=Probe.SourceExpected(4097,255)) throw new Exception("Native EXE result mismatch.");
    observations.Add(new {Kind="Executable",Mode=mode,result.ExitCode});
    string backend=await Probe.BuildBackendAsync(await File.ReadAllTextAsync(Path.Combine(source,"intrinsics.ll")),
        Path.Combine(directory,"backend.dll"),optimize);
    foreach(string implementation in new[] {"Sharpest","Rust"})
    {
        string binary=implementation=="Sharpest" ? backend : Path.Combine(rust,mode,"rust.dll");
        string sourceBinary=implementation=="Sharpest" ? build.LibraryPath : binary;
        string name=$"{mode}-{implementation}.json.gz";
        using(var file=new FileStream(Path.Combine(root,name),FileMode.CreateNew))
        using(var gzip=new GZipStream(file,CompressionLevel.Optimal))
            JsonSerializer.Serialize(gzip,new {PrimaryBaseline="Rust",FullAcceptance=false,Implementation=implementation,Mode=mode,
                BackendSHA256=Hash(binary),SourceSHA256=Hash(sourceBinary),Backend=Probe.Run(binary),Source=Probe.RunSource(sourceBinary)});
        observations.Add(new {Kind="Library",Mode=mode,Implementation=implementation,Report=name});
    }
}
await File.WriteAllTextAsync(Path.Combine(root,"observations.json"),JsonSerializer.Serialize(observations,new JsonSerializerOptions {WriteIndented=true}));
Console.WriteLine(root);
static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
