using System.Reflection;
using System.Runtime.Loader;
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
            Assert.Equal(9360,StringCostProbe.Validate(method.CreateDelegate<StringCostProbe.Five>()).Count);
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
    }
}
