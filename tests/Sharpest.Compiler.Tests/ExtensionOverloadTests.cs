using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ExtensionOverloadTests
{
    private static string Source(string methods, string body, string more = "", string helpers = "", string types = "") =>
        "using System;using Tools;class Leaf{public int Value;}struct Counter{public int Value;}" + types +
        "namespace Tools{static class Ops{" + methods + "}" + more + "}static class Program{" + helpers + "static int Main(){" + body + "}}";
    private static object[] Case(string name, string methods, string body, string more = "", string helpers = "", string types = "", int allocations = 0) =>
        [name, Source(methods, body, more, helpers, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("scalar", "public static int Pick(this int n,int value)=>value;public static int Pick(this int n,bool value)=>0;", "return 0.Pick(7);");
        yield return Case("receiver_shapes", "public static int Pick(this int n)=>n;public static int Pick(this bool n)=>0;", "return 7.Pick();");
        yield return Case("arity", "public static int Pick(this int n)=>n;public static int Pick(this int n,int value)=>0;", "return 7.Pick();");
        yield return Case("optional", "public static int Pick(this int n,int value)=>value;public static int Pick(this int n,int value,int tag=0)=>0;", "return 0.Pick(7);");
        yield return Case("named_filter", "public static int Pick(this int n,int first)=>first;public static int Pick(this int n,bool other)=>0;", "return 0.Pick(first:7);");
        yield return Case("named_order", "public static int Pick(this int n,int first,int second)=>7;public static int Pick(this int n,bool first,bool second)=>0;", "int trace=0;int result=Mark(ref trace,1).Pick(second:Mark(ref trace,2),first:Mark(ref trace,3));return trace==123?result:0;", helpers:"static int Mark(ref int trace,int n){trace=trace*10+n;return n;}");
        yield return Case("conversion", "public static int Pick(this int n,byte value)=>3;public static int Pick(this int n,int value)=>7;", "return 0.Pick(1);");
        yield return Case("ref_receiver", "public static int Pick(this ref Counter n,int value){n.Value+=value;return n.Value;}public static int Pick(this ref Counter n,bool value)=>0;", "Counter n=new(){Value=3};return n.Pick(4);");
        yield return Case("in_receiver", "public static int Pick(this in Counter n,int value)=>n.Value;public static int Pick(this in Counter n,bool value)=>0;", "Counter n=new(){Value=7};return n.Pick(0);");
        yield return Case("receiver_value_in", "public static int Pick(this Counter n)=>7;public static int Pick(this in Counter n)=>3;", "Counter n=new();return n.Pick();");
        yield return Case("ordinary_generic", "public static int Pick<T>(this T n)=>3;public static int Pick(this int n)=>7;", "return 1.Pick();");
        yield return Case("explicit_generic", "public static int Pick<T>(this T n)=>7;public static int Pick(this int n)=>3;", "return 1.Pick<int>();");
        yield return Case("generic_receiver_specificity", "public static int Pick<T>(this T n)=>3;public static int Pick<U>(this U[] n)=>7;", "int[] n=[1];return n.Pick();", allocations:1);
        yield return Case("generic_argument", "public static T Pick<T>(this int n,T value)=>value;public static int Pick(this int n,bool value)=>0;", "return 0.Pick(7);");
        yield return Case("generic_both", "public static U Pick<T,U>(this T n,U value)=>value;public static int Pick(this bool n,bool value)=>0;", "return 0.Pick(7);");
        yield return Case("generic_owned_receiver", "public static T Pick<T>(this T n,int tag)=>n;public static int Pick(this Leaf n,bool tag)=>0;", "Leaf a=new(){Value=7};Leaf b=a.Pick(0);return b.Value;", allocations:1);
        yield return Case("owned_out", "public static void Pick<T>(this int n,T value,out T output){output=value;}public static void Pick(this int n,bool value){}", "Leaf a=new(){Value=7};0.Pick(a,out var b);return b.Value;", allocations:1);
        yield return Case("tuple_context", "public static T Pick<T>(this int n,(T value,Leaf item) pair)=>pair.value;public static int Pick(this int n,bool pair)=>0;", "return 0.Pick((7,new(){Value=3}));", allocations:1);
        yield return Case("lambda_context", "public static T Pick<T>(this T n,Func<T,T> map)=>map(n);public static int Pick(this int n,bool map)=>0;", "return 4.Pick(static n=>n+3);");
        yield return Case("source_group_static", "public static int Pick(this int n,int value)=>value;public static int Pick(this int n,bool value)=>0;", "return Ops.Pick(value:7,n:0);");
        yield return Case("source_group_method_group", "public static int Pick(this int n,int value)=>value;public static int Pick(this int n,bool value)=>0;", "Func<int,int,int> map=Ops.Pick;return map(0,7);");
        yield return Case("multiple_classes", "public static int Pick(this int n,bool value)=>0;", "return 0.Pick(7);", "static class More{public static int Pick(this int n,int value)=>value;}");
        yield return Case("multiple_classes_generic", "public static int Pick<T>(this T n)=>3;", "return 1.Pick();", "static class More{public static int Pick(this int n)=>7;}");
        yield return Case("template_selection", "public static int Pick<T>(this T n)=>3;public static int Pick(this int n)=>7;", "return 1.Pick()==7&&Forward(1)==3?7:0;", helpers:"static int Forward<U>(U n)=>n.Pick();");
        yield return Case("cross_class_template", "public static int Pick<T>(this T n,int tag)=>0;", "return Forward(1);", "static class More{public static int Pick<U>(this U n,bool tag)=>7;}", "static int Forward<V>(V n)=>n.Pick(true);");
        yield return Case("generic_owner_template", "public static int Pick<T>(this T n)=>3;public static int Pick(this int n)=>7;", "return Box<int>.Forward(1)==3?7:0;", types:"struct Box<T>{public static int Forward(T n)=>n.Pick();}");
        yield return Case("ref_return", "public static ref int Pick(this ref Counter n,int tag)=>ref n.Value;public static int Pick(this ref Counter n,bool tag)=>0;", "Counter n=new(){Value=3};ref int alias=ref n.Pick(0);alias=7;return n.Value;");
        yield return Case("borrowed_return", "public static ReadOnlySpan<T> Pick<T>(this ReadOnlySpan<T> n,int tag)=>n;public static int Pick(this ReadOnlySpan<int> n,bool tag)=>0;", "int[] a=[7];ReadOnlySpan<int> view=a;ReadOnlySpan<int> result=view.Pick(0);return result[0];", allocations:1);
        yield return Case("instance_priority", "public static int Pick(this S n,int value)=>0;public static int Pick(this S n,bool value)=>0;", "S n=new();return n.Pick(1);", types:"struct S{public int Pick(int value)=>7;}");
        yield return Case("unrelated_intrinsic", "public static int AsSpan(this int n,int value)=>value;public static int AsSpan(this int n,bool value)=>0;", "return 0.AsSpan(7);");
        yield return Case("mixed_source_group", "public static int Pick(this int n,int value)=>value;public static int Pick(bool value)=>0;", "return 0.Pick(7);");
        yield return Case("generic_constraint_filter", "public static int Pick<T>(this T n)where T:class=>0;public static int Pick(this int n)=>7;", "return 0.Pick();");
        yield return Case("generic_ref_receiver", "public static ref T Pick<T>(this ref T n,int tag)where T:struct=>ref n;public static int Pick(this ref Counter n,bool tag)=>0;", "Counter n=new(){Value=3};ref Counter alias=ref n.Pick(0);alias.Value=7;return n.Value;");
        yield return Case("named_optional", "public static int Pick(this int n,int first=3,int second=4)=>first+second;public static int Pick(this int n,bool first)=>0;", "return 0.Pick(second:4);");
        yield return Case("out_tuple_leaf", "public static T Pick<T>(this int n,(T value,int tag) pair)=>pair.value;public static int Pick(this int n,bool pair)=>0;", "int result=0.Pick((Make(out var n),n));return result+n;", helpers:"static int Make(out int n){n=4;return 3;}");
        yield return Case("explicit_type_arity", "public static int Pick<T>(this int n,int value)=>0;public static U Pick<T,U>(this T n,U value)=>value;", "return 0.Pick<int,int>(7);");
        yield return Case("static_generic_method_group", "public static T Pick<T>(this T n,int tag)=>n;public static int Pick(this int n,bool tag)=>0;", "Func<int,int,int> map=Ops.Pick<int>;return map(7,0);");
        yield return Case("explicit_deconstruct", "public static void Deconstruct(this in Counter n,out int a,out int b){a=3;b=4;}public static void Deconstruct(this in Counter n,out int a,out int b,out int c){a=0;b=0;c=0;}", "Counter n=new();n.Deconstruct(out var a,out var b);return a+b;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Reduced_calls_match_csharp_and_resources(string name, string source, int allocations)
    {
        _=name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native()=>Values().Where(row=>(string)row[0] is "named_order" or "generic_owned_receiver" or "cross_class_template")
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0],row[1],optimize}));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_reduced_calls_execute(string name,string source,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("public static int Pick(this int n,int value)=>0;public static int Pick(this int n,int other)=>0;","return 0;","","SHP1003")]
    [InlineData("public static int Pick<T>(this T n)=>0;public static int Pick<U>(this U n)=>0;","return 0;","","SHP1003")]
    [InlineData("public static int Pick(this int n,int value)=>0;public static int Pick(this int n,bool value)=>0;","return 0.Pick(\"x\");","","SHP1004")]
    [InlineData("public static int Pick(this int n)=>0;","return 1.Pick();","static class More{public static int Pick(this int n)=>0;}","SHP3054")]
    [InlineData("public static int Pick(this int n,byte a,int b)=>0;public static int Pick(this int n,int a,byte b)=>0;","return 0.Pick(1,1);","","SHP3054")]
    [InlineData("public static int Pick(this int n,int value)=>0;public static int Pick(this int n,bool value)=>0;","return 0.Pick(n:7);","","SHP1004")]
    [InlineData("public static T Pick<T>(this T n,int tag)=>n;public static int Pick(this Leaf n,bool tag)=>0;","Leaf a=new();Leaf b=a.Pick(0);return a.Value;","","OWN2001")]
    [InlineData("public static int Pick(this ref Counter n,int value)=>0;public static int Pick(this in Counter n,bool value)=>0;","return 0;","static class More{public static int Read(in Counter n)=>n.Pick(1);}","SHP3006")]
    [InlineData("public static int Pick(this ref Counter n,int value)=>0;public static int Pick(this ref Counter n,bool value)=>0;","return new Counter().Pick(1);","","SHP3004")]
    [InlineData("public static ref int Pick(this ref Counter n,int tag)=>ref n.Value;public static int Pick(this ref Counter n,bool tag)=>0;","return 0;","static class More{public static ref int Escape(){Counter n=new();return ref n.Pick(0);}}","SHP3010")]
    [InlineData("public static int Pick<T>(this T n,T other)=>0;public static int Pick(this int n,bool other,int tag)=>0;","return 0.Pick(true);","","SHP1004")]
    [InlineData("public static int Pick<T>(this T n)where T:class=>0;public static int Pick(this int n,bool other)=>0;","return 0.Pick();","","SHP1004")]
    [InlineData("public static void Deconstruct(this in Counter n,out int a,out int b){a=3;b=4;}public static void Deconstruct(this in Counter n,out int a,out int b,out int c){a=0;b=0;c=0;}","Counter n=new();var(a,b)=n;return a+b;","","SHP3054")]
    public void Invalid_calls_and_lifetimes_are_rejected(string methods,string body,string more,string code)
    {
        var compilation=FrontendTests.Compile(Source(methods,body,more));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Fact]
    public void Same_layer_namespace_imports_rank_all_candidates()
    {
        var source="using A;using B;namespace A{static class E{public static int Pick(this int n,bool value)=>0;}}namespace B{static class E{public static int Pick(this int n,int value)=>value;}}namespace App{static class Program{static int Main()=>0.Pick(7);}}";
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Fact]
    public void Ref_receiver_overloads_restore_an_owning_class_handle()
    {
        var source=Source("public static Leaf Pick(this ref Leaf n,int value){Leaf old=n;n=new(){Value=value};return old;}public static int Pick(this in Leaf n,bool value)=>n.Value;", "Leaf a=new(){Value=3};Leaf old=a.Pick(7);return a.Value+old.Value;");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(10,result.ExitCode);
        Assert.Equal(2,result.AllocationCount);
        Assert.Equal(2,result.DropCount);
        compilation.EmitLlvm();
    }

    [Fact]
    public void Reduced_and_static_overloads_share_one_instantiation()
    {
        var compilation=FrontendTests.Compile(Source("public static T Pick<T>(this T n,int tag)=>n;public static int Pick(this int n,bool tag)=>0;","return 3.Pick(0)+Ops.Pick(4,0);"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        var instance=Assert.Single(compilation.Lir!.Functions,f=>f.Symbol.TypeArguments.Count!=0);
        var entry=Assert.Single(compilation.Lir.Functions,f=>f.Symbol.SourceName=="Main");
        Assert.Equal(2,entry.Blocks.SelectMany(b=>b.Instructions).OfType<LirCall>().Count(call=>ReferenceEquals(call.Function,instance.Symbol)));
        compilation.EmitLlvm();
    }
}
