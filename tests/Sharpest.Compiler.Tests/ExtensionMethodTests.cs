using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ExtensionMethodTests
{
    private static string Source(string body, string extra = "") => """
        using System;
        using Models;
        using Tools;
        namespace Models {
            public class Leaf { public int Value; }
            public interface ICode { int Chosen(); }
            public struct Counter:ICode {
                public int Value;
                public readonly int Chosen()=>99;
                public readonly int Tagged(int result=99)=>result;
            }
            public struct Owner { public Leaf Child; }
            public class GenericOwner<T> { public int Read(T item)=>item.Chosen(); }
        }
        namespace Tools {
            public static class Extensions {
                public static int Scale(this int value,int factor=1)=>value*factor;
                public static int Pack(this int value,int second=0,int third=0)=>value*100+second*10+third;
                public static T Identity<T>(this T value)=>value;
                public static T First<T>(this T[] values) where T:unmanaged=>values[0];
                public static ReadOnlySpan<T> Tail<T>(this ReadOnlySpan<T> values,int start=0)=>values.Slice(start);
                public static int Last(this Span<int> values)=>values[values.Length-1];
                public static int Bump(this ref Counter value,int amount=1){value.Value+=amount;return value.Value;}
                public static int PeekValue(this in Counter value)=>value.Value;
                public static ref int Alias(this ref Counter value)=>ref value.Value;
                public static ref T Link<T>(this ref T value) where T:struct=>ref value;
                public static ref readonly int Observe(this in Counter value)=>ref value.Value;
                public static int ReadOwner(this in Owner value)=>value.Child.Value;
                public static Leaf Release(this Owner value)=>value.Child;
                public static int Chosen<T>(this T value)=>7;
                public static int Tagged<T>(this T value,int amount=7)=>amount;
                public static void Output<T>(this T value,out T output){output=value;}
            }
        }
        """+extra+"""
        namespace Runner { static class Program {
            static Counter Make()=>new(){Value=7};
            static int Mark(ref int order,int digit){order=order*10+digit;return digit;}
            static int Generic<T>(T value)=>value.Chosen();
            static int GenericNamed<T>(T value)=>value.Tagged(amount:7);
            static int Constrained<T>(T value) where T:struct,ICode=>value.Chosen();
        """+"public static int Main(){"+body+"}}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["scalar", "return 7.Scale();", 7, 0];
        yield return ["chain", "return 3.Scale(2).Scale()+1;", 7, 0];
        yield return ["static", "return Extensions.Scale(7);", 7, 0];
        yield return ["static_named_receiver", "return Extensions.Scale(factor:1,value:7);", 7, 0];
        yield return ["names_defaults", "return 1.Pack(third:3);", 103, 0];
        yield return ["source_order", "int order=0;int result=Mark(ref order,1).Pack(third:Mark(ref order,2),second:Mark(ref order,3));return order==123?result:0;", 132, 0];
        yield return ["generic", "return 7.Identity();", 7, 0];
        yield return ["explicit_generic", "return 7.Identity<int>();", 7, 0];
        yield return ["owned_generic", "Leaf first=new(){Value=7};Leaf second=first.Identity();return second.Value;", 7, 1];
        yield return ["generic_array", "int[] values={7};return values.First();", 7, 1];
        yield return ["generic_view", "int[] values={3,7};ReadOnlySpan<int> view=values;return view.Tail(start:1)[0];", 7, 1];
        yield return ["writable_view", "int[] values={3,7};Span<int> view=values;int result=view.Last();view[0]=result;return values[0];", 7, 1];
        yield return ["ref_receiver", "Counter value=new(){Value=3};value.Bump(4);return value.Value;", 7, 0];
        yield return ["in_receiver", "Counter value=new(){Value=7};return value.PeekValue();", 7, 0];
        yield return ["temporary_in", "return Make().PeekValue();", 7, 0];
        yield return ["ref_return", "Counter value=new(){Value=3};ref int alias=ref value.Alias();alias=7;return value.Value;", 7, 0];
        yield return ["generic_ref", "Counter value=new(){Value=3};ref Counter alias=ref value.Link();alias.Value=7;return value.Value;", 7, 0];
        yield return ["readonly_return", "Counter value=new(){Value=7};ref readonly int alias=ref value.Observe();return alias;", 7, 0];
        yield return ["owned_borrow", "Owner value=new(){Child=new(){Value=7}};int result=value.ReadOwner();return result+value.Child.Value;", 14, 1];
        yield return ["owned_receiver", "Owner value=new(){Child=new(){Value=7}};return value.Release().Value;", 7, 1];
        yield return ["generic_out", "Leaf value=new(){Value=7};value.Output(out var output);return output.Value;", 7, 1];
        yield return ["instance_priority", "Counter value=new();return value.Chosen();", 99, 0];
        yield return ["open_binding", "return Generic(new Counter());", 7, 0];
        yield return ["open_named_binding", "return GenericNamed(new Counter());", 7, 0];
        yield return ["generic_owner_binding", "GenericOwner<Counter> value=new();return value.Read(new Counter());", 7, 1];
        yield return ["interface_priority", "return Constrained(new Counter());", 99, 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Extension_values_and_resources_match_csharp(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("using E;", "namespace E{static class X{public static int F(this int x)=>7;}}", "namespace App{static class Program{static int Main()=>1.F();}}", 7)]
    [InlineData("", "namespace E{static class X{public static int F(this int x)=>7;}}", "namespace App{using E;static class Program{static int Main()=>1.F();}}", 7)]
    [InlineData("", "namespace E{static class X{public static int F(this int x)=>99;}}namespace App.E{static class X{public static int F(this int x)=>7;}}", "namespace App{using E;static class Program{static int Main()=>1.F();}}", 7)]
    [InlineData("", "namespace E{static class X{public static int F(this int x)=>7;}}namespace App.E{static class X{public static int F(this int x)=>99;}}", "namespace App{using global::E;static class Program{static int Main()=>1.F();}}", 7)]
    [InlineData("using E;", "namespace E{static class X{public static int F(this int x)=>99;}}namespace App{static class X{public static int F(this int x)=>7;}}", "namespace App{static class Program{static int Main()=>1.F();}}", 7)]
    [InlineData("", "namespace App{static class X{public static int F(this int x)=>7;}}", "namespace App.Inner{static class Program{static int Main()=>1.F();}}", 7)]
    public void Namespace_lookup_matches_csharp(string usings, string types, string program, int expected)
    {
        var source = usings+types+program;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(expected, compilation.Interpret());
    }

    [Theory]
    [InlineData("AsSpan")]
    [InlineData("IntoArray")]
    [InlineData("Add")]
    [InlineData("Unwrap")]
    public void Intrinsic_names_on_unrelated_types_allow_extensions(string name)
    {
        var source = Source("return 7."+name+"();", "namespace Tools{static class More{public static int "+name+"(this int value)=>value;}}");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [Theory]
    [InlineData("Leaf value=new(){Value=7};Leaf moved=value.Identity();return value.Value;", "", "OWN2001")]
    [InlineData("Owner value=new(){Child=new(){Value=7}};Leaf moved=value.Release();return value.Child.Value;", "", "OWN2001")]
    [InlineData("return Make().Bump();", "", "SHP3004")]
    [InlineData("Counter value=new();return 0;", "static class Bad{public static int Fail(in Counter value)=>value.Bump();}", "SHP3006")]
    [InlineData("Counter value;return value.PeekValue();", "", "SHP2001")]
    [InlineData("return Make().Observe();", "", "SHP3010")]
    [InlineData("Counter value=new();return value.Pack();", "", "SHP1002")]
    [InlineData("return 7.Scale(value:2);", "", "SHP3049")]
    [InlineData("return 7.Scale(factor:1,factor:2);", "", "SHP1004")]
    [InlineData("return 7.Identity<byte>();", "", "SHP1004")]
    [InlineData("return 7.Need();", "namespace Tools{static class More{public static int Need<T,U>(this T value)=>7;}}", "SHP3038")]
    [InlineData("Leaf value=new(){Value=7};return value.OnlyValue();", "namespace Tools{static class More{public static int OnlyValue<T>(this T value) where T:unmanaged=>7;}}", "SHP3038")]
    [InlineData("return 7.Scale();", "namespace Tools{static class More{public static int Scale(this int value,int factor=1)=>99;}}", "SHP3054")]
    [InlineData("return 7.Hidden();", "namespace Tools{static class More{private static int Hidden(this int value)=>7;}}", "SHP1002")]
    [InlineData("return 7.NoImport();", "namespace Outside{static class More{public static int NoImport(this int value)=>7;}}", "SHP1002")]
    [InlineData("return 0;", "class Bad{public static int BadExtension(this int value)=>value;}", "SHP3054")]
    [InlineData("return 0;", "static class Bad<T>{public static int BadExtension(this int value)=>value;}", "SHP3054")]
    [InlineData("return 0;", "static class Bad{public static T Clone<T>(this in T value)=>value;}", "OWN2006")]
    [InlineData("return 0;", "class Bad<T>{public T Item;public int Read()=>Item.Chosen();}", "OWN2001")]
    [InlineData("return 0;", "static class Bad{public static int BadExtension(int first,this int value)=>value;}", "SHP3054")]
    [InlineData("return 0;", "static class Bad{public static int BadExtension(this out int value){value=0;return 0;}}", "SHP3054")]
    [InlineData("return 0;", "static class Bad{public static int BadExtension(this int value=7)=>value;}", "SHP3054")]
    [InlineData("return 0;", "class Outer{static class Bad{public static int BadExtension(this int value)=>value;}}", "SHP0002")]
    public void Invalid_extensions_and_ownership_are_rejected(string body, string extra, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, extra));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Reduced_and_static_calls_share_one_generic_function()
    {
        var compilation = FrontendTests.Compile(Source("return 3.Identity()+Extensions.Identity(4);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.Single(compilation.Hir!.Functions, function => function.Symbol.TypeArguments.Count != 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Imports_are_local_to_each_source_file(bool imported)
    {
        var compilation = Compilation.Create(new SourceFile("main.sp", (imported ? "using Helpers;" : "")+
            "static class Program{static int Main()=>7.Echo();}"),
            new SourceFile("extensions.sp", "using Helpers;namespace Helpers;public static class Extensions{public static T Echo<T>(this T value)=>value;}"));
        if (imported)
        {
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Equal(7, compilation.Interpret());
        }
        else
        {
            Assert.False(compilation.Success);
            Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP1002");
        }
    }

    [Fact]
    public void Sharpest_in_receiver_can_borrow_an_owning_class()
    {
        var compilation = FrontendTests.Compile(Source("Leaf value=new(){Value=7};int result=value.ReadLeaf();return result+value.Value;",
            "namespace Tools{static class More{public static int ReadLeaf(this in Leaf value)=>value.Value;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(14, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
    }

    [Fact]
    public void Sharpest_ref_receiver_restores_an_owning_class_handle()
    {
        var compilation = FrontendTests.Compile(Source("Leaf value=new(){Value=3};Leaf old=value.Exchange(7);return old.Value+value.Value;",
            "namespace Tools{static class More{public static Leaf Exchange(this ref Leaf value,int number){Leaf old=value;value=new(){Value=number};return old;}}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(10, result.ExitCode);
        Assert.Equal(2, result.AllocationCount);
        Assert.Equal(2, result.DropCount);
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "source_order" or "ref_return" or "owned_receiver" or "open_named_binding")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_extensions_preserve_values(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}
