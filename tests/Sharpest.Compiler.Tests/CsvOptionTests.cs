using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CsvOptionTests
{
    private static readonly string Original=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TinyCsvParserOriginal","CsvOptions.cs"));
    private static readonly string Adapted=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","TinyCsvParser","CsvOptions.sp"));
    private static readonly Lazy<Func<int,int[]>> Oracle=new(CreateOracle);
    private static readonly string[] Expressions=[
        "CsvOptions.Default","CsvOptions.Rfc4180", """new CsvOptions(';','"','\\')""",
        """new CsvOptions(';','"','"',SkipHeader:true)""",
        """new CsvOptions(';','"','"',CommentCharacter:'#')""",
        """new CsvOptions(';','"','"',SkipHeader:true,CommentCharacter:'#')""",
        """new CsvOptions(CommentCharacter:'#',Delimiter:'|',QuoteChar:'\'',EscapeChar:'\\')""",
        "new CsvOptions()","default(CsvOptions)","CsvOptions.Rfc4180 with {Delimiter='|',CommentCharacter='#'}"
    ];

    [Fact]
    public void Options_only_remove_the_unimplemented_encoding_dependency()
    {
        Assert.Equal(Original.Replace("using System.Text;\r\n","").Replace("    Encoding? Encoding = null,\r\n","").Replace(", Encoding.UTF8",""),Adapted);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    [InlineData(5)] [InlineData(6)] [InlineData(7)] [InlineData(8)] [InlineData(9)]
    public void Native_option_fields_match_the_actual_original_model(int index)
    {
        var compilation=Compile("static int Main()=>"+Check(index)+";");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(0,compilation.Interpret());
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Every_option_field_and_preset_matches_original_in_native_code(bool optimize)
    {
        var calls=Expressions.Select((_,i)=>"if("+Check(i)+"!=0)return "+(i+1)+";");
        var compilation=Compile("static int Main(){"+string.Join("",calls)+"return 0;}");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(0,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"options.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Fact]
    public void Presets_and_implicit_defaults_do_not_change_the_parameterless_value()
    {
        var compilation=Compile("static int Main(){CsvOptions a=new();var b=CsvOptions.Default;return a.Delimiter==0&&a.QuoteChar==0&&a.EscapeChar==0&&!a.SkipHeader&&a.CommentCharacter is null&&b.Delimiter==';'?7:0;}");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
    }

    private static Compilation Compile(string body)=>Compilation.Create(new SourceFile("options.sp",Adapted),
        new SourceFile("probe.sp","using TinyCsvParser.Models;static class Program{"+CheckFunction+body+"}"));

    private static string Check(int index)=>"Check("+Expressions[index]+",new int[]{"+string.Join(",",Oracle.Value(index))+"})";
    private const string CheckFunction="""
        static int Check(CsvOptions value,int[] expected){
            if(value.Delimiter!=expected[0]||value.QuoteChar!=expected[1]||value.EscapeChar!=expected[2])return 1;
            if((value.SkipHeader?1:0)!=expected[3]||(value.CommentCharacter.HasValue?1:0)!=expected[4])return 2;
            if(value.CommentCharacter.HasValue&&(int)value.CommentCharacter.Value!=expected[5])return 3;
            return 0;
        }
        """;

    private static Func<int,int[]> CreateOracle()
    {
        var tree=CSharpSyntaxTree.ParseText("using TinyCsvParser.Models;public static class Probe{"+
            "static int[] Fields(CsvOptions v)=>new int[]{v.Delimiter,v.QuoteChar,v.EscapeChar,v.SkipHeader?1:0,v.CommentCharacter.HasValue?1:0,v.CommentCharacter.HasValue?v.CommentCharacter.Value:0};"+
            "public static int[] Run(int index){switch(index){"+string.Join("",Expressions.Select((e,i)=>"case "+i+":return Fields("+e+");"))+"default:return new int[0];}}}");
        var compilation=CSharpCompilation.Create("OriginalOptions_"+Guid.NewGuid().ToString("N"),[CSharpSyntaxTree.ParseText(Original),tree],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream=new MemoryStream();
        var emit=compilation.Emit(stream);
        Assert.True(emit.Success,string.Join("\n",emit.Diagnostics));
        stream.Position=0;
        var context=new AssemblyLoadContext("OriginalOptions",isCollectible:true);
        return context.LoadFromStream(stream).GetType("Probe")!.GetMethod("Run")!.CreateDelegate<Func<int,int[]>>();
    }
}
