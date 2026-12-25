using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public static class StringInterpolationCases
{
    public static string Source(string body, string helpers = "") => """
        using System;
        using System.Collections.Generic;
        struct Pair { public string Text; public int Number; }
        class Box { public string Text; }
        static class Program {
            static int Mark(ref int order,int n){order=order*10+n;return n;}
            static string Text(ref int order,int n){order=order*10+n;return n==1?"A":"中";}
            static string Echo(string text)=>text;
            static string Change(ref string text){text="changed";return "B";}
            static ref string Identity(ref string text)=>ref text;
            static string Describe(in string text,int n)=>$"{text}:{n}";
        """ + helpers + " public static int Main(){" + body + "} }";

    public static IEnumerable<object[]> All()
    {
        yield return Case("literal", "return $\"A中😀\"==\"A中😀\"?7:0;",0);
        yield return Case("empty", "return $\"\"==\"\"?7:0;",0);
        yield return Case("literal_hole", "return $\"A{\"中\"}😀\"==\"A中😀\"?7:0;",0);
        yield return Case("int_zero", "int n=0; return $\"{n}\"==\"0\"?7:0;",1);
        yield return Case("int_min", "int n=-2147483648; return $\"n={n}!\"==\"n=-2147483648!\"?7:0;",1);
        yield return Case("int_max", "int n=2147483647; return $\"{n}\"==\"2147483647\"?7:0;",1);
        yield return Case("negative", "int n=-17; return $\"{n}\"==\"-17\"?7:0;",1);
        yield return Case("byte", "byte a=0,b=255; return $\"{a}:{b}\"==\"0:255\"?7:0;",1);
        yield return Case("bool", "bool a=true,b=false; return $\"{a}/{b}\"==\"True/False\"?7:0;",1);
        yield return Case("char_nul", "char c='\\0'; return $\"A{c}B\"==\"A\\0B\"?7:0;",1);
        yield return Case("char_ascii", "char c=(char)127; return $\"{c}\"==\"\\u007f\"?7:0;",1);
        yield return Case("char_128", "char c=(char)128; return $\"{c}\"==\"\\u0080\"?7:0;",1);
        yield return Case("char_2047", "char c=(char)2047; return $\"{c}\"==\"\\u07ff\"?7:0;",1);
        yield return Case("char_2048", "char c=(char)2048; return $\"{c}\"==\"\\u0800\"?7:0;",1);
        yield return Case("char_d7ff", "char c=(char)0xd7ff; return $\"{c}\"==\"\\ud7ff\"?7:0;",1);
        yield return Case("char_e000", "char c=(char)0xe000; return $\"{c}\"==\"\\ue000\"?7:0;",1);
        yield return Case("char_ffff", "char c=(char)65535; return $\"{c}\"==\"\\uffff\"?7:0;",1);
        yield return Case("mixed", "int n=-7; bool b=true; char c='中'; string s=\"😀\"; return $\"<{n},{b},{c},{s}>\"==\"<-7,True,中,😀>\"?7:0;",1);
        yield return Case("borrow", "string a=\"A\"+\"中\"; string b=$\"[{a}]\"; return a==\"A中\"&&b==\"[A中]\"?7:0;",2);
        yield return Case("same_source", "string a=\"A\"; string b=$\"{a}{a}\"; return b==\"AA\"&&a==\"A\"?7:0;",1);
        yield return Case("empty_runtime", "string a=\"\"; return $\"{a}{a}\"==\"\"?7:0;",0);
        yield return Case("temporary", "return $\"{(\"A\"+\"B\")}!\"==\"AB!\"?7:0;",2);
        yield return Case("nested", "int n=7; return $\"[{ $\"{n}\" }]\"==\"[7]\"?7:0;",2);
        yield return Case("order", "int order=0; string s=$\"{Mark(ref order,1)}/{Mark(ref order,2)}\"; return order==12&&s==\"1/2\"?7:0;",1);
        yield return Case("text_order", "int order=0; string s=$\"{Text(ref order,1)}{Text(ref order,2)}\"; return order==12&&s==\"A中\"?7:0;",1);
        yield return Case("scalar_snapshot", "int n=7; string s=$\"{n}/{n=8}\"; return s==\"7/8\"&&n==8?7:0;",1);
        yield return Case("overwrite", "string s=\"A\"+\"B\"; s=$\"{s}!\"; return s==\"AB!\"?7:0;",2);
        yield return Case("borrowed_parameter", "string s=\"A\"; string t=Describe(s,7); return t==\"A:7\"&&s==\"A\"?7:0;",1);
        yield return Case("field", "Pair p=new(){Text=\"A\",Number=7}; return $\"{p.Text}:{p.Number}\"==\"A:7\"?7:0;",1);
        yield return Case("object", "Box b=new(){Text=\"A\"}; return $\"{b.Text}\"==\"A\"?7:0;",2);
        yield return Case("array", "string[] a={\"A\"}; return $\"{a[0]}\"==\"A\"?7:0;",2);
        yield return Case("list", "List<string> a=new(1); a.Add(\"A\"); return $\"{a[0]}\"==\"A\"?7:0;",2);
        yield return Case("reference", "string a=\"A\"; string b=$\"{Identity(ref a)}\"; return a==\"A\"&&b==\"A\"?7:0;",1);
        yield return Case("conditional", "bool yes=true; int n=7; return $\"{(yes?n:9)}\"==\"7\"?7:0;",1);
        yield return Case("escaped_braces", "int n=7; return $\"{{{n}}}\"==\"{7}\"?7:0;",1);
        yield return Case("verbatim", "int n=7; return $@\"\"\"{n}\"\"\\x\"==\"\\\"7\\\"\\\\x\"?7:0;",1);
        yield return Case("raw", "int n=7; return $$\"\"\"{literal}:{{n}}\"\"\"==\"{literal}:7\"?7:0;",1);
        yield return Case("literal_braces", "return $\"{{}}\"==\"{}\"?7:0;",0);
        yield return Case("escaped_unicode_text", "return $\"\\u4e2d\\u4e2d\"==\"中中\"?7:0;",0);
        yield return Case("verbatim_braces", "int n=7; return $@\"{{{n}}}\"==\"{7}\"?7:0;",1);
        yield return Case("raw_braces", "return $$\"\"\"{literal}\"\"\"==\"{literal}\"?7:0;",0);
        yield return Case("raw_multiline", "int n=7; string s=$$\"\"\"\n    {literal}\n    {{n}}\n    \"\"\"; return s==\"{literal}\\n7\"?7:0;",1);
        yield return Case("return", "string s=Echo($\"{7}\"); return s==\"7\"?7:0;",1);
        yield return Case("loop", "int count=0; for(int i=0;i<3;i++){string s=$\"{i}\"; if(s==\"1\")count++;} return count==1?7:0;",3);
        yield return Case("inferred_runtime", "var s=$\"{7}\"; return s==\"7\"?7:0;",1);
    }

    private static object[] Case(string name,string body,int allocations)=>[name,Source(body),7,allocations];
    public static IEnumerable<object[]> Native()=>All().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("string s=$\"A中\"; return 7;"),[]);
        yield return (Source("string a=\"\"; string s=$\"{a}\"; return 7;"),[]);
        yield return (Source("int n=-2147483648; string s=$\"{n}\"; return 7;"),["a1:11","d1"]);
        yield return (Source("bool a=true,b=false; string s=$\"{a}/{b}\"; return 7;"),["a1:10","d1"]);
        yield return (Source("char c='中'; string s=$\"[{c}]\"; return 7;"),["a1:5","d1"]);
        yield return (Source("string a=\"A\"+\"中\"; string s=$\"{a}{a}\"; return 7;"),["a1:4","a2:8","d2","d1"]);
        yield return (Source("string a=\"A\"+\"B\"; a=$\"{a}!\"; return 7;"),["a1:2","a2:3","d1","d2"]);
        yield return (Source("int n=7; string s=$\"<{ $\"{n}\" }>\"; return 7;"),["a1:1","a2:3","d1","d2"]);
    }
}

