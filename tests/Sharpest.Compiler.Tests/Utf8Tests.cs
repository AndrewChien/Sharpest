using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;
using Xunit.Abstractions;

namespace Sharpest.Compiler.Tests;

public sealed class Utf8Tests(ITestOutputHelper output)
{
    private static string Library => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","Utf8.sp"));
    private static string Kernels => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","Utf8Kernels.sp"));

    public static IEnumerable<object[]> Cases()
    {
        foreach (var (hex,count,error) in new (string,int,int)[]
        {
            ("",0,-1),("00",1,-1),("7F",1,-1),("C280",1,-1),("DFBF",1,-1),
            ("E0A080",1,-1),("ED9FBF",1,-1),("EE8080",1,-1),("EFBFBF",1,-1),
            ("F0908080",1,-1),("F48FBFBF",1,-1),("EFBBBF",1,-1),("65CC81",2,-1),
            ("0041C3A9E4B8ADF09F988065CC81EFBBBFEFBFBF",9,-1),
            ("80",0,0),("BF",0,0),("C080",0,0),("C1BF",0,0),("C2",0,0),("C27F",0,0),
            ("E09F80",0,0),("EDA080",0,0),("EDBFBF",0,0),("E0A0",0,0),
            ("F08FBFBF",0,0),("F4908080",0,0),("F5808080",0,0),("FF",0,0),
            ("F09080",0,0),("F09080C0",0,0),("41E4B8",0,1),("C3A980",0,2),
            ("41F09F9880E08080",0,5),("414200C2FF",0,3)
        }) yield return [hex,count,error];
        foreach (var (hex,count,error) in SequenceCases) yield return [hex,count,error];
    }

    private static readonly (string Hex,int Count,int Error)[] SequenceCases=
    [
        ("C280DFBF",2,-1),("E0A080ED9FBFEE8080EFBFBF",4,-1),
        ("F0908080F48FBFBF",2,-1),("C2800041E4B8ADF09F9880",5,-1),
        ("C28080",0,2),("E4B8ADC2",0,3),("F09F9880E0A0",0,4),
        ("C280E4B8ADF09080",0,5),("E4B8ADC080",0,3),
        ("F09F9880E09F80",0,4),("C280EDA080",0,2),
        ("E4B8ADF08FBFBF",0,3),("F09F9880F4908080",0,4),
        ("C280F5808080",0,2),("E4B8ADF0907F80",0,3),
        ("F09F9880E0A0C0",0,4),("C280E4B8ADC241",0,5)
    ];

