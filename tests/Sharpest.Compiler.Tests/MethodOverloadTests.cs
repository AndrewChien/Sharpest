using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MethodOverloadTests
{
    private static string Source(string methods, string body, string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{" + methods + "static int Main(){" + body + "}}";
    private static object[] Case(string name, string methods, string body, string types = "", int allocations = 0) =>
        [name, Source(methods, body, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("scalar", "static int Pick(int n)=>n;static int Pick(bool n)=>0;", "return Pick(7);");
        yield return Case("arity", "static int Pick()=>7;static int Pick(int n)=>n;", "return Pick();");
        yield return Case("int_identity", "static int Pick(byte n)=>3;static int Pick(int n)=>7;", "return Pick(1);");
        yield return Case("byte_identity", "static int Pick(byte n)=>7;static int Pick(int n)=>3;", "byte n=1;return Pick(n);");
        yield return Case("constant", "static int Pick(byte n,bool flag)=>n;static int Pick(bool n,int flag)=>0;", "return Pick(7,true);");
        yield return Case("optional", "static int Pick(int n)=>7;static int Pick(int n,int extra=4)=>3;", "return Pick(1);");
        yield return Case("optional_empty", "static int Pick()=>7;static int Pick(int n=3)=>n;", "return Pick();");
        yield return Case("named_filter", "static int Pick(int first,int second)=>0;static int Pick(bool flag,int value)=>value;", "return Pick(value:7,flag:true);");
        yield return Case("named_order", "static int Mark(ref int trace,int n){trace=trace*10+n;return n;}static int Pick(int left,int right)=>left*10+right;static int Pick(bool left,bool right)=>0;", "int trace=0;int n=Pick(right:Mark(ref trace,2),left:Mark(ref trace,1));return trace==21&&n==12?7:0;");
        yield return Case("in_value", "static int Pick(int n)=>7;static int Pick(in int n)=>3;", "int n=1;return Pick(n);");
        yield return Case("explicit_in", "static int Pick(int n)=>3;static int Pick(in int n)=>7;", "int n=1;return Pick(in n);");
        yield return Case("ref_mode", "static int Pick(int n)=>0;static int Pick(ref int n){n++;return n;}", "int n=6;return Pick(ref n);");
        yield return Case("out_typed", "static int Pick(out int n){n=7;return 0;}static int Pick(out bool n){n=false;return 0;}", "Pick(out int n);return n;");
        yield return Case("out_var_shape", "static int Pick(out int n,int tag){n=7;return 0;}static int Pick(bool n)=>0;", "Pick(out var n,0);return n;");
        yield return Case("nullable", "static int Pick(int n)=>7;static int Pick(int? n)=>3;", "return Pick(1);");
        yield return Case("null_target", "static int Pick(byte? n)=>7;static int Pick(int? n)=>3;", "return Pick(null);");
        yield return Case("owned", "static int Pick(Leaf item)=>item.Value;static int Pick(int item)=>0;", "Leaf item=new(){Value=7};return Pick(item);", allocations: 1);
        yield return Case("owned_out", "static int Pick(out Leaf item){item=new(){Value=7};return 0;}static int Pick(int item)=>0;", "Pick(out Leaf item);return item.Value;", allocations: 1);
        yield return Case("span_target", "static int Pick(Span<int> values)=>values[0];static int Pick(ReadOnlySpan<int> values)=>0;", "int[] values=[7];return Pick(values);", allocations: 1);
        yield return Case("tuple", "static int Pick((int a,int b) input)=>input.a+input.b;static int Pick((bool a,bool b) input)=>0;", "return Pick((3,4));");
        yield return Case("tuple_owned", "static int Pick((Leaf item,int tag) input)=>input.item.Value;static int Pick((int item,bool tag) input)=>0;", "return Pick((new(){Value=7},1));", allocations: 1);
        yield return Case("lambda", "static int Pick(Func<int,int> map,int n)=>map(n);static int Pick(bool map,bool n)=>0;", "return Pick(static n=>n+3,4);");
        yield return Case("method_group", "static int Plus(int n)=>n+3;static int Plus(bool n)=>0;", "Func<int,int> map=Plus;return map(4);");
        yield return Case("qualified_method_group", "", "Func<int,int> map=Api.Pick;return map(7);", "static class Api{public static int Pick(int n)=>n;public static int Pick(bool n)=>0;}");
        yield return Case("instance", "", "S s=new(){Value=3};return s.Pick(4);", "struct S{public int Value;public int Pick(int n)=>Value+n;public int Pick(bool n)=>0;}");
        yield return Case("class_instance", "", "C c=new(){Value=3};return c.Pick(4);", "class C{public int Value;public int Pick(int n)=>Value+n;public int Pick(bool n)=>0;}", 1);
        yield return Case("implicit_instance", "", "S s=new();return s.Read();", "struct S{int Pick(int n)=>n;int Pick(bool n)=>0;public int Read()=>Pick(7);}");
        yield return Case("static_instance_mix", "", "S s=new();return s.Pick(7)+S.Pick(true);", "struct S{public int Pick(int n)=>n;public static int Pick(bool n)=>0;}");
        yield return Case("private_filter", "", "return Api.Pick((byte)1);", "static class Api{private static int Pick(byte n)=>3;public static int Pick(int n)=>7;}");
        yield return Case("second_recursive", "static int Pick(bool n)=>0;static int Pick(int n)=>n==0?7:Pick(n-1);", "return Pick(3);");
        yield return Case("second_generic_type", "", "S<int> s=new(){Value=7};return s.Pick(1);", "struct S<T>where T:unmanaged{public T Value;public T Pick(bool n)=>default;public T Pick(int n)=>Value;}");
        yield return Case("generic_selection", "", "S<int> s=new();return s.Pick(1)==7&&s.Forward(1)==3?7:0;", "struct S<T>{public int Pick(T n)=>3;public int Pick(int n)=>7;public int Forward(T n)=>Pick(n);}");
        yield return Case("generic_static_selection", "", "return S<int>.Pick(1)==7&&S<int>.Forward(1)==3?7:0;", "struct S<T>{public static int Pick(T n)=>3;public static int Pick(int n)=>7;public static int Forward(T n)=>Pick(n);}");
        yield return Case("generic_method_group", "", "Func<int,int> map=S<int>.Pick;return map(1)==7&&S<int>.Forward(1)==3?7:0;", "struct S<T>{public static int Pick(T n)=>3;public static int Pick(int n)=>7;public static int Forward(T n){Func<T,int> map=Pick;return map(n);}}");
        yield return Case("constructor_call", "", "S s=new();return s.Value;", "struct S{public int Value;public S(){Value=Pick(7);}static int Pick(int n)=>n;static int Pick(bool n)=>0;}");
        yield return Case("local_shadow", "static int Pick(int n)=>0;static int Pick(bool n)=>0;", "static int Pick(int n)=>n;return Pick(7);");
        yield return Case("borrow_return", "static ReadOnlySpan<int> Pick(ReadOnlySpan<int> values)=>values;static ReadOnlySpan<int> Pick(bool n)=>ReadOnlySpan<int>.Empty;", "int[] values=[7];ReadOnlySpan<int> view=Pick(values);return view[0];", allocations: 1);
        yield return Case("ref_return", "static ref int Pick(ref int n)=>ref n;static int Pick(int n)=>0;", "int n=3;ref int alias=ref Pick(ref n);alias+=4;return n;");
        yield return Case("char_widen", "static int Pick(int n)=>n;static int Pick(bool n)=>0;", "char n=(char)7;return Pick(n);");
        yield return Case("enum_zero", "static int Pick(E n)=>7;static int Pick(bool n)=>0;", "return Pick(0);", "enum E{Zero}");
        yield return Case("nested_tuple", "static int Pick(((int a,int b) row,int tag) n)=>n.row.a+n.row.b;static int Pick(((bool a,bool b) row,int tag) n)=>0;", "return Pick(((3,4),0));");
        yield return Case("out_tuple_leaf", "static Leaf Make(out int n){n=4;return new(){Value=3};}static int Pick((Leaf item,int tag) n)=>n.item.Value;static int Pick((int item,bool tag) n)=>0;", "int result=Pick((Make(out var n),1));return result+n;", allocations: 1);
        yield return Case("collection", "static int Pick(int[] values,int tag)=>values[0]+values[1];static int Pick(bool values,bool tag)=>0;", "return Pick([3,4],0);", allocations: 1);
        yield return Case("receiver_order", "static int Next(ref int trace){trace=trace*10+1;return 0;}static int Arg(ref int trace){trace=trace*10+2;return 4;}", "C[] values={new(){Value=3}};int trace=0;int result=values[Next(ref trace)].Pick(Arg(ref trace));return trace==12?result:0;", "class C{public int Value;public int Pick(int n)=>Value+n;public int Pick(bool n)=>0;}", 2);
        yield return Case("readonly_receiver", "", "S s=new(){Value=7};return s.Pick(1);", "readonly struct S{public int Value{get;init;}public int Pick(int n)=>Value;public int Pick(bool n)=>0;}");
        yield return Case("static_first_instance_call", "", "S s=new();return s.Read();", "struct S{static int Pick(bool n)=>0;int Pick(int n)=>n;public int Read()=>Pick(7);}");
        yield return Case("second_default", "static int Pick(bool n)=>0;static int Pick(int n,int extra=4)=>n+extra;", "return Pick(3);");
        yield return Case("generic_owner_default", "", "return S<int>.Pick(3);", "struct S<T>{public static int Pick(bool n)=>0;public static int Pick(int n,int extra=4)=>n+extra;}");
        yield return Case("main_overload", "static int Main(int n)=>n;static int Pick(int n)=>n;static int Pick(bool n)=>0;", "return Pick(7);");
        yield return Case("second_method_group", "static int Pick(int n)=>0;static int Pick(bool n)=>n?7:0;", "Func<bool,int> map=Pick;return map(true);");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Overloaded_calls_match_csharp_and_resources(string name, string source, int allocations)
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

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "named_order" or "tuple_owned" or "generic_selection" or "method_group" or "borrow_return")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_overloads_execute(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("static int Pick(int n)=>0;static bool Pick(int n)=>true;", "return 0;", "", "SHP1003")]
    [InlineData("static int Pick(ref int n)=>0;static int Pick(out int n){n=0;return 0;}", "return 0;", "", "SHP1003")]
    [InlineData("static int Pick((int a,int b) n)=>0;static int Pick((int x,int y) n)=>0;", "return 0;", "", "SHP1003")]
    [InlineData("static int Pick(byte a,int b)=>0;static int Pick(int a,byte b)=>0;", "return Pick(1,1);", "", "SHP3063")]
    [InlineData("static int Pick(int n)=>0;static int Pick(bool n)=>0;", "return Pick(\"x\");", "", "SHP1004")]
    [InlineData("static int Pick(out int n){n=0;return 0;}static int Pick(out bool n){n=false;return 0;}", "Pick(out var n);return 0;", "", "SHP3063")]
    [InlineData("static int Pick(int n)=>0;static int Pick(bool n)=>0;", "Func<int> map=Pick;return 0;", "", "SHP3058")]
    [InlineData("static int Pick<T>(T n)=>0;static int Pick(bool n)=>0;", "return 0;", "", "SHP3062")]
    [InlineData("static int Pick(int n)=>0;static int Pick<T>(T n)=>0;", "return 0;", "", "SHP3062")]
    [InlineData("", "return 0;", "interface I{int Pick(int n);int Pick(bool n);}", "SHP3062")]
    [InlineData("", "return 0;", "static class E{public static int Pick(this int n)=>0;public static int Pick(this bool n)=>0;}", "SHP3062")]
    [InlineData("static int Pick(Leaf item)=>7;static int Pick(int item)=>0;", "Leaf item=new();int n=Pick(item);return item.Value;", "", "OWN2001")]
    [InlineData("static int Pick(int n)=>0;static int Pick(bool n)=>0;", "int n;return Pick(n);", "", "SHP2001")]
    [InlineData("", "return S.Pick(1);", "struct S{public int Pick(int n)=>7;public int Pick(bool n)=>0;}", "SHP1004")]
    [InlineData("", "S s=new();return s.Pick(1);", "struct S{public static int Pick(int n)=>7;public static int Pick(bool n)=>0;}", "SHP1004")]
    [InlineData("", "return 0;", "struct S<T>{public int Pick(T n){int missing;return missing;}public int Pick(int n)=>0;}", "SHP2001")]
    [InlineData("", "return 0;", "struct S{public int Pick(int n)=>0;public static int Pick(int n)=>0;}", "SHP1003")]
    [InlineData("static int Pick(int n=0)=>0;static int Pick(int other=1)=>0;", "return 0;", "", "SHP1003")]
    [InlineData("static int Pick(int n)=>0;static int Pick(bool n)=>0;", "int n=0;return Pick(ref n);", "", "SHP1004")]
    [InlineData("static int Pick(int n)=>7;static int Pick(bool n)=>0;", "Func<int,bool> map=Pick;return 0;", "", "SHP3058")]
    [InlineData("", "return 0;", "interface I{int Read();}struct S:I{public int Read()=>7;public int Pick(int n)=>0;public int Pick(bool n)=>0;}", "SHP3062")]
    [InlineData("", "S s=new();var(a,b)=s;return 0;", "struct S{public void Deconstruct(out int a,out int b){a=0;b=0;}public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}}", "SHP3062")]
    [InlineData("", "S s=new();return s is [..[1]]?7:0;", "struct S{public readonly int Length=>1;public readonly int this[int n]=>1;public readonly int[] Slice(int start,int length)=>new[]{1};public readonly int[] Slice(bool start,bool length)=>new[]{1};}", "SHP3062")]
    [InlineData("static int Read(in S s)=>s.Pick(1);", "return 0;", "struct S{public int Pick(int n)=>7;public readonly int Pick(byte n)=>3;}", "SHP3006")]
    [InlineData("", "S s=new();Func<int,int> map=s.Pick;return 0;", "struct S{public int Pick(int n)=>n;public int Pick(bool n)=>0;}", "SHP3003")]
    public void Invalid_signatures_calls_and_lifetimes_are_rejected(string methods, string body, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(methods, body, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Native_exports_require_a_unique_source_method_name()
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("api.sp", "static class Api{public static int Pick(int n)=>n;public static int Pick(bool n)=>0;public static int Run(int n)=>Pick(n);}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("pick", "Api.Pick")]));
        Assert.Contains("run", compilation.EmitLibraryLlvm([new("run", "Api.Run")]));
    }

    [Fact]
    public void Overloads_keep_independent_symbols_and_direct_calls()
    {
        var source = Source("static int Pick(int n)=>0;[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]static int Pick(bool n)=>7;", "return Pick(true);");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var overloads = compilation.Lir!.Functions.Where(f => f.Symbol.Container == "Program" && f.Symbol.SourceName == "Pick").ToArray();
        Assert.Equal(2, overloads.Length);
        Assert.Equal(2, overloads.Select(f => f.Symbol.Name).Distinct().Count());
        var selected = Assert.Single(overloads, f => f.Symbol.Parameters[0].Type == TypeSymbol.Bool);
        Assert.True(selected.Symbol.NoInlining);
        var entry = Assert.Single(compilation.Lir.Functions, f => f.Symbol.SourceName == "Main");
        Assert.Single(entry.Blocks.SelectMany(b => b.Instructions).OfType<LirCall>(), call => ReferenceEquals(call.Function, selected.Symbol));
        compilation.EmitLlvm();
    }
}
