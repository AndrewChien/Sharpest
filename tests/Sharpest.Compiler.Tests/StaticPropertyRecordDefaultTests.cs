using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public static class PropertyDefaultCases
{
    public static string Source(string body,string helpers="")=>"""
        using System;
        using System.Collections.Generic;
        enum Mode:byte { Zero,Seven=7 }
        readonly record struct Settings(int Number,bool Enabled=true,char? Comment=null) {
            public static Settings Seven=>new(7);
            public static Settings Commented { get => new(7,Comment:'#'); }
        }
        readonly record struct Stamp(int Code=7,int Other=9);
        readonly record struct TextRecord(int Code,string Text="seven") {
            public static TextRecord Seven=>new(7);
        }
        readonly record struct Choice(int Anchor,Mode Value=Mode.Seven);
        readonly record struct Computed(int Anchor,int Value=unchecked(int.MaxValue+1));
        readonly record struct Compact(int Anchor,byte Value=1+6,char Code='x');
        readonly record struct Fallback(int Anchor,Settings Settings=default);
        class Leaf { public int Value; public int Read()=>Value; }
        class Holder {public TextRecord Value;}
        static class Properties {
            public static int Number=>7;
            public static int Block {get {int x=3;return x+4;}}
            internal static int Accessor {get=>7;}
            private static int Secret=>7;
            public static int Nested=>Secret;
            public static Settings Config=>Settings.Seven;
            public static TextRecord Message=>new(7,$"{7}");
            public static string Text=>$"{7}";
            public static int[] Buffer=>new int[]{7};
            public static Leaf Item=>new(){Value=7};
            public static List<int> Items {get {List<int> items=new(1);items.Add(7);return items;}}
            public static TextRecord? Maybe=>Message;
            public static int ViaMember=>Buffer[0];
            public static int ViaText=>Text=="7"?7:0;
        }
        static class Program {
            static int Read(in TextRecord value)=>value.Code;
            static int Mark(ref int order,int n){order=order*10+n;return n;}
        """+helpers+" public static int Main(){"+body+"} }";

    public static IEnumerable<object[]> All()
    {
        yield return Case("expression","return Properties.Number;",0);
        yield return Case("accessor","return Properties.Accessor;",0);
        yield return Case("block","return Properties.Block;",0);
        yield return Case("private_nested","return Properties.Nested;",0);
        yield return Case("record_preset","var a=Settings.Seven;return a.Number==7&&a.Enabled&&a.Comment is null?7:0;",0);
        yield return Case("nullable_named","var a=Settings.Commented;return a.Comment.HasValue&&a.Comment.Value=='#'?7:0;",0);
        yield return Case("chained","return Properties.Config.Number;",0);
        yield return Case("global","return global::Properties.Number;",0);
        yield return Case("owned","var a=Properties.Message;return Read(a);",1);
        yield return Case("repeated_owned","var a=Properties.Message;var b=Properties.Message;return a==b?7:0;",2);
        yield return Case("owned_temporary","return Read(Properties.Message);",1);
        yield return Case("string_temporary","return Properties.Text==\"7\"?7:0;",1);
        yield return Case("member_array","return Properties.Buffer[0];",1);
        yield return Case("member_string","return Properties.ViaText;",1);
        yield return Case("member_implicit","return Properties.ViaMember;",1);
        yield return Case("class","var a=Properties.Item;return a.Read();",1);
        yield return Case("list","var a=Properties.Items;return a[0];",1);
        yield return Case("nullable_owned","var a=Properties.Maybe;TextRecord b=(TextRecord)a;return b.Code;",1);
        yield return Case("field","Holder a=new(){Value=Properties.Message};return Read(a.Value);",2);
        yield return Case("overwrite","var a=Properties.Message;a=Properties.Message;return Read(a);",2);
        yield return Case("omitted","Settings a=new(7);return a.Enabled&&a.Comment is null?a.Number:0;",0);
        yield return Case("explicit","Settings a=new(7,false,'#');return !a.Enabled&&a.Comment.HasValue&&a.Comment.Value=='#'?7:0;",0);
        yield return Case("named_gap","Settings a=new(Comment:'#',Number:7);return a.Enabled&&a.Comment.HasValue&&a.Comment.Value=='#'?7:0;",0);
        yield return Case("named_order","int order=0;Stamp a=new(Other:Mark(ref order,1),Code:Mark(ref order,2));return a.Code==2&&a.Other==1&&order==12?7:0;",0);
        yield return Case("partial_named","Stamp a=new(Other:7);return a.Code==7&&a.Other==7?7:0;",0);
        yield return Case("parameterless","Stamp a=new();return a.Code==0&&a.Other==0?7:0;",0);
        yield return Case("default","Stamp a=default;return a.Code==0&&a.Other==0?7:0;",0);
        yield return Case("parameterless_initializer","Stamp a=new(){Other=7};return a.Code==0&&a.Other==7?7:0;",0);
        yield return Case("optional_initializer","Stamp a=new(Code:1){Code=7};return a.Code==7&&a.Other==9?7:0;",0);
        yield return Case("string_default","TextRecord a=new(7);return a.Text==\"seven\"?7:0;",0);
        yield return Case("string_default_override","TextRecord a=new(7){Text=$\"{7}\"};return a.Text==\"7\"?7:0;",1);
        yield return Case("enum_default","Choice a=new(1);return a.Value==Mode.Seven?7:0;",0);
        yield return Case("constant_unchecked","Computed a=new(1);return a.Value==int.MinValue?7:0;",0);
        yield return Case("byte_char_constant","Compact a=new(1);return a.Value==7&&a.Code=='x'?7:0;",0);
        yield return Case("aggregate_default","Fallback a=new(1);return a.Settings.Number==0&&!a.Settings.Enabled?7:0;",0);
        yield return Case("local_shadow","int Number=3;return Properties.Number+Number==10?7:0;",0);
    }

    private static object[] Case(string name,string body,int allocations)=>[name,Source(body),allocations];
    public static IEnumerable<object[]> Native()=>All().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("var a=Properties.Message;var b=Properties.Message;return 7;"),["a1:1","a2:1","d2","d1"]);
        yield return (Source("var a=Properties.Message;a=Properties.Message;return 7;"),["a1:1","a2:1","d1","d2"]);
        yield return (Source("TextRecord a=new(7);return 7;"),[]);
        yield return (Source("TextRecord a=new(7){Text=$\"{7}\"};return 7;"),["a1:1","d1"]);
        yield return (Source("return Properties.Buffer[0];"),["a1:4","d1"]);
    }
}