    private static string Program(string hex, int expectedCount, int expectedError)
    {
        var bytes=Convert.FromHexString(hex);
        var scalars=new List<int>();
        int offset=0;
        while (offset<bytes.Length)
        {
            var decoded=Utf8Probe.DecodeOracle(bytes,offset);
            if (decoded<0) break;
            scalars.Add(decoded&0x1FFFFF);
            offset+=decoded>>21;
        }
        return $$"""
            static class Program
            {
                static int Main()
                {
                    byte[] bytes={{{string.Join(",",bytes)}}};
                    System.ReadOnlySpan<byte> data=bytes;
                    int count,error;
                    bool valid=Sharpest.Text.Utf8.TryCountRunes(data,out count,out error);
                    if (valid!={{(expectedError<0 ? "true" : "false")}} || count!={{expectedCount}} || error!={{expectedError}}) return 1;
                    int[] expected={{{string.Join(",",scalars)}}};
                    int offset=0,scalar;
                    for (int i=0;i<expected.Length;i++)
                        if (!Sharpest.Text.Utf8.TryDecodeNext(data,ref offset,out scalar) || scalar!=expected[i]) return 2;
                    int saved=offset;
                    if (Sharpest.Text.Utf8.TryDecodeNext(data,ref offset,out scalar) || scalar!=0 || offset!=saved) return 3;
                    offset=-1;
                    if (Sharpest.Text.Utf8.TryDecodeNext(data,ref offset,out scalar) || scalar!=0 || offset!=-1) return 4;
                    offset=2147483647;
                    if (Sharpest.Text.Utf8.TryDecodeNext(data,ref offset,out scalar) || scalar!=0 || offset!=2147483647) return 5;
                    return 0;
                }
            }
            """;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Reference_execution_checks_utf8_and_failure_outputs(string hex, int count, int error)
    {
        var compilation=Compiler.Compilation.Create(new("utf8.sp",Library),new("test.sp",Program(hex,count,error)));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(0,compilation.Interpret());
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Library_source_preserves_csharp_behavior(string hex, int count, int error) =>
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(Program(hex,count,error),Library));

    [Fact]
    public void Actual_csharp_library_decodes_all_scalars_and_rejects_bad_sequences()
    {
        var compiler=CSharpCompilation.Create("Utf8Reference_"+Guid.NewGuid().ToString("N"),
            new[] { Library,Kernels }.Select(s=>CSharpSyntaxTree.ParseText(s,new CSharpParseOptions(LanguageVersion.CSharp12))),
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,checkOverflow:false,optimizationLevel:OptimizationLevel.Release));
        using var buffer=new MemoryStream();
        var emitted=compiler.Emit(buffer);
        Assert.True(emitted.Success,string.Join("\n",emitted.Diagnostics));
        buffer.Position=0;
        var context=new AssemblyLoadContext("Utf8Reference",isCollectible:true);
        try
        {
            var type=context.LoadFromStream(buffer).GetType("Sharpest.TextBench.Kernels")!;
            T Method<T>(string name) where T:Delegate => type.GetMethod(name,BindingFlags.Static|BindingFlags.Public)!.CreateDelegate<T>();
            CheckReport(Utf8Probe.Validate(Method<Utf8Probe.Three>("Decode4"),Method<Utf8Probe.Three>("Count4"),
                Method<Utf8Probe.Two>("Scan"),Method<Utf8Probe.Two>("Sum"),"CSharp"));
        }
        finally { context.Unload(); }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Actual_native_library_decodes_all_scalars_and_rejects_bad_sequences(bool optimize)
    {
        var compilation=Compiler.Compilation.CreateLibrary(new("utf8.sp",Library),new("kernels.sp",Kernels));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"utf8.dll"),
            [new("decode4","Sharpest.TextBench.Kernels.Decode4"),new("count4","Sharpest.TextBench.Kernels.Count4"),
             new("scan","Sharpest.TextBench.Kernels.Scan"),new("sum","Sharpest.TextBench.Kernels.Sum")],optimize);
        CheckReport(Utf8Probe.Run(build.LibraryPath,optimize ? "SharpestO2" : "SharpestO0"));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_whole_buffer_validation_preserves_errors_after_valid_sequences(bool optimize)
    {
        var checks=SequenceCases.Select((c,i)=>
            "if (Check(new byte[]{"+string.Join(",",Convert.FromHexString(c.Hex))+"},"+c.Count+","+c.Error+")!=0) return "+(i+1)+";");
        var source="static class Program { static int Main() {"+string.Join("\n",checks)+"return 0; }"+"""
            static int Check(byte[] bytes,int expectedCount,int expectedError)
            {
                int count,error;
                bool valid=Sharpest.Text.Utf8.TryCountRunes(bytes,out count,out error);
                return valid==(expectedError<0) && count==expectedCount && error==expectedError ? 0 : 1;
            }
            }
            """;
        var compilation=Compiler.Compilation.Create(new("utf8.sp",Library),new("sequences.sp",source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"sequences.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    private void CheckReport(Utf8Probe.Report report)
    {
        Assert.Equal(1112064,report.ValidScalars);
        Assert.Equal(65793,report.ShortInputs);
        Assert.Equal(276480,report.BoundaryInputs);
        Assert.Equal(100000,report.RandomInputs);
        Assert.Equal(1554337,report.DecodeChecks);
        Assert.Equal(report.DecodeChecks,report.CountChecks);
        Assert.Equal(180,report.Outputs.Count);
        output.WriteLine(System.Text.Json.JsonSerializer.Serialize(report));
    }

    [Theory]
    [InlineData("")]
    [InlineData("41")]
    [InlineData("E4B8AD")]
    [InlineData("41FF")]
    [InlineData("0041C3A9E4B8ADF09F988065CC81")]
    public void Borrowed_text_operations_allocate_only_the_input_buffer(string hex)
    {
        var bytes=Convert.FromHexString(hex);
        var source="static class Program { static int Main() { byte[] data={"+string.Join(",",bytes)+
            "}; int count,error; Sharpest.Text.Utf8.TryCountRunes(data,out count,out error); return count; } }";
        var compilation=Compiler.Compilation.Create(new("utf8.sp",Library),new("test.sp",source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(bytes.Length==0 ? 0 : 1,result.AllocationCount);
        Assert.Equal(result.AllocationCount,result.DropCount);
        Assert.Equal(bytes.Length,result.TotalAllocatedPayloadBytes);
        Assert.Equal(bytes.Length,result.PeakLivePayloadBytes);
    }
}
