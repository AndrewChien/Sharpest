using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CsvFieldMappingTests
{
    private static SourceFile Read(string path)=>new(Path.GetFileName(path),File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs",path)));
    private static SourceFile[] Inputs => new[]{"CsvRow","CsvOptions","CsvFieldRange","CsvFieldConverters","CsvFieldMapping"}
        .Select(n=>Read(Path.Combine("TinyCsvParser",n+".sp")))
        .Concat(new[]{Read("Utf16String.sp"),Read("Utf16Parser.sp")}).ToArray();
    private static Compilation Compile(string source)=>Compilation.Create([..Inputs,new("main.sp",source)]);
    private static string Example=>Read("CsvFieldMappingProgram.sp").Text;

    [Fact]
    public void Typed_columns_parse_using_the_interface_getter()
    {
        var c=Compile(Example);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(0,result.ExitCode);
        Assert.Equal(3,result.AllocationCount);Assert.Equal(3,result.DropCount);
        Assert.DoesNotContain(c.Hir!.Types,t=>t.IsInterface);Assert.DoesNotContain(c.Hir.Functions,f=>f.Symbol.Id<0);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_columns_match_expected_values(bool optimize)
    {
        await Native(Compile(Example),optimize,0);
    }

    private const string Preamble="using System;using TinyCsvParser.Models;using TinyCsvParser.Native;";
    [Theory]
    [InlineData("line[0]='x';return row.Count;")]
    [InlineData("ranges[0]=new(0,0,false,false);return row.Count;")]
    public void Mapping_does_not_weaken_row_source_borrows(string body)
    {
        var c=Compile(Preamble+"static class Program{static int Main(){char[] line={'7'};CsvFieldRange[] ranges={new(0,1,false,false)};CsvRow row=new(line,ranges,CsvOptions.Default,0,1);CsvFieldMapping<Int32FieldConverter,int> mapping=new(0,new());int value;CsvFieldMapping.TryMap<CsvFieldMapping<Int32FieldConverter,int>,int>(in mapping,row,Span<char>.Empty,out value);"+body+"}}");
        Assert.False(c.Success);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Invalid_column_and_insufficient_scratch_keep_panics(bool optimize)
    {
        const string setup="char[] line={'\"','7','\"'};CsvFieldRange[] ranges={new(0,3,true,true)};CsvRow row=new(line,ranges,CsvOptions.Default,0,1);";
        foreach(int column in new[]{-1,0})
            await Native(Compile(Preamble+"static class Program{static int Main(){"+setup+"CsvFieldMapping<Int32FieldConverter,int> mapping=new("+column+",new());int value;return CsvFieldMapping.TryMap<CsvFieldMapping<Int32FieldConverter,int>,int>(in mapping,row,Span<char>.Empty,out value)?0:1;}}"),optimize,70);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Configured_and_owning_converters_work_through_readonly_mapping(bool optimize)
    {
        var c=Compile(Preamble+"""
            class Leaf{public int Value;}
            readonly struct Converter:ICsvFieldConverter<Leaf>{
                public readonly int Bias;
                public Converter(int bias){Bias=bias;}
                public bool TryConvert(ReadOnlySpan<char> input,out Leaf value){value=new(){Value=input.Length+Bias};return input.Length!=0;}
            }
            static class Program{static int Main(){
                char[] line={'7'};CsvFieldRange[] ranges={new(0,1,false,false)};
                CsvRow row=new(line,ranges,CsvOptions.Default,0,1);
                CsvFieldMapping<Converter,Leaf> mapping=new(0,new(6));Leaf value;
                if(!CsvFieldMapping.TryMap<CsvFieldMapping<Converter,Leaf>,Leaf>(in mapping,row,Span<char>.Empty,out value))return 1;
                int result=value.Value;
                CsvFieldMapping<Converter,Leaf> missing=new(1,new(6));Leaf failed;
                if(CsvFieldMapping.TryMap<CsvFieldMapping<Converter,Leaf>,Leaf>(in missing,row,Span<char>.Empty,out failed))return 2;
                return result==7&&failed.Value==6?0:3;
            }}
            """);
        await Native(c,optimize,0);
    }

    private static async Task Native(Compilation c,bool optimize,int expected)
    {
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        if(expected==70)Assert.Throws<SharpestPanicException>(()=>c.Interpret());
        else Assert.Equal(expected,c.Interpret());
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"mapping.exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        static string Block(string source)
        {
            int start=source.IndexOf("namespace ",StringComparison.Ordinal),semicolon=source.IndexOf(';',start),brace=source.IndexOf('{',start);
            return brace<0||semicolon<brace?source[start..semicolon]+"{"+source[(semicolon+1)..]+"}":source[start..];
        }
        string program=Example[Example.IndexOf("static class Program",StringComparison.Ordinal)..].Replace("static int Main()","public static int Main()",StringComparison.Ordinal);
        yield return (Preamble+"using Sharpest.Text;using Sharpest.CompilerServices;"+string.Concat(Inputs.Select(f=>Block(f.Text)))+program,
            ["a1:22","a2:36","a3:8","d3","d2","d1"]);
    }

    [Fact]
    public void Combined_resource_fixture_preserves_file_scoped_record_namespaces()
    {
        var fixture=Assert.Single(ResourceTraces());var c=FrontendTests.Compile(fixture.Source);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(0,result.ExitCode);
        Assert.Equal(3,result.AllocationCount);Assert.Equal(3,result.DropCount);
        c.EmitLibraryLlvm([new("run","Program.Main")]);
    }
}