public sealed class StringInterpolationTests
{
    [Theory]
    [MemberData(nameof(StringInterpolationCases.All),MemberType=typeof(StringInterpolationCases))]
    public void Shared_interpolation_matches_csharp(string name,string source,int expected,int allocations)
    {
        _=name;_=allocations;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
    }

    [Theory]
    [MemberData(nameof(StringInterpolationCases.All),MemberType=typeof(StringInterpolationCases))]
    public void Reference_interpolation_borrows_and_cleans(string name,string source,int expected,int allocations)
    {
        _=name;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(StringInterpolationCases.Native),MemberType=typeof(StringInterpolationCases))]
    public async Task Native_interpolation_matches_reference(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("string a=\"A\"; string b=$\"{a}{Echo(a)}\"; return 0;","OWN2002")]
    [InlineData("string a=\"A\"; string b=$\"{a}{Change(ref a)}\"; return 0;","OWN2002")]
    [InlineData("string a=\"A\"; string b=$\"{a}{a=\"B\"}\"; return 0;","OWN2002")]
    [InlineData("string a=\"A\"; string b=a; return $\"{a}\"==\"A\"?7:0;","OWN2001")]
    [InlineData("string a; return $\"{a}\"==\"A\"?7:0;","SHP2001")]
    [InlineData("int n; return $\"{n}\"==\"0\"?7:0;","SHP2001")]
    [InlineData("return $\"{7,3}\"==\"  7\"?7:0;","SHP3030")]
    [InlineData("return $\"{7:D3}\"==\"007\"?7:0;","SHP3030")]
    [InlineData("Pair p=default; string s=$\"{p}\"; return 0;","SHP3030")]
    [InlineData("int? n=null; string s=$\"{n}\"; return 0;","SHP3030")]
    [InlineData("string s=$\"\\ud800\"; return 0;","SHP3024")]
    [InlineData("string s=$\"\\u007b\"; return 0;","SHP0001")]
    public void Unsafe_or_unsupported_interpolation_is_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(StringInterpolationCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [WindowsTheory]
    [InlineData(false,0xd800)] [InlineData(true,0xd800)]
    [InlineData(false,0xdbff)] [InlineData(true,0xdbff)]
    [InlineData(false,0xdc00)] [InlineData(true,0xdc00)]
    [InlineData(false,0xdfff)] [InlineData(true,0xdfff)]
    public async Task Surrogate_characters_terminate_without_lossy_replacement(bool optimize,int code)
    {
        var compilation=FrontendTests.Compile(StringInterpolationCases.Source("char c=(char)"+code+"; string s=$\"{c}\"; return 0;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"surrogate.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
}
