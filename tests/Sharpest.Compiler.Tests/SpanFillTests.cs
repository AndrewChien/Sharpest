using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SpanFillTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return Case("int-fill", "int[] a={1,2,3};a.AsSpan().Fill(7);return a[0]+a[1]+a[2];",21,1);
        yield return Case("int-clear", "int[] a={1,2,3};a.AsSpan().Clear();return a[0]+a[1]+a[2];",0,1);
        yield return Case("slice", "int[] a={1,2,3,4};a.AsSpan(1,2).Fill(-7);return a[0]+a[1]+a[2]+a[3];",-9,1);
        yield return Case("range-clear", "int[] a={1,2,3,4};Span<int> s=a;s[1..^1].Clear();return s[0]+s[1]+s[2]+s[3];",5,1);
        yield return Case("read-own-element", "int[] a={3,5};Span<int> s=a;s.Fill(s[1]+2);return s[0]+s[1];",14,1);
        yield return Case("named-value", "int[] a={1,2};a.AsSpan().Fill(value:9);return a[0]+a[1];",18,1);
        yield return Case("empty", "Span<int>.Empty.Fill(7);Span<int>.Empty.Clear();return 11;",11,0);
        yield return Case("empty-end", "int[] a={3,5};a.AsSpan(2).Fill(7);a.AsSpan(2).Clear();return a[0]+a[1];",8,1);
        yield return Case("empty-value-once", "int calls=0;Span<int>.Empty.Fill(Next(ref calls));return calls;",2,0);
        yield return Case("receiver-before-value", "int[] a={3,5};int calls=0;View(a,ref calls).Fill(Next(ref calls));return calls+a[0]+a[1];",26,1);
        yield return Case("clear-receiver-once", "int[] a={3,5};int calls=0;View(a,ref calls).Clear();return calls+a[0]+a[1];",1,1);
        yield return Case("snapshot", "Pair[] a=new Pair[2];Pair p=new(){Tag=3,Flag=true,X=7};a.AsSpan().Fill(p);p.X=99;a[0].X=11;return a[0].X+a[1].X+a[1].Tag+(a[1].Flag?1:0);",22,1);
        yield return Case("struct-clear", "Pair[] a={new(){Tag=3,Flag=true,X=7}};a.AsSpan().Clear();return a[0].Tag+a[0].X+(a[0].Flag?1:0);",0,1);
        yield return Case("bool-fill", "bool[] a={false,false};a.AsSpan().Fill(true);return a[0]&&a[1]?7:0;",7,1);
        yield return Case("bool-clear", "bool[] a={true,true};a.AsSpan().Clear();return !a[0]&&!a[1]?7:0;",7,1);
        yield return Case("byte", "byte[] a={0,128,255};a.AsSpan().Fill((byte)255);return a[0]+a[1]+a[2];",765,1);
        yield return Case("char", "char[] a=new char[3];a.AsSpan().Fill((char)65535);return a[0]+a[1]+a[2];",196605,1);
        yield return Case("nullable-bool-null", "bool?[] a={true,false};a.AsSpan().Clear();return !a[0].HasValue&&!a[1].HasValue?7:0;",7,1);
        yield return Case("nullable-bool-value", "bool?[] a=new bool?[2];a.AsSpan().Fill(false);return a[0].HasValue&&a[1].HasValue&&!a[0].Value?7:0;",7,1);
        yield return Case("nullable-int", "int?[] a={3,5};a.AsSpan().Fill(null);return !a[0].HasValue&&!a[1].HasValue?7:0;",7,1);
        yield return Case("nullable-nested-default", "Maybe[] a={new(){Flag=true,Code=7}};a.AsSpan().Clear();return !a[0].Flag.HasValue&&a[0].Code==0?7:0;",7,1);
        yield return Case("enum", "Code[] a=new Code[2];a.AsSpan().Fill((Code)37);return (int)a[0]+(int)a[1];",74,1);
        yield return Case("enum-clear", "Code[] a={Code.One};a.AsSpan().Clear();return (int)a[0];",0,1);
        yield return Case("zero-sized", "Empty[] a=new Empty[3];a.AsSpan().Fill(new Empty());a.AsSpan().Clear();return a.Length;",3,0);
        yield return Case("zero-sized-side-effect", "int calls=0;Empty[] a=new Empty[3];a.AsSpan().Fill(MakeEmpty(ref calls));return calls+a.Length;",10,0);
        yield return Case("list-prefix", "List<int> a=new(7);a.Add(3);a.Add(5);CollectionsMarshal.AsSpan(a).Fill(9);a.Add(11);return a[0]+a[1]+a[2]+a.Count;",32,1);
        yield return Case("list-clear-prefix", "List<int> a=new(7);a.Add(3);a.Add(5);CollectionsMarshal.AsSpan(a).Clear();a.Add(11);return a[0]+a[1]+a[2]+a.Count;",14,1);
        yield return Case("returned-view", "int[] a={3,5,7};Last(a).Fill(11);return a[0]+a[1]+a[2];",19,1);
        yield return Case("conditional", "int[] a={3};int[] b={5};Span<int> x=a;Span<int> y=b;(Choose()?x:y).Fill(7);return a[0]+b[0];",12,2);
        yield return Case("field", "Box b=new(){Values=new int[]{3,5}};b.Values.AsSpan().Fill(9);return b.Values[0]+b.Values[1];",18,2);
        yield return Case("temporary-owner", "Make().AsSpan().Fill(7);return 11;",11,1);
        yield return Case("repeated", "int[] a={3,5};Span<int> s=a;for(int i=0;i<3;i++)s.Fill(i+1);return s[0]+s[1];",6,1);
        yield return Case("generic", "int[] a={3,5};Fill(a.AsSpan(),7);return a[0]+a[1];",14,1);
        yield return Case("user-method", "Faux x=new();x.Fill(7);x.Clear();return x.Value;",9,0);
    }

    private static object[] Case(string name,string body,int expected,int allocations)=>[name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native()=>Cases().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    public static string Source(string body)=>"""
        using System;
        using System.Collections.Generic;
        using System.Runtime.InteropServices;
        public struct Pair {public byte Tag;public bool Flag;public int X;}
        public struct Maybe {public bool? Flag;public int Code;}
        public struct Empty {}
        public enum Code:byte {One=1}
        public class Leaf {public int Value;}
        public struct Entry {public Leaf Value;}
        public class Box {public int[] Values;}
        public struct Faux {public int Value;public void Fill(int value){Value=value;}public void Clear(){Value+=2;}}
        public static class Program {
            static int Next(ref int calls){calls=calls*10+2;return 7;}
            static Span<int> View(Span<int> a,ref int calls){calls=calls*10+1;return a;}
            static Empty MakeEmpty(ref int calls){calls+=7;return new();}
            static Span<int> Last(Span<int> a)=>a.Slice(2);
            static int[] Make()=>new int[]{3,5};
            static bool Choose()=>true;
            static int Replace(ref int[] a){a=new int[]{7};return 7;}
            static void Fill<T>(Span<T> values,T value) where T:unmanaged {values.Fill(value);}
            public static int Main(){
        """+body+"}}";

    [Theory]
    [MemberData(nameof(Cases))]
    public void Fill_and_clear_match_csharp_without_allocating(string name,string source,int expected,int allocations)
    {
        _=name;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);Assert.Equal(allocations,result.AllocationCount);Assert.Equal(result.AllocationCount,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_fill_and_clear_match_complete_results(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("int[] a={3};ReadOnlySpan<int> s=a;s.Fill(7);return 0;","OWN2006")]
    [InlineData("int[] a={3};ReadOnlySpan<int> s=a;s.Clear();return 0;","OWN2006")]
    [InlineData("int[] a={3};a.AsSpan().Fill();return 0;","SHP3046")]
    [InlineData("int[] a={3};a.AsSpan().Fill(3,5);return 0;","SHP3046")]
    [InlineData("int[] a={3};a.AsSpan().Fill(other:7);return 0;","SHP3046")]
    [InlineData("int[] a={3};a.AsSpan().Clear(7);return 0;","SHP3046")]
    [InlineData("int[] a={3};int x=7;a.AsSpan().Fill(ref x);return 0;","SHP3046")]
    [InlineData("Leaf[] a=new Leaf[1];a.AsSpan().Fill(new Leaf());return 0;","SHP3046")]
    [InlineData("Leaf[] a=new Leaf[1];a.AsSpan().Clear();return 0;","SHP3046")]
    [InlineData("Entry[] a=new Entry[1];a.AsSpan().Clear();return 0;","SHP3046")]
    [InlineData("string[] a=new string[1];a.AsSpan().Fill(\"x\");return 0;","SHP3046")]
    [InlineData("int[] a={3};Span<int> s=a;ReadOnlySpan<int> t=s;s.Fill(7);return t[0];","OWN2002")]
    [InlineData("int[] a={3};Span<int> s=a;ReadOnlySpan<int> t=s;s.Clear();return t[0];","OWN2002")]
    [InlineData("int[] a={3};Span<int> s=a;s.Fill(a[0]);return 0;","OWN2002")]
    [InlineData("int[] a={3};Span<int> s=a;ref int x=ref s[0];s.Fill(7);return x;","OWN2002")]
    [InlineData("int[] a={3};Span<int> s=a;int v;s.Fill(v);return 0;","SHP2001")]
    [InlineData("int[] a={3};Span<int> s=a;s.Fill(Replace(ref a));return 0;","OWN2002")]
    [InlineData("int[] a={3};a.AsSpan().Fill(Replace(ref a));return 0;","OWN2002")]
    public void Invalid_arguments_and_permissions_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(Source(body));
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return(Source("int[] a={3,5};a.AsSpan().Fill(7);a.AsSpan().Clear();return a[0];"),["a1:8","d1"]);
        yield return(Source("bool?[] a={true,false};a.AsSpan().Clear();return a[0].HasValue?1:0;"),["a1:2","d1"]);
        yield return(Source("Span<int>.Empty.Fill(7);Span<int>.Empty.Clear();return 0;"),[]);
    }
}
