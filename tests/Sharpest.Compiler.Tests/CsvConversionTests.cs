using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CsvConversionTests
{
    private static string Library=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","Utf16Parser.sp"));
    private static string Kernels=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","CsvConversionKernels.sp"));
    public static IEnumerable<object[]> Cases()=>CsvConversionProbe.Boundaries().Distinct().Select(text=>new object[]{
        string.Join("",text.Select(c=>((int)c).ToString("X4")))});

    private static string Program(string hex)
    {
        char[] input=Enumerable.Range(0,hex.Length/4).Select(i=>(char)Convert.ToInt32(hex.Substring(i*4,4),16)).ToArray();
        string checks=string.Concat(Enumerable.Range(0,3).Select(mode=>{
            int status=CsvConversionProbe.Original(input,mode,out int value);
            return "value=123;if(CsvConversions.Convert(input,"+mode+",out value)!="+status+"||value!="+value+")return "+(mode+1)+";";
        }));
        return "using System;static class Program{static int Main(){char[] input={"+
            string.Join(",",input.Select(c=>"(char)"+(int)c))+"};int value;"+checks+"if(input.Length>0)input[0]='x';return 0;}}";
    }

    [Theory] [MemberData(nameof(Cases))]
    public void Hir_matches_default_converters_and_returns_input_permissions(string hex)
    {
        var c=Compilation.Create(new("parser.sp",Library),new("kernels.sp",Kernels),new("program.sp",Program(hex)));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(0,result.ExitCode);
        Assert.Equal(hex.Length==0?0:1,result.AllocationCount);Assert.Equal(result.AllocationCount,result.DropCount);
        Assert.Equal(hex.Length/2,result.TotalAllocatedPayloadBytes);
    }

    [Theory] [MemberData(nameof(Cases))]
    public void Same_source_matches_actual_CSharp(string hex)=>Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(
        "using Sharpest.Text;"+Program(hex)+Kernels.Replace("using System;","").Replace("using Sharpest.Text;",""),Library));

    private static int CSharp(ReadOnlySpan<char> input,int mode,out int value)
    {
        value=0;
        if(mode==0){bool ok=Sharpest.Text.Utf16Parser.TryParseBoolean(input,out bool parsed);value=parsed?1:0;return ok?1:0;}
        if(mode==1){if(!Sharpest.Text.Utf16Parser.TryParseNullableBoolean(input,out bool? parsed))return 0;if(parsed is null)return 1;value=parsed.Value?1:0;return 2;}
        if(!Sharpest.Text.Utf16Parser.TryParseNullableInt32(input,out int? number))return 0;if(number is null)return 1;value=number.Value;return 2;
    }

    [Fact]
    public void Actual_CSharp_library_matches_original_over_complete_code_unit_positions()
    {
        var report=CsvConversionProbe.Validate(CSharp,"CSharp");
        Assert.True(report.Inputs>1_000_000);Assert.Equal(report.Inputs*3,report.Outputs);Assert.True(report.Nulls>0);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_library_matches_original_and_allows_overlapping_foreign_output(bool optimize)
    {
        var c=Compilation.CreateLibrary(new("parser.sp",Library),new("kernels.sp",Kernels));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();
        var native=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"convert.dll"),
            [new("convert","CsvConversions.Convert"),new("buffer","CsvConversions.Buffer")],optimize);
        Assert.True(CsvConversionProbe.Run(native.LibraryPath,optimize?"SharpestO2":"SharpestO0").Inputs>1_000_000);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Csv_fields_convert_and_allow_scratch_reuse_reader_advance_and_reset(bool optimize)
    {
        string source=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","CsvConversionProgram.sp"));
        var modules=new[]{"CsvMappingError","CsvFieldRange","CsvOptions","CsvTokenizer","CsvBufferReader"}
            .Select(name=>new SourceFile(name+".sp",File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","TinyCsvParser",name+".sp"))));
        var c=Compilation.Create([..modules,new("parser.sp",Library),new("program.sp",source)]);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Equal(0,c.Interpret());
        using var directory=new TestDirectory();
        var native=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"csv-convert.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(native.ExecutablePath,[])).ExitCode);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        string Shared(string body)=>"using System;"+Library.Replace("using System;","")+"static class Program{public static int Main(){"+body+"return 0;}}";
        yield return (Shared("char[] x=new char[0];bool? b=true;int? n=3;if(!Sharpest.Text.Utf16Parser.TryParseNullableBoolean(x,out b)||b is not null)return 1;if(!Sharpest.Text.Utf16Parser.TryParseNullableInt32(x,out n)||n is not null)return 2;"),[]);
        yield return (Shared("char[] x={'T','r','U','e'};bool b=false;if(!Sharpest.Text.Utf16Parser.TryParseBoolean(x,out b)||!b)return 1;x[0]='x';if(Sharpest.Text.Utf16Parser.TryParseBoolean(x,out b)||b)return 2;"),["a1:8","d1"]);
        yield return (Shared("char[] x={(char)0xa0,(char)0x3000};bool? b=true;int? n=3;if(!Sharpest.Text.Utf16Parser.TryParseNullableBoolean(x,out b)||b is not null)return 1;if(!Sharpest.Text.Utf16Parser.TryParseNullableInt32(x,out n)||n is not null)return 2;"),["a1:4","d1"]);
        yield return (Shared("char[] x={'1',(char)0};int? n=3;if(!Sharpest.Text.Utf16Parser.TryParseNullableInt32(x,out n)||n is null||n.Value!=1)return 1;x[0]=(char)0;if(Sharpest.Text.Utf16Parser.TryParseNullableInt32(x,out n)||n is not null)return 2;"),["a1:4","d1"]);
    }
}
