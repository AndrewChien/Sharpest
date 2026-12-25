using System.Text;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CsvOwnedErrorTests
{
    private static readonly string[] ModuleFiles=["CsvMappingError","CsvFieldRange","CsvOptions","CsvTokenizer"];

    internal static Compilation Compile(string harness) => Compilation.Create(
        ModuleFiles.Select(name=>new SourceFile(name+".sp",File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,"TestInputs","TinyCsvParser",name+".sp"))))
        .Append(new SourceFile("probe.sp",harness)).ToArray());

    [Fact]
    public void Original_model_sources_are_copied_without_changes()
    {
        foreach(var name in ModuleFiles.Take(2))
            Assert.Equal(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TinyCsvParserOriginal",name+".cs")),
                File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestInputs","TinyCsvParser",name+".sp")));
    }

    [Theory]
    [MemberData(nameof(CsvStateMachineTests.Cases),MemberType=typeof(CsvStateMachineTests))]
    public void Original_owning_errors_match_every_range_and_message(string name,string line,int capacity,char escape)
    {
        _=name;
        var compilation=Compile(Harness+"static int Main()=>"+Call(line,capacity,escape)+";}");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        if(CsvStateMachineTests.Message(line,capacity,escape) is null)
        {
            Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
            return;
        }
        var result=compilation.InterpretWithResources();
        Assert.Equal(0,result.ExitCode);
        Assert.Equal(result.AllocationCount,result.DropCount);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Native_owning_errors_match_original_complete_messages(bool optimize)
    {
        var calls=CsvStateMachineTests.Cases().Where(c=>CsvStateMachineTests.Message((string)c[1],(int)c[2],(char)c[3]) is not null)
            .Select(c=>Call((string)c[1],(int)c[2],(char)c[3]));
        var body="static int Main(){"+string.Join("\n",calls.Select((c,i)=>"if("+c+"!=0)return "+(i+1)+";"))+"return 0;}}";
        var compilation=Compile(Harness+body);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(0,compilation.Interpret(stepLimit:10_000_000));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"csv-owned.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Unencodable_original_error_panics_at_construction(bool optimize)
    {
        var source="""
            using TinyCsvParser.Native;
            using TinyCsvParser.Models;
            static class Program { static int Main(){
                char[] line={'"','a','"',(char)0xd800};
                CsvFieldRange[] ranges=new CsvFieldRange[2];
                CsvOptions options=new(){Delimiter=';',QuoteChar='"',EscapeChar='"'};
                bool overflow; CsvMappingError? error;
                CsvTokenizer.SplitLine(line,ranges,in options,7,9,out overflow,out error);
                return 99;
            } }
            """;
        var compilation=Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"csv-owned-surrogate.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    private static string Call(string line,int capacity,char escape)
    {
        var expected=CsvStateMachineTests.OriginalValues(line,capacity,escape);
        var message=CsvStateMachineTests.Message(line,capacity,escape)??[];
        var display=message.Length==0?[]:new UTF8Encoding(false,true).GetBytes("Error at Column "+expected[0]+": "+CsvStateMachineTests.OriginalMessage(line,capacity,escape));
        return "Run(new char[]{"+string.Join(",",line.Select(c=>"(char)"+(int)c))+"},"+capacity+",(char)"+(int)escape+
            ",new int[]{"+string.Join(",",expected)+"},new byte[]{"+string.Join(",",message)+"},new byte[]{"+string.Join(",",display)+"})";
    }

    private const string Harness="""
        using System;
        using TinyCsvParser.Native;
        using TinyCsvParser.Models;
        static class Program {
            static int Run(char[] line,int capacity,char escape,int[] expected,byte[] message,byte[] display){
                CsvOptions options=new(){Delimiter=';',QuoteChar='"',EscapeChar=escape};
                CsvFieldRange[] fields=new CsvFieldRange[capacity+2];
                for(int i=0;i<fields.Length;i++)fields[i]=new(-11,-13,true,true);
                bool overflow; CsvMappingError? error;
                int count=CsvTokenizer.SplitLine(line,fields.AsSpan(1,capacity),in options,7,9,out overflow,out error);
                if(count!=expected[0]||(overflow?1:0)!=expected[1])return 1;
                if((error is not null)!=(expected[2]!=0))return 2;
                if(error is not null){
                    CsvMappingError detail=(CsvMappingError)error;
                    if(detail.RecordIndex!=7||detail.LineNumber!=9||detail.ColumnIndex!=count)return 3;
                    var actual=detail.Value.AsBytes();
                    if(actual.Length!=message.Length)return 4;
                    for(int i=0;i<actual.Length;i++)if(actual[i]!=message[i])return 5;
                    string formatted=detail.ToString();var shown=formatted.AsBytes();
                    if(shown.Length!=display.Length)return 6;
                    for(int i=0;i<shown.Length;i++)if(shown[i]!=display[i])return 7;
                }
                for(int i=0;i<fields.Length;i++)
                    if(fields[i].Start!=expected[4+i*4]||fields[i].Length!=expected[5+i*4]||
                       (fields[i].IsQuoted?1:0)!=expected[6+i*4]||(fields[i].NeedsUnescape?1:0)!=expected[7+i*4])return 8;
                return 0;
            }
        """;
}
