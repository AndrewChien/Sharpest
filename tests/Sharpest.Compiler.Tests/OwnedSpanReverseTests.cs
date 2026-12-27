using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OwnedSpanReverseTests
{
    public static string Source(string body)=>"""
        using System;
        using System.Collections.Generic;
        using System.Runtime.InteropServices;
        public class Leaf {public int Value;}
        public struct Entry {public Leaf Value;public int Code;}
        public struct Nested {public Entry Left;public Entry Right;public bool? Flag;}
        public readonly record struct Message(int Code,string Text);
        public class Shelf {public Leaf[] Values;}
        public static class Program {
            static Leaf Make(int value)=>new(){Value=value};
            static Leaf[] MakeArray()=>new Leaf[]{Make(3),Make(5),Make(7)};
            static Entry Item(int value)=>new(){Value=Make(value),Code=value+1};
            static Span<Leaf> View(Span<Leaf> values,ref int calls){calls++;return values;}
            static Span<Leaf> Tail(Span<Leaf> values)=>values.Slice(1);
            static void Reverse<T>(Span<T> values){values.Reverse();}
            public static int Main(){
        """+body+"}}";

    private static object[] Case(string name,string body,int allocations)=>[name,Source(body),allocations];
    public static IEnumerable<object[]> Cases()
    {
        yield return Case("empty","Span<Leaf>.Empty.Reverse();Leaf[] a=new Leaf[0];a.AsSpan().Reverse();return 0;",0);
        yield return Case("single","Leaf[] a={Make(7)};a.AsSpan().Reverse();return a[0].Value==7?0:1;",2);
        yield return Case("odd","Leaf[] a=MakeArray();a.AsSpan().Reverse();return a[0].Value==7&&a[1].Value==5&&a[2].Value==3?0:1;",4);
        yield return Case("even-slice","Leaf[] a={Make(1),Make(3),Make(5),Make(9)};a.AsSpan(1,2).Reverse();return a[0].Value==1&&a[1].Value==5&&a[2].Value==3&&a[3].Value==9?0:1;",5);
        yield return Case("twice","Leaf[] a=MakeArray();a.AsSpan().Reverse();a.AsSpan().Reverse();return a[0].Value==3&&a[1].Value==5&&a[2].Value==7?0:1;",4);
        yield return Case("replace-element","Leaf[] a=MakeArray();a.AsSpan().Reverse();a[0]=Make(11);return a[0].Value==11&&a[1].Value==5&&a[2].Value==3?0:1;",5);
        yield return Case("owned-struct","Entry[] a={Item(3),Item(5),Item(7)};a.AsSpan().Reverse();a[0].Value.Value=11;return a[0].Value.Value==11&&a[0].Code==8&&a[1].Value.Value==5&&a[2].Value.Value==3?0:1;",4);
        yield return Case("replace-field","Entry[] a={Item(3),Item(7)};a.AsSpan().Reverse();a[0].Value=Make(11);return a[0].Code==8&&a[0].Value.Value==11&&a[1].Value.Value==3?0:1;",4);
        yield return Case("nested","Nested[] a={new(){Left=Item(3),Right=Item(5),Flag=null},new(){Left=Item(7),Right=Item(9),Flag=true}};a.AsSpan().Reverse();return a[0].Left.Value.Value==7&&a[0].Right.Code==10&&a[0].Flag.Value&&a[1].Left.Code==4&&!a[1].Flag.HasValue?0:1;",5);
        yield return Case("dynamic-strings","""string[] a={$"{3}",$"{5}",$"{7}"};a.AsSpan().Reverse();return a[0]=="7"&&a[1]=="5"&&a[2]=="3"?0:1;""",4);
        yield return Case("empty-string-slots","""string[] a={"","",""};a[0]=$"{7}";a.AsSpan().Reverse();return a[0]==""&&a[1]==""&&a[2]=="7"?0:1;""",2);
        yield return Case("owned-record","""Message[] a={new(3,$"{3}"),new(7,$"{7}")};a.AsSpan().Reverse();return a[0].Code==7&&a[0].Text=="7"&&a[1].Code==3&&a[1].Text=="3"?0:1;""",3);
        yield return Case("nullable-owned","Entry?[] a={Item(3),null,null,Item(7)};a.AsSpan(0,3).Reverse();return !a[0].HasValue&&!a[1].HasValue&&a[2].HasValue&&a[3].HasValue?0:1;",3);
        yield return Case("list-live-prefix","List<Leaf> a=new(7);a.Add(Make(3));a.Add(Make(5));a.Add(Make(7));CollectionsMarshal.AsSpan(a).Reverse();a.Add(Make(11));return a.Count==4&&a.Capacity==7&&a[0].Value==7&&a[1].Value==5&&a[2].Value==3&&a[3].Value==11?0:1;",5);
        yield return Case("receiver-once","Leaf[] a=MakeArray();int calls=0;View(a,ref calls).Reverse();return calls==1&&a[0].Value==7?0:1;",4);
        yield return Case("temporary-owner","MakeArray().AsSpan().Reverse();return 0;",4);
        yield return Case("returned-view","Leaf[] a=MakeArray();Tail(a).Reverse();return a[0].Value==3&&a[1].Value==7&&a[2].Value==5?0:1;",4);
        yield return Case("field-owner","Shelf s=new(){Values=MakeArray()};s.Values.AsSpan().Reverse();return s.Values[0].Value==7&&s.Values[2].Value==3?0:1;",5);
        yield return Case("unconstrained-generic","Leaf[] a=MakeArray();Reverse(a.AsSpan());return a[0].Value==7&&a[2].Value==3?0:1;",4);
        yield return Case("empty-list","List<Leaf> a=new(7);CollectionsMarshal.AsSpan(a).Reverse();a.Add(Make(7));return a.Count==1&&a[0].Value==7?0:1;",2);
        yield return Case("owner-length-matrix","List<Leaf> a=new(259);for(int i=0;i<259;i++)a.Add(Make(i));for(int k=0;k<71;k++){int n=k<68?k:255+k-68;Span<Leaf> s=CollectionsMarshal.AsSpan(a);s.Slice(1,n).Reverse();for(int i=0;i<s.Length;i++){int j=i>=1&&i<=n?n+1-i:i;if(s[i].Value!=j)return 1;}s.Slice(1,n).Reverse();for(int i=0;i<s.Length;i++)if(s[i].Value!=i)return 2;}return 0;",260);
    }

    public static IEnumerable<object[]> Native()=>Cases().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});

    [Theory]
    [MemberData(nameof(Cases))]
    public void Exclusive_reverse_matches_csharp_and_preserves_resource_counts(string name,string source,int allocations)
    {
        _=name;
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources(stepLimit:10_000_000);
        Assert.Equal(0,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_exclusive_reverse_preserves_complete_owned_values(string name,string source,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("Leaf[] a=MakeArray();ReadOnlySpan<Leaf> s=a;s.Reverse();return 0;","OWN2006")]
    [InlineData("Leaf[] a=MakeArray();Span<Leaf> s=a;ReadOnlySpan<Leaf> t=s;s.Reverse();return t[0].Value;","OWN2002")]
    [InlineData("Leaf[] a=MakeArray();Span<Leaf> s=a;ref Leaf x=ref s[0];s.Reverse();return x.Value;","OWN2002")]
    [InlineData("Leaf[] a=MakeArray();Span<Leaf> s=a;ref readonly Leaf x=ref s[0];s.Reverse();return x.Value;","OWN2002")]
    [InlineData("Leaf[] a=MakeArray();Span<Leaf> s=a;s.Reverse();a=MakeArray();return s[0].Value;","OWN2002")]
    [InlineData("Leaf[] a=MakeArray();a.AsSpan().Reverse();Leaf x=a[0];return x.Value;","SHP3014")]
    [InlineData("Leaf[] a=MakeArray();Span<Leaf> s=a;s.Reverse();Leaf x=s[0];return x.Value;","SHP3014")]
    [InlineData("Leaf[] a=MakeArray();a.AsSpan().Reverse(7);return 0;","SHP3048")]
    [InlineData("Leaf[] a=MakeArray();Leaf[] b=a;a.AsSpan().Reverse();return b[0].Value;","OWN2001")]
    [InlineData("List<Leaf> a=new(1);a.Add(Make(3));Span<Leaf> s=CollectionsMarshal.AsSpan(a);s.Reverse();a.Add(Make(7));return s[0].Value;","OWN2002")]
    public void Reversal_does_not_grant_moves_or_conflicting_borrows(string body,string code)
    {
        var compilation=FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Variants()
    {
        yield return new object[]{"option-owner","Option<Leaf>[] a={Option<Leaf>.Some(Make(3)),Option<Leaf>.None,Option<Leaf>.None};a.AsSpan().Reverse();return a[0].IsNone&&a[1].IsNone&&a[2].IsSome?0:1;",2};
        yield return new object[]{"result-owner","Result<Leaf,Entry>[] a={Result<Leaf,Entry>.Ok(Make(3)),Result<Leaf,Entry>.Err(Item(7)),Result<Leaf,Entry>.Err(Item(11))};a.AsSpan().Reverse();return a[0].IsErr&&a[1].IsErr&&a[2].IsOk?0:1;",4};
        yield return new object[]{"nested-option","Option<Option<Leaf>>[] a={Option<Option<Leaf>>.Some(Option<Leaf>.Some(Make(3))),Option<Option<Leaf>>.None};a.AsSpan().Reverse();return a[0].IsNone&&a[1].IsSome?0:1;",2};
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void Owned_variant_tags_and_payloads_remain_valid(string name,string body,int allocations)
    {
        _=name;
        var compilation=FrontendTests.Compile("using Sharpest;"+Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(0,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_owned_variants_preserve_tags_and_payloads(bool optimize)
    {
        foreach(var item in Variants())
        {
            var compilation=FrontendTests.Compile("using Sharpest;"+Source((string)item[1]));
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            using var directory=new TestDirectory();
            var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,(string)item[0]+".exe"),optimize);
            Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
        }
    }

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return(Source("Leaf[] a=MakeArray();a.AsSpan().Reverse();return 0;"),["a1:24","a2:4","a3:4","a4:4","d4","d3","d2","d1"]);
        yield return(Source("Leaf[] a=MakeArray();a.AsSpan().Reverse();a[0]=Make(11);return 0;"),["a1:24","a2:4","a3:4","a4:4","a5:4","d4","d5","d3","d2","d1"]);
        yield return(Source("Entry[] a={Item(3),Item(7)};a.AsSpan().Reverse();return 0;"),["a1:32","a2:4","a3:4","d3","d2","d1"]);
        yield return(Source("string[] a={$\"{3}\",$\"{5}\",$\"{7}\"};a.AsSpan().Reverse();return 0;"),["a1:48","a2:1","a3:1","a4:1","d4","d3","d2","d1"]);
        yield return(Source("List<Leaf> a=new(7);a.Add(Make(3));a.Add(Make(5));a.Add(Make(7));CollectionsMarshal.AsSpan(a).Reverse();a.Add(Make(11));return 0;"),["a1:56","a2:4","a3:4","a4:4","a5:4","d4","d3","d2","d5","d1"]);
        yield return(Source("MakeArray().AsSpan().Reverse();return 0;"),["a1:24","a2:4","a3:4","a4:4","d4","d3","d2","d1"]);
        yield return("using Sharpest;"+Source("Option<Leaf>[] a={Option<Leaf>.Some(Make(3)),Option<Leaf>.None,Option<Leaf>.Some(Make(7))};a.AsSpan().Reverse();return 0;"),["a1:24","a2:4","a3:4","d3","d2","d1"]);
    }
}
