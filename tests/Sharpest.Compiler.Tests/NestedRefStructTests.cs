using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NestedRefStructTests
{
    private const string Types = """
        using System;
        using Sharpest.CompilerServices;
        readonly ref struct Leaf {
            public readonly ReadOnlySpan<int> Values;
            public int Bias {get;}
            public Leaf(ReadOnlySpan<int> input,int bias=0){Values=input;Bias=bias;}
            public int Read()=>Values[0]+Bias;
        }
        readonly ref struct Pair {
            public readonly Leaf Left;
            public Leaf Right {get;}
            public int Tag {get;}
            public Pair(Leaf left,Leaf right,int tag=0){Left=left;Right=right;Tag=tag;}
            public int Read()=>Left.Read()+Right.Read()+Tag;
            public Leaf Pick(bool left)=>left?Left:Right;
        }
        readonly ref struct Envelope {
            public Pair Content {get;}
            public Envelope(Pair value){Content=value;}
            public int Read()=>Content.Read();
        }
        """;
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private static string Source(string body, string methods = "", string types = "") => Types + types + "static class Program{" + methods + "public static int Main(){" + body + "}}";
    private const string Setup = "int[] a={3};int[] b={4};Pair pair=new(new Leaf(a),new Leaf(b));";

    public static IEnumerable<object[]> Values()
    {
        yield return ["fields", Source(Setup + "return pair.Read();"), 2];
        yield return ["copy", Source(Setup + "Pair other=pair;return other.Left.Read()+pair.Right.Read();"), 2];
        yield return ["deep", Source(Setup + "Envelope envelope=new(pair);return envelope.Content.Left.Values[0]+envelope.Content.Right.Read();"), 2];
        yield return ["factory", Source("int[] a={3};int[] b={4};return Make(a,b).Read();", "static Pair Make(ReadOnlySpan<int> a,ReadOnlySpan<int> b)=>new(new Leaf(a),new Leaf(b));"), 2];
        yield return ["forward", Source(Setup + "return Echo(new Envelope(pair)).Read();", "static Envelope Echo(Envelope value)=>value;"), 2];
        yield return ["project", Source(Setup + "Leaf part=pair.Pick(false);return part.Values[0]+3;"), 2];
        yield return ["project_return", Source(Setup + "return First(new Envelope(pair))[0]+4;", "static ReadOnlySpan<int> First(Envelope value)=>value.Content.Left.Values;"), 2];
        yield return ["branch", Source(Setup + "Pair selected=true?pair:new Pair(pair.Right,pair.Left);return selected.Read();"), 2];
        yield return ["switch", Source(Setup + "Pair selected=2 switch{0=>new Pair(pair.Right,pair.Left),_=>pair};return selected.Read();"), 2];
        yield return ["last_use", Source(Setup + "Envelope value=new(pair);int n=value.Read();a[0]=9;b=new int[]{8};return n;"), 3];
        yield return ["stack", Source("ReadOnlySpan<int> a=stackalloc int[]{3,4};Pair pair=new(new Leaf(a[..1]),new Leaf(a[1..]));Envelope value=new(pair);return value.Read();"), 0];
        yield return ["static", Source("return Make().Read();", "static Envelope Make(){ReadOnlySpan<int> values=[3,4];return new(new Pair(new Leaf(values[..1]),new Leaf(values[1..])));}"), 0];
        yield return ["same_owner", Source("int[] a={3,4};ReadOnlySpan<int> input=a;Pair pair=new(new Leaf(input[..1]),new Leaf(input[1..]));return pair.Read();"), 1];
        yield return ["generic", Source("int[] a={7};Generic<int> value=new(new Part<int>(a));return value.Inner.Values[0];", "", "readonly ref struct Part<T>where T:unmanaged{public ReadOnlySpan<T> Values{get;}public Part(ReadOnlySpan<T> input){Values=input;}}readonly ref struct Generic<T>where T:unmanaged{public Part<T> Inner{get;}public Generic(Part<T> input){Inner=input;}}"), 1];
        yield return ["mixed", Source("int[] a={3};int[] b={4};Mixed value=new(new Leaf(a),b);return value.Child.Read()+value.Other[0];", "", "readonly ref struct Mixed{public readonly Leaf Child;public readonly ReadOnlySpan<int> Other;public Mixed(Leaf child,ReadOnlySpan<int> input){Child=child;Other=input;}}"), 2];
        yield return ["constructor_branch", Source("int[] a={3};int[] b={4};Branch value=new(new Leaf(a),new Leaf(b),false);return value.Child.Read()+3;", "", "readonly ref struct Branch{public Leaf Child{get;}public Branch(Leaf a,Leaf b,bool first){if(first){Child=a;return;}Child=b;}}"), 2];
        yield return ["constructor_repeat", Source("int[] a={3};int[] b={4};Twice value=new(new Leaf(a),new Leaf(b));return value.Child.Read()+3;", "", "readonly ref struct Twice{public Leaf Child{get;}public Twice(Leaf a,Leaf b){Child=a;Child=b;}}"), 2];
        yield return ["constructor_scalar_defaults", Source("int[] a={7};Defaulted value=new(new Leaf(a));return value.Child.Read()+value.Tag;", "", "readonly ref struct Defaulted{public Leaf Child{get;}public int Tag{get;}public Defaulted(Leaf input){Child=input;}}"), 1];
        yield return ["callback", Source(Setup + "Wrap callback=static value=>new Envelope(value);return callback(pair).Read();", "", "[return:BorrowedFrom(\"input\")]delegate Envelope Wrap(Pair input);"), 2];
        yield return ["interface", Source(Setup + "Provider provider=new();return Apply(in provider,pair).Read();", "static Envelope Apply<T>(in T value,Pair input)where T:I=>value.Wrap(input);", "interface I{[Sharpest.CompilerServices.ReadOnlyReceiver][return:BorrowedFrom(\"input\")]Envelope Wrap(Pair input);}readonly struct Provider:I{public Envelope Wrap(Pair value)=>new(value);}"), 2];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Nested_values_match_csharp_and_resource_counts(string name, string source, int allocations)
    {
        _ = name;
        var support = Attributes + "namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}}";
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, support));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "deep" or "factory" or "stack" or "generic" or "constructor_branch" or "constructor_repeat" or "callback" or "interface")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_nested_layouts_and_borrows_are_preserved(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData(Setup + "a[0]=9;return pair.Read();", "", "", "OWN2002")]
    [InlineData(Setup + "var view=pair.Left.Values;b[0]=9;return view[0];", "", "", "OWN2002")]
    [InlineData(Setup + "Envelope value=new(pair);b=new int[]{9};return value.Content.Left.Read();", "", "", "OWN2002")]
    [InlineData("return 0;", "static Envelope Bad(){int[] a={7};return new(new Pair(new Leaf(a),new Leaf(a)));}", "", "SHP3010")]
    [InlineData("return 0;", "static Leaf Bad(ReadOnlySpan<int> input){int[] local={7};return new Pair(new Leaf(input),new Leaf(local)).Left;}", "", "SHP3010")]
    [InlineData("return 0;", "static Envelope Bad(){Span<int> a=stackalloc int[]{7};return new(new Pair(new Leaf(a),new Leaf(a)));}", "", "SHP3010")]
    [InlineData("return 0;", "", "readonly ref struct Bad{public Leaf Child{get;}public Bad(Leaf input){}}", "SHP2001")]
    [InlineData("return 0;", "", "readonly ref struct Bad{public Leaf Child{get;}public Bad(Leaf input,bool b){if(b)Child=input;}}", "SHP2001")]
    [InlineData("return 0;", "", "readonly ref struct Bad{public Leaf Child{get;}public int Tag{get;}public Bad(Leaf input){Tag=Child.Bias;Child=input;}}", "SHP2001")]
    [InlineData("return 0;", "", "readonly ref struct Bad{public Leaf Child{get;}public Bad(Leaf input){int[] local={7};Child=new Leaf(local);}}", "SHP3010")]
    [InlineData(Setup + "Envelope value=new(pair);value.Content=pair;return 0;", "", "", "SHP3004")]
    [InlineData(Setup + "pair.Left.Values[0]=9;return 0;", "", "", "SHP3006")]
    [InlineData(Setup + "Envelope value=default;return 0;", "", "", "SHP3005")]
    [InlineData("return 0;", "", "struct Holder{public Envelope Value;}", "SHP3013")]
    [InlineData("return 0;", "", "class Holder{public Envelope Value;}", "SHP3013")]
    [InlineData("return 0;", "", "readonly ref struct Bad{public readonly Bad Value;public Bad(Leaf input){}}", "SHP3002")]
    [InlineData("return 0;", "", "readonly ref struct A{public readonly B Value;public A(Leaf input){}}readonly ref struct B{public readonly A Value;public B(Leaf input){}}", "SHP3002")]
    public void Nested_storage_and_lifetime_errors_are_rejected(string body, string methods, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Nested_layout_contains_only_inline_declared_fields()
    {
        var compilation = FrontendTests.Compile(Source("return 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var types = compilation.Hir!.Types.ToDictionary(type => type.Name);
        Assert.Equal(24, TargetLayout.Get(types["Leaf"]).Size);
        var pair = TargetLayout.Get(types["Pair"]);
        Assert.Equal(56, pair.Size);
        Assert.Equal(new[] { 0, 24, 48 }, pair.Fields.Select(field => field.Offset));
        Assert.Equal(56, TargetLayout.Get(types["Envelope"]).Size);
        Assert.True(types["Envelope"].IsCopy);
        Assert.False(types["Envelope"].HasDefaultValue);
    }
}
