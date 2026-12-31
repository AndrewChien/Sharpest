using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class GenericOverloadTests
{
    private static string Source(string methods, string body, string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{" + methods + "static int Main(){" + body + "}}";
    private static object[] Case(string name, string methods, string body, string types = "", int allocations = 0) =>
        [name, Source(methods, body, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("ordinary_tie", "static int Pick<T>(T n)=>3;static int Pick(int n)=>7;", "return Pick(1);");
        yield return Case("explicit_generic", "static int Pick<T>(T n)=>7;static int Pick(int n)=>3;", "return Pick<int>(1);");
        yield return Case("generic_second", "static int Pick(bool n)=>0;static T Pick<T>(T n)=>n;", "return Pick(7);");
        yield return Case("inference_beats_widening", "static int Pick<T>(T n)=>7;static int Pick(int n)=>3;", "return Pick((byte)1);");
        yield return Case("array_specificity", "static int Pick<T>(T n)=>3;static int Pick<U>(U[] n)=>7;", "return Pick(new[]{7});", allocations: 1);
        yield return Case("explicit_arity", "static int Pick<T>(int n)=>3;static int Pick<T,U>(int n)=>n;", "return Pick<int,bool>(7);");
        yield return Case("named_filter", "static T Pick<T>(T first)=>first;static int Pick(int other)=>0;", "return Pick(first:7);");
        yield return Case("optional", "static T Pick<T>(T n,int tag=0)=>n;static int Pick(bool n)=>0;", "return Pick(7);");
        yield return Case("default_after_inference", "static T Pick<T>(T n,T other=default)where T:unmanaged=>n;static int Pick(bool n)=>0;", "return Pick(7);");
        yield return Case("named_order", "static int Next(ref int trace,int n){trace=trace*10+n;return n;}static int Pick<T>(T first,T second)=>7;static int Pick(bool first,bool second)=>0;", "int trace=0;int result=Pick(second:Next(ref trace,2),first:Next(ref trace,1));return trace==21?result:0;");
        yield return Case("owned", "static T Pick<T>(T item)=>item;static int Pick(bool item)=>0;", "Leaf a=new(){Value=7};Leaf b=Pick(a);return b.Value;", allocations: 1);
        yield return Case("owned_out", "static void Pick<T>(T item,out T output){output=item;}static void Pick(bool item){}", "Leaf a=new(){Value=7};Pick(a,out var b);return b.Value;", allocations: 1);
        yield return Case("ref_return", "static ref T Pick<T>(ref T n)=>ref n;static int Pick(int n)=>0;", "int n=3;ref int alias=ref Pick(ref n);alias+=4;return n;");
        yield return Case("explicit_in", "static T Pick<T>(in T n)where T:unmanaged=>n;static int Pick(int n)=>0;", "int n=7;return Pick(in n);");
        yield return Case("tuple", "static T Pick<T>((T n,int tag) item)=>item.n;static int Pick(bool item)=>0;", "return Pick((7,0));");
        yield return Case("tuple_owned_context", "static T Pick<T>((T n,Leaf leaf) item)=>item.n;static int Pick(bool item)=>0;", "return Pick((7,new(){Value=3}));", allocations: 1);
        yield return Case("whole_tuple", "static T Pick<T>(T item)=>item;static int Pick(bool item)=>0;", "var pair=Pick((3,4));return pair.Item1+pair.Item2;");
        yield return Case("collection_after_inference", "static T Pick<T>(T n,T[] values)where T:unmanaged=>values[0];static int Pick(bool n,bool values)=>0;", "return Pick(1,[7]);", allocations: 1);
        yield return Case("lambda_after_inference", "static T Pick<T>(T n,Func<T,T> map)=>map(n);static int Pick(bool n,bool map)=>0;", "return Pick(4,static n=>n+3);");
        yield return Case("template_selection", "static int Pick<T>(T n)=>3;static int Pick(int n)=>7;static int Forward<U>(U n)=>Pick(n);", "return Pick(1)==7&&Forward(1)==3?7:0;");
        yield return Case("explicit_template_selection", "static int Pick<T>(T n)=>7;static int Pick(int n)=>3;static int Forward<U>(U n)=>Pick<U>(n);", "return Forward(1);");
        yield return Case("instance", "", "Ops o=new();return o.Pick(7);", "struct Ops{public int Pick(bool n)=>0;public T Pick<T>(T n)=>n;}");
        yield return Case("implicit_instance", "", "Ops o=new();return o.Forward(7);", "struct Ops{public int Pick(bool n)=>0;public T Pick<T>(T n)=>n;public U Forward<U>(U n)=>Pick(n);}");
        yield return Case("generic_owner", "", "Ops<int> o=new();return o.Pick(7);", "struct Ops<T>{public int Pick(bool n)=>0;public U Pick<U>(U n)=>n;}");
        yield return Case("owner_template_selection", "", "return Ops<int>.Pick(1)==7&&Ops<int>.Forward(1)==3?7:0;", "struct Ops<T>{public static int Pick<U>(U n)=>3;public static int Pick(int n)=>7;public static int Forward(T n)=>Pick(n);}");
        yield return Case("method_group", "static int Pick<T>(T n)=>3;static int Pick(int n)=>7;", "Func<int,int> map=Pick;return map(1);");
        yield return Case("explicit_method_group", "static T Pick<T>(T n)=>n;static int Pick(int n)=>0;", "Func<int,int> map=Pick<int>;return map(7);");
        yield return Case("method_group_generic_second", "static int Pick(bool n)=>0;static T Pick<T>(T n)=>n;", "Func<int,int> map=Pick;return map(7);");
        yield return Case("method_group_template_selection", "static int Pick<T>(T n)=>3;static int Pick(int n)=>7;static int Forward<U>(U n){Func<U,int> map=Pick;return map(n);}", "return Forward(1)==3?7:0;");
        yield return Case("recursive", "static T Pick<T>(T n,int count)=>count==0?n:Pick(n,count-1);static int Pick(bool n)=>0;", "return Pick(7,3);");
        yield return Case("constraint_filter", "static int Pick<T>(T n)where T:class=>0;static int Pick(int n)=>7;", "return Pick(1);");
        yield return Case("constraint_filters_better_conversion", "static int Pick<T>(T n)where T:class=>0;static int Pick(int n)=>7;", "return Pick((byte)1);");
        yield return Case("interface_constraint", "static int Pick<T>(T n)where T:I=>n.Read();static int Pick(bool n)=>0;", "return Pick(new S());", "interface I{int Read();}struct S:I{public int Read()=>7;}");
        yield return Case("generic_arity_specificity", "static int Pick<T>(T a,int b)=>7;static int Pick<T,U>(T a,U b)=>3;", "return Pick(1,2);");
        yield return Case("nested_tuple", "static T Pick<T>(((T n,int tag) row,bool flag) item)=>item.row.n;static int Pick(bool item)=>0;", "return Pick(((7,0),true));");
        yield return Case("tuple_leaf_once", "static int Next(ref int trace,int n){trace=trace*10+n;return n;}static int Pick<T>((T n,int tag) item)=>7;static int Pick(bool item)=>0;", "int trace=0;int result=Pick((Next(ref trace,1),Next(ref trace,2)));return trace==12?result:0;");
        yield return Case("tuple_out_leaf", "static int Make(out int n){n=4;return 3;}static T Pick<T>((T n,int tag) item)=>item.n;static int Pick(bool item)=>0;", "int result=Pick((Make(out var n),n));return result+n;");
        yield return Case("view_inference", "static T Pick<T>(ReadOnlySpan<T> n)where T:unmanaged=>n[0];static int Pick(bool n)=>0;", "int[] a=[7];ReadOnlySpan<int> view=a;return Pick(view);", allocations: 1);
        yield return Case("explicit_view_conversion", "static T Pick<T>(ReadOnlySpan<T> n)where T:unmanaged=>n[0];static int Pick(bool n)=>0;", "int[] a=[7];return Pick<int>(a);", allocations: 1);
        yield return Case("generic_return_borrow", "static ReadOnlySpan<T> Pick<T>(ReadOnlySpan<T> n)=>n;static int Pick(bool n)=>0;", "int[] a=[7];ReadOnlySpan<int> view=Pick<int>(a);return view[0];", allocations: 1);
        yield return Case("typed_out_infers", "static void Pick<T>(out T n)where T:unmanaged{n=default;}static void Pick(bool n){}", "Pick(out int n);return n+7;");
        yield return Case("generic_owner_explicit_method_group", "", "Func<int,int> map=Ops<bool>.Pick<int>;return map(7);", "struct Ops<T>{public static T Pick(T n)=>n;public static U Pick<U>(U n)=>n;}");
        yield return Case("new_after_inference", "static T Pick<T>(T n,Leaf other)=>n;static int Pick(bool n,bool other)=>0;", "return Pick(7,new(){Value=3});", allocations: 1);
        yield return Case("default_uses_ordinary", "static int Pick<T>(T n)=>0;static int Pick(bool n)=>7;", "return Pick(default);");
        yield return Case("generic_main", "static int Main<T>(T n)=>0;static T Pick<T>(T n)=>n;static int Pick(bool n)=>0;", "return Pick(7);");
        yield return Case("explicit_method_group_specificity", "static int Pick<T>(T n)=>3;static int Pick<U>(U[] n)=>7;", "Func<int[],int> map=Pick<int>;return map(new[]{1});", allocations: 1);
        yield return Case("private_generic_filter", "", "return Api.Pick((byte)1);", "static class Api{private static int Pick<T>(T n)=>0;public static int Pick(int n)=>7;}");
        yield return Case("static_instance_mix", "", "Ops o=new();return o.Forward(7);", "struct Ops{static int Pick(bool n)=>0;T Pick<T>(T n)=>n;public U Forward<U>(U n)=>Pick(n);}");
        yield return Case("ordinary_in_tie", "static int Pick<T>(T n)=>3;static int Pick(in int n)=>7;", "int n=1;return Pick(n);");
        yield return Case("generic_value_in_tie", "static int Pick<T>(T n)=>7;static int Pick<U>(in U n)=>3;", "return Pick(1);");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Calls_match_csharp_and_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "owned_out" or "template_selection")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_calls_execute(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("static int Pick<T>(T n)=>0;static int Pick<U>(U n)=>0;", "return 0;", "SHP1003")]
    [InlineData("static int Pick<T>(T[] n)=>0;static int Pick<U>(U[] n)=>0;", "return 0;", "SHP1003")]
    [InlineData("static int Pick<T>((T a,int b) n)=>0;static int Pick<U>((U x,int y) n)=>0;", "return 0;", "SHP1003")]
    [InlineData("static int Pick<T>(T n)where T:class=>0;static int Pick<U>(U n)where U:struct=>0;", "return 0;", "SHP1003")]
    [InlineData("static int Pick<T>(ref T n)=>0;static int Pick<U>(out U n)where U:unmanaged{n=default;return 0;}", "return 0;", "SHP1003")]
    [InlineData("static int Pick<T>(Func<T,int> n)=>0;static int Pick<U>(Func<U,int> n)=>0;", "return 0;", "SHP1003")]
    [InlineData("static T Pick<T>(T n,T other)=>n;static int Pick(bool n)=>0;", "return Pick(1,true);", "SHP1004")]
    [InlineData("static int Pick<T>(T n)where T:class=>0;static int Pick(bool n)=>0;", "return Pick(1);", "SHP1004")]
    [InlineData("static int Pick<T>(T n)=>0;static int Pick(bool n)=>0;", "return Pick<int,bool>(1);", "SHP1004")]
    [InlineData("static T Pick<T>(T n)=>n;static int Pick(bool n)=>0;", "Leaf a=new();Leaf b=Pick(a);return a.Value;", "OWN2001")]
    [InlineData("static T Pick<T>(T n){T saved=n;return n;}static int Pick(bool n)=>0;", "return 0;", "OWN2001")]
    [InlineData("static int Pick<T>(T a,int b)=>0;static int Pick<U>(int a,U b)=>0;", "return Pick(1,1);", "SHP3063")]
    [InlineData("static T Pick<T>(T n)=>n;static int Pick(int n)=>0;", "Func<int,bool> map=Pick;return 0;", "SHP3058")]
    [InlineData("static int Pick<T>(T n)=>0;static int Pick(bool n)=>0;", "int n;return Pick(n);", "SHP2001")]
    [InlineData("static int Pick<T>(T n)=>0;static int Pick(bool n,int tag)=>0;", "return Pick(default);", "SHP1004")]
    [InlineData("static int Pick<T>(ReadOnlySpan<T> n)=>0;static int Pick(bool n)=>0;", "int[] a=[7];return Pick(a);", "SHP1004")]
    public void Invalid_signatures_and_calls_are_rejected(string methods, string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(methods, body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Optional_arity_is_compared_before_generic_preference()
    {
        var source = Source("static int Pick<T>(T n)=>3;static int Pick(int n,int tag=0)=>7;", "return Pick(1);");
        Assert.Equal(3, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(3, compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData(false, false)] [InlineData(false, true)]
    [InlineData(true, false)] [InlineData(true, true)]
    public void Native_exports_do_not_forget_uninstantiated_generic_overloads(bool genericFirst, bool instantiate)
    {
        var generic = "public static int Pick<T>(T n)=>3;";
        var ordinary = "public static int Pick(int n)=>7;";
        var source = new SourceFile("api.sp", "static class Api{" + (genericFirst ? generic + ordinary : ordinary + generic) +
            "public static int Run(int n)=>" + (instantiate ? "Pick<int>(n);" : "Pick(n);") + "}");
        var compilation = Compilation.CreateLibrary(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("pick", "Api.Pick")]));
        Assert.Contains("run", compilation.EmitLibraryLlvm([new("run", "Api.Run")]));
        if (instantiate)
        {
            var instance = Assert.Single(compilation.Lir!.Functions, f => f.Symbol.TypeArguments.Count != 0);
            Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("pick", instance.Symbol.FullName)]));
        }
    }

    [Fact]
    public void Only_the_selected_generic_method_is_instantiated()
    {
        var compilation = FrontendTests.Compile(Source("static int Pick<T>(T n)=>3;[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]static int Pick<U>(U[] n)=>7;", "return Pick(new[]{1});"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var instance = Assert.Single(compilation.Lir!.Functions, f => f.Symbol.Container == "Program" && f.Symbol.TypeArguments.Count != 0);
        Assert.Contains("overload:Pick:1", instance.Symbol.Name);
        Assert.Equal(TypeSymbol.Int, Assert.Single(instance.Symbol.TypeArguments));
        Assert.True(instance.Symbol.NoInlining);
        var entry = Assert.Single(compilation.Lir.Functions, f => f.Symbol.SourceName == "Main");
        Assert.Single(entry.Blocks.SelectMany(b => b.Instructions).OfType<LirCall>(), call => ReferenceEquals(call.Function, instance.Symbol));
        compilation.EmitLlvm();
    }
}
