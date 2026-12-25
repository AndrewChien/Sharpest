using Sharpest.Compiler;
using TinyCsvParser.TypeConverters;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class Utf16Int32Tests
{
    private static string Library=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","Utf16Parser.sp"));
    private static string Kernels=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","Utf16Int32Kernels.sp"));
    public static IEnumerable<object[]> Cases()=>Utf16Int32Probe.Boundaries().Select(text=>new object[]{
        string.Join("",text.Select(c=>((int)c).ToString("X4")))});

    private static string Program(string hex)
    {
        char[] input=Enumerable.Range(0,hex.Length/4).Select(i=>(char)Convert.ToInt32(hex.Substring(i*4,4),16)).ToArray();
        bool expected=new Int32Converter().TryConvert(input,out int value);
        return "using System;static class Program{static int Main(){char[] input={"+
            string.Join(",",input.Select(c=>"(char)"+(int)c))+"};int value=123;bool ok=Sharpest.Text.Utf16Parser.TryParseInt32(input,out value);"+
            "if(ok!="+(expected?"true":"false")+"||value!="+value+")return 1;if(input.Length>0)input[0]='x';return 0;}}";
    }

    [Theory] [MemberData(nameof(Cases))]
    public void Hir_matches_original_default_converter_and_preserves_input_ownership(string hex)
    {
        var c=Compilation.Create(new("parser.sp",Library),new("program.sp",Program(hex)));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var r=c.InterpretWithResources();Assert.Equal(0,r.ExitCode);
        Assert.Equal(hex.Length==0?0:1,r.AllocationCount);Assert.Equal(r.AllocationCount,r.DropCount);
        Assert.Equal(hex.Length/2,r.TotalAllocatedPayloadBytes);
    }

    [Theory] [MemberData(nameof(Cases))]
    public void Same_source_matches_actual_CSharp(string hex)=>Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(Program(hex),Library));

    [Fact]
    public void Actual_CSharp_library_matches_original_over_complete_code_unit_domain()
    {
        var report=Utf16Int32Probe.Validate(Sharpest.Text.Utf16Parser.TryParseInt32,"CSharp");
        Assert.True(report.Inputs>430000);Assert.Equal(report.Inputs,report.Accepted+report.Rejected);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_library_matches_original_and_allows_overlapping_foreign_output(bool optimize)
    {
        var c=Compilation.CreateLibrary(new("parser.sp",Library),new("kernels.sp",Kernels));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();
        var built=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"utf16-parse.dll"),
            [new("parse_utf16","Sharpest.Utf16Int32.Kernels.Parse"),new("buffer","Sharpest.Utf16Int32.Kernels.Buffer")],optimize);
        Assert.True(Utf16Int32Probe.Run(built.LibraryPath,optimize?"SharpestO2":"SharpestO0").Inputs>430000);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Csv_fields_convert_without_transcoding_and_survive_scratch_reuse_and_reset(bool optimize)
    {
        string source=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","CsvInt32Program.sp"));
        var modules=new[]{"CsvMappingError","CsvFieldRange","CsvOptions","CsvTokenizer","CsvBufferReader"}
            .Select(name=>new SourceFile(name+".sp",File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","TinyCsvParser",name+".sp"))));
        var c=Compilation.Create([..modules,new("parser.sp",Library),new("program.sp",source)]);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Equal(0,c.Interpret());
        using var directory=new TestDirectory();
        var built=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"csv-int32.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(built.ExecutablePath,[])).ExitCode);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        string Shared(string body)=>"using System;"+Library.Replace("using System;","")+
            "static class Program{public static int Main(){"+body+"return 0;}}";
        yield return (Shared("char[] input=new char[0];int value=123;if(Sharpest.Text.Utf16Parser.TryParseInt32(input,out value)||value!=0)return 1;"),[]);
        yield return (Shared("char[] input={'1',' ',(char)0};int value;if(!Sharpest.Text.Utf16Parser.TryParseInt32(input,out value)||value!=1)return 1;input[0]='x';if(Sharpest.Text.Utf16Parser.TryParseInt32(input,out value)||value!=0)return 2;"),["a1:6","d1"]);
        yield return (Shared("char[] input={'-','2','1','4','7','4','8','3','6','4','8'};int value;if(!Sharpest.Text.Utf16Parser.TryParseInt32(input,out value)||value!=-2147483648)return 1;input=new char[]{'1',(char)0,' '};if(Sharpest.Text.Utf16Parser.TryParseInt32(input,out value)||value!=0)return 2;"),["a1:22","a2:6","d1","d2"]);
    }
}