public sealed class StaticPropertyRecordDefaultTests
{
    [Theory]
    [MemberData(nameof(PropertyDefaultCases.All),MemberType=typeof(PropertyDefaultCases))]
    public void Shared_getters_and_defaults_match_csharp(string name,string source,int allocations)
    {
        _=name;_=allocations;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
    }

    [Theory]
    [MemberData(nameof(PropertyDefaultCases.All),MemberType=typeof(PropertyDefaultCases))]
    public void Reference_getters_preserve_values_and_cleanup(string name,string source,int allocations)
    {
        _=name;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(PropertyDefaultCases.Native),MemberType=typeof(PropertyDefaultCases))]
    public async Task Native_getters_and_defaults_match_reference(string name,string source,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("static class R{public int Value=>7;}")]
    [InlineData("static class R{public static int Value{get;}}")]
    [InlineData("static class R{public static int Value{get;set;}}")]
    [InlineData("static class R{public static int Value{get=>7;set{}}}")]
    [InlineData("static class R{public static int Value{get;init;}}")]
    [InlineData("static class R{public static int Value{get;}=7;}")]
    [InlineData("static class R{public static int Value{private get=>7;}}")]
    [InlineData("static class R{public static ref int Value=>ref Value;}")]
    [InlineData("static class R{public static int Value=>7;public static int Value()=>7;}")]
    [InlineData("struct R{public int Value;public static int Value=>7;}")]
    [InlineData("readonly record struct R(int Value){public static int Value=>7;}")]
    [InlineData("readonly record struct R(int X=7,int Y);")]
    [InlineData("readonly record struct R(int X=Properties.Number);static class Properties{public static int Number=>7;}")]
    [InlineData("readonly record struct R(int X=Read()){public static int Read()=>7;}")]
    [InlineData("readonly record struct R(int X=int.MaxValue+1);")]
    [InlineData("readonly record struct R(byte X=256);")]
    [InlineData("readonly record struct R(int X=true);")]
    [InlineData("readonly record struct R(string X=null);")]
    [InlineData("readonly record struct R(int[] X=new int[]{7});")]
    [InlineData("readonly record struct R(int X=default(bool));")]
    public void Invalid_declarations_are_checked_even_when_unused(string declaration)
    {
        var compilation=FrontendTests.Compile(declaration+" static class Program{static int Main()=>0;}");
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Properties.Number=8;return 0;")]
    [InlineData("Properties.Number++;return 0;")]
    [InlineData("ref readonly int n=ref Properties.Number;return 0;")]
    [InlineData("return Properties.Number();")]
    [InlineData("return Properties.Secret;")]
    [InlineData("Settings a=new(7);return a.Seven.Number;")]
    [InlineData("Settings a=new(Comment:'#');return 0;")]
    [InlineData("Settings a=new(Number:7,Number:9);return 0;")]
    [InlineData("Settings a=new(Comment:'#',7);return 0;")]
    [InlineData("Settings a=new(7,Missing:true);return 0;")]
    [InlineData("var bytes=Properties.Text.AsBytes();return bytes[0];")]
    public void Getter_addresses_calls_and_escaping_temporary_views_are_rejected(string body)
    {
        var compilation=FrontendTests.Compile(PropertyDefaultCases.Source(body));
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("new(Anchor:1)")]
    [InlineData("new(1)")]
    public void Defaults_resolve_in_the_declaration_namespace(string construction)
    {
        var source="""
            namespace A { enum Mode {Seven=7} readonly record struct R(int Anchor,Mode Value=Mode.Seven); }
            namespace B { enum Mode {Seven=99} static class Program {static int Main(){
            """+"A.R a="+construction+";return (int)a.Value;} } }";
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
    }
}
