using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class Utf8Int32Tests
{
    private static string Library => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","Utf8Parser.sp"));
    private static string Kernels => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","Utf8Int32Kernels.sp"));

    public static IEnumerable<object[]> Cases()
    {
        foreach(string text in new[]{"","0","-0","+0","7","-7","+7","00000000000000000007",
            "-00000000000000000007","2147483647","2147483648","2147483649","-2147483648","-2147483649",
            "+2147483647","+2147483648","0002147483647","-0002147483648","99999999999999999999",
            "-99999999999999999999","+","-","++1","--1","+-1","-+1"," 1","1 ","\t1","1\r\n",
            "1\0","\01","1_0","1.0","1e2","0x10","１２","١٢","−1","\uFEFF1"})
        {
            var bytes=Encoding.UTF8.GetBytes(text);
            var expected=Utf8Int32Probe.Oracle(bytes);
            yield return new object[]{Convert.ToHexString(bytes),expected.Accepted,expected.Value};
        }
        yield return new object[]{"FF",false,0};
        yield return new object[]{"31FF",false,0};
    }

    private static string Program(string hex,bool accepted,int expected) => $$"""
        static class Program
        {
            static int Main()
            {
                byte[] data={{{string.Join(",",Convert.FromHexString(hex))}}};
                int value=123;
                bool ok=Sharpest.Text.Utf8Parser.TryParseInt32(data,out value);
                if (ok!={{(accepted?"true":"false")}} || value!={{expected}}) return 1;
                if (data.Length>0) data[0]=48;
                return 0;
            }
        }
        """;

    [Theory]
    [MemberData(nameof(Cases))]
    public void Hir_parses_boundaries_and_preserves_input_resources(string hex,bool accepted,int expected)
    {
        var compilation=Compiler.Compilation.Create(new("parser.sp",Library),new("test.sp",Program(hex,accepted,expected)));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(0,result.ExitCode);
        int length=hex.Length/2;
        Assert.Equal(length==0?0:1,result.AllocationCount);
        Assert.Equal(result.AllocationCount,result.DropCount);
        Assert.Equal(length,result.TotalAllocatedPayloadBytes);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Same_source_preserves_CSharp_results(string hex,bool accepted,int expected) =>
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(Program(hex,accepted,expected),Library));

    [Fact]
    public void Actual_CSharp_library_passes_exhaustive_short_and_generated_inputs()
    {
        var compiler=CSharpCompilation.Create("Int32Reference_"+Guid.NewGuid().ToString("N"),
            new[]{Library,Kernels}.Select(s=>CSharpSyntaxTree.ParseText(s,new CSharpParseOptions(LanguageVersion.CSharp12))),
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,optimizationLevel:OptimizationLevel.Release));
        using var buffer=new MemoryStream();
        var emitted=compiler.Emit(buffer);
        Assert.True(emitted.Success,string.Join("\n",emitted.Diagnostics));
        buffer.Position=0;
        var context=new AssemblyLoadContext("Int32Reference",isCollectible:true);
        try {
            var type=context.LoadFromStream(buffer).GetType("Sharpest.Int32Parsing.Kernels")!;
            Check(Utf8Int32Probe.Validate(type.GetMethod("Packed",BindingFlags.Static|BindingFlags.Public)!.CreateDelegate<Utf8Int32Probe.Packed>(),
                type.GetMethod("Zeros",BindingFlags.Static|BindingFlags.Public)!.CreateDelegate<Utf8Int32Probe.Zeros>(),"CSharp"));
        } finally { context.Unload(); }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_library_passes_the_same_probe(bool optimize)
    {
        var compilation=Compiler.Compilation.CreateLibrary(new("parser.sp",Library),new("kernels.sp",Kernels));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"parser.dll"),
            [new("packed","Sharpest.Int32Parsing.Kernels.Packed"),new("zeros","Sharpest.Int32Parsing.Kernels.Zeros")],optimize);
        Check(Utf8Int32Probe.Run(build.LibraryPath,optimize?"SharpestO2":"SharpestO0"));
    }

    private static void Check(Utf8Int32Probe.Report report)
    {
        Assert.Equal(98719,report.PackedCases);
        Assert.Equal(report.PackedCases,report.Accepted+report.Rejected);
        Assert.Equal(48,report.Outputs.Count);
    }
}
