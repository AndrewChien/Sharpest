using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class Utf16StringTests
{
    private static string Library=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","Utf16String.sp"));
    private const string Preamble="using System;using Sharpest.Text;using TinyCsvParser.Native;using TinyCsvParser.Models;using System.Collections.Generic;";
    internal static Compilation Compile(string harness,bool csv=false)
    {
        var files=new List<SourceFile>{new("Utf16String.sp",Library),new("probe.sp",harness)};
        if(csv)foreach(string name in new[]{"CsvMappingError","CsvFieldRange","CsvOptions","CsvTokenizer","CsvBufferReader","CsvFieldValues"})
            files.Add(new(name+".sp",File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","TinyCsvParser",name+".sp"))));
        return Compilation.Create(files.ToArray());
    }
    private static string Input(string value)=>"new char[]{"+string.Join(",",value.Select(c=>"(char)"+(int)c))+"}";
    public static IEnumerable<object[]> Cases()
    {
        string[] values=["","a","\0","abc","中文","😀","a\0b","\ud800","\udfff","\ud800x\udfff","\uffff\udfff\ud800\0","\r\n\t","a\u0301","\"a\\b\""];
        for(int i=0;i<values.Length;i++)yield return ["target-"+i,values[i]];
        var random=new Random(1440055);
        for(int i=0;i<24;i++)yield return ["seeded-"+i,new string(Enumerable.Range(0,random.Next(0,90)).Select(_=>(char)random.Next(65536)).ToArray())];
    }
    private static string ValueCall(string text)
    {
        var original=new string(text.ToCharArray());
        return "Run("+Input(text)+",new int[]{"+string.Join(",",original.Select(c=>(int)c))+"})";
    }
    private const string ValueHarness=Preamble+"""
        static class Program{
            static int Run(char[] input,int[] expected){
                var copied=Utf16String.FromChars(input);var adopted=Utf16String.FromArray(input);var clone=copied.Clone();
                char[] array=Utf16String.IntoArray(adopted);
                for(int i=0;i<array.Length;i++)array[i]=(char)(array[i]+1);
                if(copied.Length!=expected.Length||clone.Length!=expected.Length||array.Length!=expected.Length||Utf16String.Empty.Length!=0)return 1;
                var span=copied.AsSpan();if(span.Length!=expected.Length)return 2;
                for(int i=0;i<expected.Length;i++)if(copied[i]!=expected[i]||clone[i]!=expected[i]||span[i]!=expected[i]||array[i]!=(char)(expected[i]+1))return 3;
                return 0;
            }
        """;
    [Theory] [MemberData(nameof(Cases))]
    public void Full_code_units_match_csharp_string_and_owning_library(string name,string text)
    {
        _=name;string source=ValueHarness+"public static int Main()=>"+ValueCall(text)+";}";
        // The extra namespaces in Preamble are only needed by the CSV harness.
        string oracle=source.Replace("using TinyCsvParser.Native;using TinyCsvParser.Models;","");
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(oracle+InstanceMethodTests.AttributeSupport,Library));
        var c=Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(0,result.ExitCode);Assert.Equal(result.AllocationCount,result.DropCount);
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_copy_adopt_clone_and_detach_match_every_code_unit(bool optimize)
    {
        string source=ValueHarness+"public static int Main(){"+string.Join("",Cases().Select((c,i)=>"if("+ValueCall((string)c[1])+"!=0)return "+(i+1)+";"))+"return 0;}}";
        await Native(Compile(source),optimize,"utf16-values");
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task All_65536_code_units_survive_copy_clone_and_indexing(bool optimize)
    {
        var c=Compile(Preamble+"""
            static class Program{public static int Main(){
                char[] data=new char[65536];for(int i=0;i<data.Length;i++)data[i]=(char)i;
                var text=Utf16String.FromArray(data);var copy=text.Clone();var span=copy.AsSpan();
                if(text.Length!=65536||copy.Length!=65536||span.Length!=65536)return 1;
                for(int i=0;i<65536;i++)if(text[i]!=(char)i||copy[i]!=(char)i||span[i]!=(char)i)return 2;
                return 0;
            }}
            """);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Equal(0,c.Interpret(stepLimit:20_000_000));
        await Native(c,optimize,"utf16-domain");
    }
    [Theory]
    [InlineData("char[] a=new char[]{'a'};var text=Utf16String.FromArray(a);return a.Length;")]
    [InlineData("var text=Utf16String.FromArray(new char[]{'a'});var moved=text;return text.Length;")]
    [InlineData("var text=Utf16String.FromArray(new char[]{'a'});var view=text.AsSpan();text=Utf16String.Empty;return view.Length;")]
    [InlineData("var text=Utf16String.FromArray(new char[]{'a'});var view=text.AsSpan();var a=Utf16String.IntoArray(text);return view.Length;")]
    [InlineData("var text=Utf16String.FromArray(new char[]{'a'});text[0]='b';return 0;")]
    [InlineData("var text=Utf16String.FromArray(new char[]{'a'});text.Length=3;return 0;")]
    [InlineData("var text=Utf16String.FromArray(new char[]{'a'});text.AsSpan()[0]='b';return 0;")]
    [InlineData("Utf16String text=default;return 0;")]
    [InlineData("Utf16String text=new();return 0;")]
    [InlineData("var text=Utf16String.FromArray(new char[]{'a'});return text._data.Length;")]
    public void Unique_ownership_and_immutability_are_checked(string body)
    {
        var c=Compile(Preamble+"static class Program{public static int Main(){"+body+"}}");
        Assert.False(c.Success);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Negative_and_past_end_indices_panic(bool optimize)
    {
        foreach(int index in new[]{-1,1}){
            var c=Compile(Preamble+"static class Program{public static int Main(){var text=Utf16String.FromArray(new char[]{'a'});return text["+index+"];}}");
            Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Throws<SharpestPanicException>(()=>c.Interpret());
            using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"bounds.exe"),optimize);
            Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
        }
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Negative_owned_field_index_preserves_bounds_panic(bool optimize)
    {
        var c=Compile(Preamble+"static class Program{public static int Main(){var reader=CsvBufferReader.Create(new char[]{'a'},CsvOptions.Rfc4180,1);CsvMappingError? error;reader.MoveNext(out error);return CsvFieldValues.ReadOwned(in reader,-1).Length;}}",csv:true);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Throws<SharpestPanicException>(()=>c.Interpret());
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"csv-bounds.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
    private static readonly Lazy<Delegate> OriginalCsv=new(()=>{
        var lazy=typeof(CsvFieldTests).GetField("Original",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!;
        return (Delegate)lazy.GetType().GetProperty("Value")!.GetValue(lazy)!;
    });
    public static IEnumerable<object[]> CsvCases()=>CsvFieldTests.Cases();
    private static string CsvCall(object[] item)
    {
        string input=(string)item[1];char delimiter=(char)item[2],quote=(char)item[3],escape=(char)item[4];bool skip=(bool)item[5];int comment=(int)item[6],capacity=(int)item[7];
        var rows=(int[][])OriginalCsv.Value.DynamicInvoke(input.ToCharArray(),delimiter,quote,escape,skip,comment)!;
        var expected=rows.SelectMany(r=>r.Skip(5));int count=rows.Sum(r=>r[4]+2);
        return "Run("+Input(input)+",(char)"+(int)delimiter+",(char)"+(int)quote+",(char)"+(int)escape+","+(skip?"true":"false")+","+comment+","+capacity+","+count+",new int[]{"+string.Join(",",expected)+"})";
    }
    private const string CsvHarness=Preamble+"""
        static class Program{
            static int Run(char[] input,char delimiter,char quote,char escape,bool skip,int comment,int capacity,int count,int[] expected){
                var reader=CsvBufferReader.Create(input,new(delimiter,quote,escape,SkipHeader:skip,CommentCharacter:comment<0?null:(char)comment),capacity);
                List<Utf16String> fields=new();CsvMappingError? error;
                while(reader.MoveNext(out error))for(int i=0;i<reader.CurrentFieldCount()+2;i++)fields.Add(CsvFieldValues.ReadOwned(in reader,i));
                reader.Reset(new char[0]);
                if(fields.Count!=count||CsvFieldValues.ReadOwned(in reader,0).Length!=0)return 1;
                int at=0;
                foreach(var field in fields){int length=expected[at++];if(field.Length!=length)return 2;for(int i=0;i<length;i++)if(field[i]!=expected[at++])return 3;}
                return at==expected.Length?0:4;
            }
        """;
    [Theory] [MemberData(nameof(CsvCases))]
    public void Owned_csv_fields_survive_eof_and_reset_and_match_original(string name,string input,char delimiter,char quote,char escape,bool skip,int comment,int capacity)
    {
        object[] item=[name,input,delimiter,quote,escape,skip,comment,capacity];
        var c=Compile(CsvHarness+"public static int Main()=>"+CsvCall(item)+";}",csv:true);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));var result=c.InterpretWithResources(stepLimit:30_000_000);
        Assert.Equal(0,result.ExitCode);Assert.Equal(result.AllocationCount,result.DropCount);
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_owned_csv_fields_survive_the_reader(bool optimize)
    {
        var source=CsvHarness+"public static int Main(){"+string.Join("",CsvCases().Select((item,i)=>"if("+CsvCall(item)+"!=0)return "+(i+1)+";"))+"return 0;}}";
        await Native(Compile(source,csv:true),optimize,"utf16-csv");
    }
    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        string library=Library;int start=library.IndexOf("namespace ",StringComparison.Ordinal),end=library.IndexOf(';',start);
        string Shared(string body)=>"using System;using Sharpest.Text;using Sharpest.CompilerServices;"+library[start..end]+"{"+library[(end+1)..]+"}static class Program{public static int Main(){"+body+"return 0;}}";
        yield return (Shared("var text=Utf16String.Empty;var clone=text.Clone();char[] a=Utf16String.IntoArray(text);"),[]);
        yield return (Shared("char[] a=new char[]{'a','b','c'};var text=Utf16String.FromArray(a);char[] b=Utf16String.IntoArray(text);"),["a1:6","d1"]);
        yield return (Shared("char[] a=new char[]{'a','b','c'};var text=Utf16String.FromChars(a);var clone=text.Clone();"),["a1:6","a2:6","a3:6","d3","d2","d1"]);
        yield return (Shared("var text=Utf16String.FromArray(new char[]{'a'});text=Utf16String.FromArray(new char[]{'b','c'});"),["a1:2","a2:4","d1","d2"]);
        string models=string.Join("\n",new[]{"CsvMappingError","CsvFieldRange","CsvOptions","CsvTokenizer","CsvBufferReader","CsvFieldValues"}.Select(name=>{
            string value=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","TinyCsvParser",name+".sp"));
            int a=value.IndexOf("namespace ",StringComparison.Ordinal),b=value.IndexOf(';',a);
            return value[a..b]+"{"+value[(b+1)..]+"}";
        }));
        string Csv(string body)=>"using System;using Sharpest.Text;using Sharpest.CompilerServices;using TinyCsvParser.Native;using TinyCsvParser.Models;"+models+library[start..end]+"{"+library[(end+1)..]+"}static class Program{public static int Main(){"+body+"return 0;}}";
        yield return (Csv("var reader=CsvBufferReader.Create(new char[0],CsvOptions.Rfc4180,0);var text=CsvFieldValues.ReadOwned(in reader,0);"),[]);
        yield return (Csv("var reader=CsvBufferReader.Create(new char[]{'a',';','b'},CsvOptions.Rfc4180,2);CsvMappingError? error;reader.MoveNext(out error);var text=CsvFieldValues.ReadOwned(in reader,0);reader.Reset(new char[0]);if(text[0]!='a')return 1;"),["a1:6","a2:24","a3:2","d1","d3","d2"]);
        yield return (Csv("var reader=CsvBufferReader.Create(new char[]{(char)34,'a',(char)34,(char)34,'b',(char)34},CsvOptions.Rfc4180,1);CsvMappingError? error;reader.MoveNext(out error);var text=CsvFieldValues.ReadOwned(in reader,0);reader.Reset(new char[0]);var clone=text.Clone();char[] data=Utf16String.IntoArray(text);data[0]='x';if(clone[0]!='a')return 1;"),["a1:12","a2:12","a3:6","d1","a4:6","d3","d4","d2"]);
    }
    private static async Task Native(Compilation c,bool optimize,string name)
    {
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
}
