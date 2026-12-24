using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StringBlockTests
{
    private static string Input(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs",name+".sp"));

    [Fact]
    public void Shared_csharp_validator_preserves_slice_and_error_boundaries()
    {
        var compiler=CSharpCompilation.Create("StringBlocks_"+Guid.NewGuid().ToString("N"),
            new[] {Input("Utf8"),Input("StringBoundary")}.Select(s=>CSharpSyntaxTree.ParseText(s)),
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,checkOverflow:false,optimizationLevel:OptimizationLevel.Release));
        using var buffer=new MemoryStream();
        var emitted=compiler.Emit(buffer);
        Assert.True(emitted.Success,string.Join("\n",emitted.Diagnostics));
        buffer.Position=0;
        var context=new AssemblyLoadContext("StringBlocks",isCollectible:true);
        try
        {
            var method=context.LoadFromStream(buffer).GetType("Sharpest.StringBench.Boundary")!.GetMethod("Prefix",BindingFlags.Static|BindingFlags.Public)!;
            var prefix=method.CreateDelegate<StringCostProbe.Five>();
            Assert.Equal(9360,StringCostProbe.Validate(prefix).Count);
            Assert.Equal(168960,StringCostProbe.ValidateInvalidBytes(prefix));
        }
        finally {context.Unload();}
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_validator_and_strings_preserve_block_boundaries(bool optimize)
    {
        var compilation=Compiler.Compilation.CreateLibrary(new("utf8.sp",Input("Utf8")),
            new("boundary.sp",Input("StringBoundary")),new("costs.sp",Input("StringCostKernels")));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"boundaries.dll"),
            [new("prefix","Sharpest.StringBench.Boundary.Prefix"),new("construct","Sharpest.StringBench.CostKernels.Construct"),
             new("compare","Sharpest.StringBench.CostKernels.Compare")],optimize);
        _=StringCostProbe.Run(build.LibraryPath);
        Assert.Equal(168960,StringCostProbe.RunInvalidBytes(build.LibraryPath));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_equality_checks_every_byte_position_in_blocks_and_tails(bool optimize)
    {
        var compilation=Compiler.Compilation.CreateLibrary(new SourceFile("blocks.sp",Input("StringBlockKernels")));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"blocks.dll"),
            [new("compare_at","Sharpest.StringBench.BlockKernels.CompareAt")],optimize);
        var module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var compare=Marshal.GetDelegateForFunctionPointer<Utf8Probe.Three>(NativeLibrary.GetExport(module,"compare_at"));
            foreach(int length in Enumerable.Range(0,130).Concat(new[] {191,192,193,255,256,257,511,512,513}))
            for(int index=-1;index<length;index++)
            foreach(int difference in new[] {1,64,127})
                Assert.Equal(index<0 ? 1 : 0,compare(length,index,difference));
        }
        finally {NativeLibrary.Free(module);}
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_equality_checks_multibyte_differences_in_large_blocks(bool optimize)
    {
        var compilation=Compiler.Compilation.CreateLibrary(new SourceFile("blocks.sp",Input("StringBlockKernels")));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"unicode.dll"),
            [new("compare_utf8","Sharpest.StringBench.BlockKernels.CompareUtf8At")],optimize);
        var module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var compare=Marshal.GetDelegateForFunctionPointer<Utf8Probe.Three>(NativeLibrary.GetExport(module,"compare_utf8"));
            foreach(int scalars in Enumerable.Range(0,34).Concat(new[] {47,48,49,63,64,65,127,128,129}))
            for(int index=-1;index<scalars;index++)
            foreach(int difference in new[] {1,31,63})
                Assert.Equal(index<0 ? 1 : 0,compare(scalars,index,difference));
        }
        finally {NativeLibrary.Free(module);}
    }
}
