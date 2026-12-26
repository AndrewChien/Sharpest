using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OrdinalConversionTests
{
    private static string Read(string name)=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs",name));
    private static string Library=>Read("Utf16Parser.sp");
    private static string Module=>Read("TinyCsvParser/OrdinalBoolConverter.sp");
    private static string Kernels=>Read("OrdinalConversionKernels.sp");
    private const string Preamble="using System;using Sharpest.Text;using TinyCsvParser.Native;";
    private static Compilation Compile(string source)=>Compilation.Create(new("parser.sp",Library),new("converter.sp",Module),new("kernels.sp",Kernels),new("program.sp",source));
    private static string Array(string value)=>"new char[]{"+string.Join(",",value.Select(c=>"(char)"+(int)c))+"}";
    private static string Hex(string value)=>string.Concat(value.Select(c=>((int)c).ToString("X4")));
    private static string Decode(string hex)=>new(Enumerable.Range(0,hex.Length/4).Select(i=>(char)Convert.ToInt32(hex.Substring(i*4,4),16)).ToArray());
    public static IEnumerable<object[]> Cases()=>OrdinalConversionProbe.Boundaries().Select(c=>new object[]{Hex(c.Data),Hex(c.Truth),Hex(c.Falsehood)});

    private static string Program(string data,string truth,string falsehood)
    {
        string body="char[] d="+Array(data)+";char[] t="+Array(truth)+";char[] f="+Array(falsehood)+";int value;";
        for(int mode=0;mode<2;mode++)
        {
            int status=OrdinalConversionProbe.Original(data,truth,falsehood,mode,out int value);
            body+="value=123;if(OrdinalConversions.Convert(d,t,f,"+mode+",out value)!="+status+"||value!="+value+")return "+(mode+1)+";";
        }
        body+="if(d.Length>0)d[0]='x';if(t.Length>0)t[0]='x';if(f.Length>0)f[0]='x';return 0;";
        return Preamble+"static class Program{public static int Main(){"+body+"}}";
    }

    [Theory] [MemberData(nameof(Cases))]
    public void Hir_matches_configured_original_and_releases_all_input_permissions(string data,string truth,string falsehood)
    {
        data=Decode(data);truth=Decode(truth);falsehood=Decode(falsehood);
        var c=Compile(Program(data,truth,falsehood));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(0,result.ExitCode);
        Assert.Equal(new[]{data,truth,falsehood}.Count(s=>s.Length>0),result.AllocationCount);
        Assert.Equal(result.AllocationCount,result.DropCount);Assert.Equal((data.Length+truth.Length+falsehood.Length)*2,result.TotalAllocatedPayloadBytes);
    }

    [Theory] [MemberData(nameof(Cases))]
    public void Same_source_matches_CSharp(string data,string truth,string falsehood)
    {
        data=Decode(data);truth=Decode(truth);falsehood=Decode(falsehood);
        string module=Module[Module.IndexOf("namespace ",StringComparison.Ordinal)..].Replace("namespace TinyCsvParser.Native;","namespace TinyCsvParser.Native{")+"}";
        string support=Preamble+Library+module+Kernels[Kernels.IndexOf("public static class",StringComparison.Ordinal)..];
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(Program(data,truth,falsehood),support));
    }

    private static int CSharp(ReadOnlySpan<char> data,ReadOnlySpan<char> truth,ReadOnlySpan<char> falsehood,int mode,out int value)
    {
        var converter=new TinyCsvParser.Native.OrdinalBoolConverter(truth,falsehood);value=0;
        if(mode==0){bool ok=converter.TryConvert(data,out bool parsed);value=parsed?1:0;return ok?1:0;}
        if(!converter.TryConvertNullable(data,out bool? optional))return 0;if(optional is null)return 1;value=optional.Value?1:0;return 2;
    }
    [Fact]
    public void Actual_CSharp_matches_configured_original_over_complete_code_unit_corpus()=>Assert.True(OrdinalConversionProbe.Validate(CSharp,"csharp").Inputs>850_000);

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_matches_original_with_complete_dynamic_tokens_and_overlapping_output(bool optimize)
    {
        var c=Compilation.CreateLibrary(new("parser.sp",Library),new("converter.sp",Module),new("kernels.sp",Kernels));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var native=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"tokens.dll"),[new("convert","OrdinalConversions.Convert"),new("buffer","OrdinalConversions.Buffer")],optimize);
        Assert.True(OrdinalConversionProbe.Run(native.LibraryPath,"native").Inputs>850_000);
    }

    private const string Setup="char[] t={'Y'};char[] f={'N'};char[] d={'Y'};var converter=new OrdinalBoolConverter(t,f);bool value;";
    [Theory]
    [InlineData("t[0]='x';converter.TryConvert(d,out value);return 0;")]
    [InlineData("f[0]='x';converter.TryConvert(d,out value);return 0;")]
    [InlineData("t=new char[]{'x'};converter.TryConvert(d,out value);return 0;")]
    [InlineData("var copy=converter;f=new char[]{'x'};copy.TryConvert(d,out value);return 0;")]
    [InlineData("Consume(t);converter.TryConvert(d,out value);return 0;")]
    public void Live_configuration_and_copies_protect_both_token_owners(string body)
    {
        var c=Compile(Preamble+"static class Program{static void Consume(char[] value){}static int Main(){"+Setup+body+"}}");
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code.StartsWith("OWN",StringComparison.Ordinal));
    }
    [Fact]
    public void Configuration_cannot_escape_local_or_temporary_token_owners()
    {
        foreach(string setup in new[]{"char[] t={'Y'};return new OrdinalBoolConverter(t,ReadOnlySpan<char>.Empty);","return new OrdinalBoolConverter(new char[]{'Y'},ReadOnlySpan<char>.Empty);"})
        {var c=Compile(Preamble+"static class Program{static OrdinalBoolConverter Bad(){"+setup+"}static int Main()=>0;}");Assert.False(c.Success);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());}
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Configuration_reuse_copy_forwarding_and_Csv_reader_lifetimes(bool optimize)
    {
        var modules=new[]{"CsvMappingError","CsvFieldRange","CsvOptions","CsvTokenizer","CsvBufferReader"}.Select(name=>new SourceFile(name+".sp",Read("TinyCsvParser/"+name+".sp")));
        var c=Compilation.Create([..modules,new("parser.sp",Library),new("converter.sp",Module),new("program.sp",Read("OrdinalConversionProgram.sp"))]);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Equal(0,c.Interpret());using var directory=new TestDirectory();
        var native=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"csv.exe"),optimize);Assert.Equal(0,(await ProcessRunner.RunAsync(native.ExecutablePath,[])).ExitCode);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        string module=Module[Module.IndexOf("namespace ",StringComparison.Ordinal)..].Replace("namespace TinyCsvParser.Native;","namespace TinyCsvParser.Native{")+"}";
        string Source(string body)=>Preamble+Library.Replace("using System;","")+module+"static class Program{public static int Main(){"+body+"return 0;}}";
        yield return (Source("char[] empty=new char[0];var c=new OrdinalBoolConverter(empty,empty);bool b=true;bool? n=true;if(c.TryConvert(empty,out b)||b)return 1;if(!c.TryConvertNullable(empty,out n)||n is not null)return 2;"),[]);
        yield return (Source("char[] t={'Y'};char[] f={'N'};char[] d={'Y'};var c=new OrdinalBoolConverter(t,f);var copy=c;bool b=false;if(!copy.TryConvert(d,out b)||!b)return 1;t[0]='x';f[0]='x';d[0]='x';"),["a1:2","a2:2","a3:2","d3","d2","d1"]);
        yield return (Source("char[] x={'Y','N','Y'};ReadOnlySpan<char> s=x;var c=new OrdinalBoolConverter(s[..1],s[1..2]);bool b=false;if(!c.TryConvert(s[2..3],out b)||!b)return 1;x[0]='x';"),["a1:6","d1"]);
        yield return (Source("char[] x={' '};var c=new OrdinalBoolConverter(x,x);bool b=true;bool? n=true;if(c.TryConvert(x,out b)||b)return 1;if(!c.TryConvertNullable(x,out n)||n is not null)return 2;"),["a1:2","d1"]);
    }
}
