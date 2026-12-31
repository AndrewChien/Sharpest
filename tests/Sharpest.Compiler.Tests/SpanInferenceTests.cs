using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SpanInferenceTests
{
    private const string Helpers = "static ref readonly T Peek<T>(ReadOnlySpan<T> values,int index)=>ref values[index];static ref T At<T>(Span<T> values,int index)=>ref values[index];static int Count<T>(ReadOnlySpan<T> values)=>values.Length;";
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + Helpers + methods + "}";
    private static object[] Case(string name, string body, int allocations = 1, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("array_readonly", "int[] values={1,7};return Peek(values,1);");
        yield return Case("array_mutable", "int[] values={1,3};At(values,1)=7;return values[1];");
        yield return Case("span_readonly", "int[] values={1,7};Span<int> span=values;return Peek(span,1);");
        yield return Case("stack_readonly", "Span<int> span=stackalloc int[]{1,7};return Peek(span,1);", 0);
        yield return Case("slice_readonly", "int[] values={1,7};Span<int> span=values;return Peek(span.Slice(1),0);");
        yield return Case("byte", "byte[] values={7};return Peek(values,0);");
        yield return Case("char", "char[] values={(char)7};return Peek(values,0);");
        yield return Case("bool", "bool[] values={true};return Peek(values,0)?7:0;");
        yield return Case("owned_readonly", "Leaf[] values={new(){Value=7}};ref readonly Leaf saved=ref Peek(values,0);return saved.Value;", 2);
        yield return Case("owned_replace", "Leaf[] values={new(){Value=3}};At(values,0)=new(){Value=7};return values[0].Value;", 3);
        yield return Case("array_element", "int[][] values={new[]{7}};return Peek(values,0)[0];", 2);
        yield return Case("tuple_element", "(int X,int Y)[] values={(3,4)};ref readonly var saved=ref Peek(values,0);return saved.X+saved.Y;");
        yield return Case("generic_forward", "int[] values={7};return Forward(in values);", methods: "static ref readonly T Forward<T>(in T[] values)=>ref Peek(values,0);");
        yield return Case("generic_readonly", "int[] values={7};return Forward(in values);", methods: "static int Forward<T>(in T[] values)=>Count(values)+6;");
        yield return Case("borrowed_return", "int[] values={1,7};var tail=Tail(values);return tail[0];", methods: "static ReadOnlySpan<T> Tail<T>(ReadOnlySpan<T> values)=>values.Slice(1);");
        yield return Case("last_use", "int[] values={7};ref readonly int saved=ref Peek(values,0);int result=saved;values=new[]{3};return result;", 2);
        yield return Case("local_function", "int[] values={7};return First(values);static ref readonly T First<T>(ReadOnlySpan<T> input)=>ref input[0];");
        yield return Case("instance", "Reader reader=new();int[] values={7};return reader.First(values);", types: "readonly struct Reader{public ref readonly T First<T>(ReadOnlySpan<T> input)=>ref input[0];}");
        yield return Case("generic_owner", "Reader<int> reader=new();int[] values={7};return reader.First(values);", types: "readonly struct Reader<U>where U:unmanaged{public ref readonly T First<T>(ReadOnlySpan<T> input)=>ref input[0];}");
        yield return Case("named", "int[] values={1,7};return Read(index:1,values:values);", methods: "static ref readonly T Read<T>(ReadOnlySpan<T> values,int index)=>ref values[index];");
        yield return Case("optional", "int[] values={7};return Read(values);", methods: "static ref readonly T Read<T>(ReadOnlySpan<T> values,int index=0)=>ref values[index];");
        yield return Case("callback", "int[] values={7};return Read(values,First);", methods: "static T Read<T>(ReadOnlySpan<T> values,Reader<T> reader)where T:unmanaged=>reader(values);static T First<T>(ReadOnlySpan<T> input)where T:unmanaged=>input[0];", types: "delegate T Reader<T>(ReadOnlySpan<T> values);");
        yield return Case("overload", "int[] values={7};return Read(values);", methods: "static ref readonly T Read<T>(ReadOnlySpan<T> values)=>ref values[0];static int Read(bool value)=>0;");
        yield return Case("overload_mutable_to_readonly", "int[] values={7};Span<int> span=values;return Read(span);", methods: "static ref readonly T Read<T>(ReadOnlySpan<T> values)=>ref values[0];static int Read(bool value)=>0;");
        yield return Case("overload_template", "int[] values={7};return Forward(in values);", methods: "static ref readonly T Read<T>(ReadOnlySpan<T> values)=>ref values[0];static int Read(int[] values)=>0;static ref readonly T Forward<T>(in T[] values)=>ref Read(values);");
        yield return Case("two_inputs", "int[] first={1},second={7};Span<int> span=first;return Second(span,second);", 2, "static ref readonly T Second<T>(ReadOnlySpan<T> first,ReadOnlySpan<T> second)=>ref second[0];");
        yield return Case("out_inference", "int[] values={7};First(values,out var result);return result;", methods: "static void First<T>(ReadOnlySpan<T> values,out T result)where T:unmanaged{result=values[0];}");
        yield return Case("receiver_once", "int[] values={7};int calls=0;return Read(View(ref values,ref calls),Index(ref calls))+calls-12;", methods: "static ReadOnlySpan<T> Read<T>(ReadOnlySpan<T> values)=>values;static ref readonly T Read<T>(ReadOnlySpan<T> values,int index)=>ref values[index];static Span<int> View(ref int[] values,ref int calls){calls=calls*10+1;return values;}static int Index(ref int calls){calls=calls*10+2;return 0;}");
        yield return Case("extension_array", "int[] values={7};return values.FirstValue();", types: "static class Extensions{public static ref readonly T FirstValue<T>(this ReadOnlySpan<T> values)=>ref values[0];}");
        yield return Case("extension_span", "int[] values={7};Span<int> span=values;return span.FirstValue();", types: "static class Extensions{public static ref readonly T FirstValue<T>(this ReadOnlySpan<T> values)=>ref values[0];}");
        yield return Case("extension_nongeneric", "int[] values={7};return values.FirstValue();", types: "static class Extensions{public static int FirstValue(this ReadOnlySpan<int> values)=>values[0];}");
        yield return Case("extension_array_identity", "int[] values={7};return values.Read();", types: "static class Extensions{public static int Read<T>(this T[] values)=>7;public static int Read<T>(this ReadOnlySpan<T> values)=>0;}");
        yield return Case("extension_span_identity", "int[] values={7};Span<int> span=values;return span.Read();", types: "static class Extensions{public static int Read<T>(this Span<T> values)=>7;public static int Read<T>(this ReadOnlySpan<T> values)=>0;}");
        yield return Case("extension_mutable", "int[] values={3};values.Element(0)=7;return values[0];", types: "static class Extensions{public static ref T Element<T>(this Span<T> values,int index)=>ref values[index];}");
        yield return Case("extension_overload", "int[] values={7};return values.Read(0);", types: "static class Extensions{public static ref readonly T Read<T>(this ReadOnlySpan<T> values,int index)=>ref values[index];public static int Read(this int[] values,bool flag)=>0;}");
        yield return Case("extension_template", "int[] values={7};return Forward(in values);", methods: "static ref readonly T Forward<T>(in T[] values)=>ref values.FirstValue();", types: "static class Extensions{public static ref readonly T FirstValue<T>(this ReadOnlySpan<T> values)=>ref values[0];}");
        yield return Case("deconstruct", "int[] values={3,4};var(first,second)=values;return first+second;", types: "static class Extensions{public static void Deconstruct<T>(this ReadOnlySpan<T> values,out T first,out T second)where T:unmanaged{first=values[0];second=values[1];}}");
        yield return Case("deconstruct_span", "int[] values={3,4};Span<int> span=values;var(first,second)=span;return first+second;", types: "static class Extensions{public static void Deconstruct<T>(this ReadOnlySpan<T> values,out T first,out T second)where T:unmanaged{first=values[0];second=values[1];}}");
        yield return Case("deconstruct_identity", "int[] values={3,4};var(first,second)=values;return first+second;", types: "static class Extensions{public static void Deconstruct<T>(this T[] values,out int first,out int second){first=3;second=4;}public static void Deconstruct<T>(this ReadOnlySpan<T> values,out int first,out int second){first=0;second=0;}}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Inferred_view_calls_match_reference_values_and_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, languageVersion: LanguageVersion.Preview));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("int[] first={1};byte[] second={7};Read(first,second);return 0;", "static void Read<T>(ReadOnlySpan<T> first,ReadOnlySpan<T> second){}", "SHP3038")]
    [InlineData("int[] values={7};Read(values);return 0;", "static void Read<T>(ReadOnlySpan<T> values)where T:class{}", "SHP3038")]
    [InlineData("Read(default);return 0;", "static void Read<T>(ReadOnlySpan<T> values){}", "SHP3038")]
    [InlineData("Read([7]);return 0;", "static void Read<T>(ReadOnlySpan<T> values){}", "SHP3038")]
    [InlineData("int[] values={7};Read(ref values);return 0;", "static void Read<T>(ref ReadOnlySpan<T> values){}", "SHP3013")]
    [InlineData("int[] values={7};ReadOnlySpan<int> span=values;At(span,0)=3;return 0;", "", "SHP3038")]
    [InlineData("int[] values={7};ref readonly int saved=ref Peek(values,0);values=new[]{3};return saved;", "", "OWN2002")]
    [InlineData("int[] values={7};ref readonly int saved=ref Peek(values,0);At(values,0)=3;return saved;", "", "OWN2002")]
    [InlineData("int[] values={7};Peek(values,0)=3;return 0;", "", "SHP3006")]
    [InlineData("return Peek(new[]{7},0);", "", "SHP3010")]
    [InlineData("return 0;", "static ref readonly T Bad<T>()where T:unmanaged{T[] values=new T[1];return ref Peek(values,0);}", "SHP3010")]
    public void Inference_does_not_weaken_constraints_or_borrow_permissions(string body, string methods, string code) =>
        Reject(Source(body, methods), code);

    [Fact]
    public void Method_groups_still_require_exact_parameter_types()
    {
        Reject(Source("Reader read=Count;return 0;", types: "delegate int Reader(int[] values);"), "SHP3038");
        Reject(Source("Reader read=Count<int>;return 0;", types: "delegate int Reader(int[] values);"), "SHP3058");
    }

    [Fact]
    public void Better_receiver_and_better_argument_on_different_candidates_remain_ambiguous() =>
        Reject(Source("int[] values={7};byte tag=0;return values.Read(tag);", types: "static class Extensions{public static int Read<T>(this T[] values,int tag)=>7;public static int Read<T>(this ReadOnlySpan<T> values,byte tag)=>0;}"), "SHP3054");

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Array_to_view_overloads_keep_existing_target_conversion_order(bool extension)
    {
        var methods = "static int Read<T>(Span<T> values)=>7;static int Read<T>(ReadOnlySpan<T> values)=>0;";
        var source = extension
            ? Source("int[] values={7};return values.Read();", types: "static class Extensions{" + methods.Replace("static int Read<T>(", "public static int Read<T>(this ") + "}")
            : Source("int[] values={7};return Read(values);", methods);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        compilation.EmitLlvm();
    }

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "owned_replace" or "extension_mutable" or "overload_template")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_inferred_calls_execute(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Fact]
    public void Implicit_and_explicit_type_arguments_reuse_one_direct_target()
    {
        var compilation = FrontendTests.Compile(Source("int[] values={3,4};return Count(values)+Count<int>(values)+3;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var count = Assert.Single(compilation.Lir!.Functions, f => f.Symbol.FullName == "Program.Count<int>");
        Assert.Equal(new[] { TypeSymbol.Int }, count.Symbol.TypeArguments);
        Assert.Equal(2, compilation.Lir.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirCall>()
            .Count(call => ReferenceEquals(call.Function, count.Symbol)));
        compilation.EmitLlvm();
    }
}
