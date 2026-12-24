using System.Reflection.PortableExecutable;
using Sharpest.MemoryPrimitives;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MemoryPrimitiveTests
{
    private static string Input(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs",name));

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Source_fill_links_and_executes_in_both_production_entry_points(bool optimize)
    {
        string source=Input("MemoryKernels.sp");
        var library=Compilation.CreateLibrary(new SourceFile("fill.sp",source));
        Assert.True(library.Success,string.Join("\n",library.Diagnostics));
        using var directory=new TestDirectory();
        var toolchain=NativeToolchain.Discover();
        var twoArgument=new NativeToolchain(toolchain.LinkerPath,toolchain.Kernel32Path);
        var dll=await NativeBuild.BuildLibraryAsync(library,Path.Combine(directory.Path,"fill.dll"),
            [new("source_fill","Sharpest.MemoryBench.Kernels.Fill")],optimize,twoArgument);
        Assert.Equal(910,Probe.RunSource(dll.LibraryPath).Count);
        AssertNative(dll.LibraryPath,true);
        var executable=Compilation.Create(new SourceFile("fill.sp",source+
            "static class Program { public static int Main()=>Sharpest.MemoryBench.Kernels.Fill(4097,255); }"));
        var exe=await NativeBuild.BuildAsync(executable,Path.Combine(directory.Path,"fill.exe"),optimize,twoArgument);
        Assert.Equal(Probe.SourceExpected(4097,255),(await ProcessRunner.RunAsync(exe.ExecutablePath,[])).ExitCode);
        AssertNative(exe.ExecutablePath,false);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Backend_intrinsics_preserve_full_buffers_guards_and_overlap(bool optimize)
    {
        using var directory=new TestDirectory();
        var path=await Probe.BuildBackendAsync(Input("MemoryIntrinsics.ll"),Path.Combine(directory.Path,"memory.dll"),optimize);
        _=Probe.Run(path);
        AssertNative(path,true,production:false);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_adjacent_memory_library_fails_before_outputs(bool library)
    {
        using var directory=new TestDirectory();
        string runtime=Path.Combine(directory.Path,"libcmt.lib");
        await File.WriteAllBytesAsync(runtime,[]);
        var toolchain=NativeToolchain.Discover() with {RuntimeLibraryPath=runtime};
        var compilation=FrontendTests.Compile("static class Program { public static int Main()=>7; }");
        string path=Path.Combine(directory.Path,"absent",library ? "small.dll" : "small.exe");
        var error=await Assert.ThrowsAsync<InvalidOperationException>(()=>library
            ? NativeBuild.BuildLibraryAsync(compilation,path,[new("run","Program.Main")],toolchain:toolchain)
            : (Task)NativeBuild.BuildAsync(compilation,path,toolchain:toolchain));
        Assert.Contains("libvcruntime.lib",error.Message);
        Assert.Contains("SHARPEST_NATIVE_RUNTIME_LIB",error.Message);
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Relocated_runtime_libraries_in_a_path_with_spaces_are_supported(bool optimize)
    {
        using var directory=new TestDirectory();
        var discovered=NativeToolchain.Discover();
        string libraries=Path.Combine(directory.Path,"runtime libraries");
        Directory.CreateDirectory(libraries);
        foreach(string name in new[] {"libcmt.lib","libvcruntime.lib"})
            File.Copy(Path.Combine(Path.GetDirectoryName(discovered.RuntimeLibraryPath!)!,name),Path.Combine(libraries,name));
        var toolchain=discovered with {RuntimeLibraryPath=Path.Combine(libraries,"libcmt.lib")};
        var library=Compilation.CreateLibrary(new SourceFile("fill.sp",Input("MemoryKernels.sp")));
        var build=await NativeBuild.BuildLibraryAsync(library,Path.Combine(directory.Path,"fill.dll"),
            [new("source_fill","Sharpest.MemoryBench.Kernels.Fill")],optimize,toolchain);
        Assert.Equal(910,Probe.RunSource(build.LibraryPath).Count);
    }

    private static void AssertNative(string path,bool library,bool production=true)
    {
        using var pe=new PEReader(File.OpenRead(path));
        Assert.False(pe.HasMetadata);
        Assert.Null(pe.PEHeaders.CorHeader);
        Assert.Equal(Machine.Amd64,pe.PEHeaders.CoffHeader.Machine);
        bool initialized=production && NativeCpuStartup.NeedsInitialization(Path.ChangeExtension(path,".obj"));
        Assert.Equal(library && !initialized,pe.PEHeaders.PEHeader!.AddressOfEntryPoint==0);
    }
}
