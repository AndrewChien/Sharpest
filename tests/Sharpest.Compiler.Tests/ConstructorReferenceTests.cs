using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConstructorReferenceTests
{
    private const string Types = """
        using System;
        class Leaf { public int Value; }
        readonly struct Snapshot {
            public int Value {get;}
            public Snapshot(in Leaf input,int add=0){Value=input.Value+add;}
        }
        struct Adjust {
            public int Value;
            public Adjust(ref int value,out int previous,int add=3){previous=value;value+=add;Value=value;}
        }
        readonly ref struct Reader {
            public ReadOnlySpan<int> Values {get;}
            public Reader(in int[] input){Values=input;}
        }
        readonly ref struct RefReader {
            public ReadOnlySpan<int> Values {get;}
            public RefReader(ref int[] input){Values=input;}
        }
        readonly struct Generic<T> where T:unmanaged {
            public T Value {get;}
            public Generic(in T value){Value=value;}
        }
        struct Take {
            public Leaf Item;
            public Take(ref Leaf source,Leaf replacement){Item=source;source=replacement;}
        }
        """;

    private static string Source(string body,string types="",string methods="") => Types+types+"static class Program{"+methods+"public static int Main(){"+body+"}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["explicit_in", Source("Leaf a=new(){Value=7};Snapshot s=new(in a);return s.Value+a.Value-7;"), 1];
        yield return ["implicit_in", Source("Leaf a=new(){Value=7};Snapshot s=new(a);return s.Value+a.Value-7;"), 1];
        yield return ["temporary_in", Source("Snapshot s=new(new(){Value=7});return s.Value;"), 1];
        yield return ["ref_out", Source("int n=2;Adjust s=new(ref n,out var old);return n+old;"), 0];
        yield return ["named_order", Source("int n=2;Adjust s=new(add:3,previous:out int old,value:ref n);return s.Value+old;"), 0];
        yield return ["discard", Source("int n=4;Adjust s=new(ref n,out _);return s.Value;"), 0];
        yield return ["overwrite_out", Source("int n=2;int old=9;Adjust s=new(ref n,out old);return n+old;"), 0];
        yield return ["element_places", Source("int[] a=[2,0];Adjust s=new(ref a[0],out int old);a[1]=old;return a[0]+a[1];"), 1];
        yield return ["generic", Source("int n=7;Generic<int> s=new(in n);return s.Value;"), 0];
        yield return ["generic_forward", Source("int n=7;return Build(in n).Value;",methods:"static Generic<T> Build<T>(in T value)where T:unmanaged=>new(in value);"), 0];
        yield return ["borrow_result", Source("int[] a=[7];Reader r=new(in a);return r.Values[0];"), 1];
        yield return ["implicit_borrow", Source("int[] a=[7];Reader r=new(a);return r.Values[0];"), 1];
        yield return ["borrow_forward", Source("int[] a=[7];Reader r=Read(in a);return r.Values[0];",methods:"static Reader Read(in int[] input)=>new(in input);"), 1];
        yield return ["ref_borrow", Source("int[] a=[7];RefReader r=new(ref a);return r.Values[0];"), 1];
        yield return ["last_use", Source("int[] a=[7];Reader r=new(in a);int n=r.Values[0];a=[9];return n;"), 2];
        yield return ["restore_owner", Source("Leaf a=new(){Value=3};Take result=new(ref a,new(){Value=4});return result.Item.Value+a.Value;"), 2];
        yield return ["class_in", Source("Leaf a=new(){Value=7};Box b=new(in a);return b.Value+a.Value-7;", "class Box{public int Value;public Box(in Leaf input){Value=input.Value;}}"), 2];
        yield return ["class_optional_in", Source("Box b=new();return b.Value;", "class Box{public int Value;public Box(in int n=7){Value=n;}}"), 1];
        yield return ["class_generic_default", Source("Box<int> b=new();return b.Value+7;", "class Box<T>where T:unmanaged{public T Value;public Box(in T value=default(T)){Value=value;}}"), 1];
        yield return ["owned_output", Source("Maker m=new(out var value);return value.Value+m.Value;", "struct Maker{public int Value;public Maker(out Leaf output){Value=3;output=new(){Value=4};}}"), 1];
        yield return ["owned_discard", Source("Maker m=new(out Leaf _);return m.Value;", "struct Maker{public int Value;public Maker(out Leaf output){Value=7;output=new(){Value=4};}}"), 1];
        yield return ["out_replaces_owner", Source("Leaf a=new(){Value=3};Maker m=new(out a);return a.Value;", "struct Maker{public Maker(out Leaf output){output=new(){Value=7};}}"), 2];
        yield return ["readonly_copy", Source("int n=7;Copy s=new(in n);return s.Value;", "struct Copy{public int Value;public Copy(in int n){Value=n;}}"), 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Constructor_modes_match_csharp_and_resource_counts(string name,string source,int allocations)
    {
        _=name;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row=>(string)row[0] is "named_order" or "borrow_forward" or "restore_owner" or "class_optional_in" or "owned_output" or "out_replaces_owner")
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0],row[1],optimize}));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_constructors_preserve_reference_and_output_effects(string name,string source,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("int n=2;Adjust s=new(n,out var old);return 0;", "", "SHP1004")]
    [InlineData("int n=2;Adjust s=new(ref n,0);return 0;", "", "SHP1004")]
    [InlineData("Adjust s=new(ref 2,out var old);return 0;", "", "SHP3004")]
    [InlineData("int n;Adjust s=new(ref n,out var old);return 0;", "", "SHP2001")]
    [InlineData("int n=2;Adjust s=new(ref n,out n);return 0;", "", "OWN2002")]
    [InlineData("int[] a=[7];Reader r=new(in a);a=[9];return r.Values[0];", "", "OWN2002")]
    [InlineData("int[] a=[7];RefReader r=new(ref a);a[0]=9;return r.Values[0];", "", "OWN2002")]
    [InlineData("Reader r=new(new[]{7});return r.Values[0];", "", "SHP3010")]
    [InlineData("return 0;", "readonly ref struct R{public readonly ReadOnlySpan<int> Data;public R(int[] input,ReadOnlySpan<int> anchor){Data=input;}}", "SHP3010")]
    [InlineData("return 0;", "struct R{public R(out int n){}}", "SHP2001")]
    [InlineData("return 0;", "struct R{public R(in int n){n=7;}}", "SHP3006")]
    [InlineData("return 0;", "struct R{public R(ref Leaf input){Leaf moved=input;}}", "OWN2001")]
    [InlineData("return 0;", "struct R{public R(out int n=7){n=0;}}", "SHP3050")]
    [InlineData("return 0;", "struct R{public R(params int[] values){}}", "SHP0002")]
    [InlineData("return 0;", "struct R{public R(in ReadOnlySpan<int> values){}}", "SHP3013")]
    [InlineData("return 0;", "struct R<T>{public T Value;public R(in T value){Value=value;}}", "OWN2006")]
    [InlineData("return 0;", "readonly ref struct R{public readonly ReadOnlySpan<int> Data;public R(out int[] input,ReadOnlySpan<int> anchor){input=new[]{7};Data=input;}}", "SHP3010")]
    public void Constructor_mode_errors_and_escaping_borrows_are_rejected(string body,string types,string code)
    {
        var compilation=FrontendTests.Compile(Source(body,types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }
}
