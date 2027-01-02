using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SequenceViewTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;" + types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 1, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("int_and_named_start", "int[] data=[1,7,9];return data.AsSpan(1)[0]==7&&data.AsSpan(start:1)[0]==7?7:0;");
        yield return Case("index_literal_and_saved", "int[] data=[1,7,9];Index at=^2;return data.AsSpan(^2)[0]==7&&data.AsSpan(at)[0]==7?7:0;");
        yield return Case("index_named_conversion", "int[] data=[1,7];byte start=1;return data.AsSpan(startIndex:start)[0];");
        yield return Case("index_named_target_new", "int[] data=[1,7,9];return data.AsSpan(startIndex:new(2,true))[0];");
        yield return Case("range_literal_and_saved", "int[] data=[1,7,9];Range range=1..^1;return data.AsSpan(1..^1)[0]==7&&data.AsSpan(range)[0]==7?7:0;");
        yield return Case("range_named_target_new", "int[] data=[1,7,9];return data.AsSpan(range:new(1,^1))[0];");
        yield return Case("named_defaults_without_type_tokens", "int[] data=[7];return data.AsSpan(startIndex:default)[0]==7&&data.AsSpan(range:default).Length==0&&data.AsSpan(start:default)[0]==7?7:0;");
        yield return Case("named_empty_new", "int[] data=[7];return data.AsSpan(startIndex:new())[0]==7&&data.AsSpan(range:new()).Length==0?7:0;");
        yield return Case("unused_valid_views", "int[] data=[1,7];data.AsSpan(start:1);data.AsSpan(^1);data.AsSpan(1..);ReadOnlySpan<int> view=data;view.Slice(length:0,start:2);return data[1];");
        yield return Case("empty_tail", "int[] data=[1,7];return data.AsSpan(^0).Length==0&&data.AsSpan(^0..).Length==0&&data.AsSpan(2..2).Length==0?7:0;");
        yield return Case("empty_array", "int[] data=[];return data.AsSpan(^0).Length==0&&data.AsSpan(..).Length==0?7:0;", 0);
        yield return Case("range_is_a_writable_borrow", "int[] data=[1,3,9];{var view=data.AsSpan(1..^1);view[0]=7;}return data[1];");
        yield return Case("index_is_a_writable_borrow", "int[] data=[1,3];{var view=data.AsSpan(startIndex:^1);view[0]=7;}return data[1];");
        yield return Case("owned_elements_are_not_copied", "Node[] data=[new(){Value=1},new(){Value=7}];return data.AsSpan(1..)[0].Value;", 3, types:"class Node{public int Value;}");
        yield return Case("generic_array_borrowed_return", "int[] data=[1,3,9];{var view=Cut<int>(ref data,1..^1);view[0]=7;}return data[1];", methods:"static Span<T> Cut<T>(ref T[] source,Range range)=>source.AsSpan(range);");
        yield return Case("readonly_result", "int[] data=[1,7,9];ReadOnlySpan<int> view=data.AsSpan(range:1..^1);return view[0];");
        yield return Case("slice_named_reorder", "Span<int> data=stackalloc int[]{1,3,9};{var view=data.Slice(length:1,start:1);view[0]=7;}return data[1];", 0);
        yield return Case("readonly_slice_named", "ReadOnlySpan<int> data=[1,7,9];return data.Slice(start:1)[0]==7&&data.Slice(length:1,start:1)[0]==7?7:0;", 0);
        yield return Case("named_in_position_then_positional", "int[] data=[1,7,9];return data.AsSpan(start:1,1)[0];");
        yield return Case("narrow_int_arguments", "int[] data=[1,7,9];short start=1;byte length=1;return data.AsSpan(length:length,start:start)[0];");
        yield return Case("range_conditional", "int[] data=[1,7,9];bool choose=true;return data.AsSpan(choose?1..^1:Range.All)[0];");
        yield return Case("index_switch", "int[] data=[1,7,9];int key=1;return data.AsSpan(key switch{1=>^2,_=>Index.Start})[0];");
        yield return Case("user_conversion", "int[] data=[1,7,9];Position at=default;return data.AsSpan(at)[0];", types:"struct Position{public static implicit operator Index(Position value)=>^2;}");
        yield return Case("named_length_snapshot", "int[] data=[1,3,7];int value=1;return data.AsSpan(length:value,start:++value)[0];");
        yield return Case("named_start_snapshot", "int[] data=[1,7,9];int value=1;var view=data.AsSpan(start:value,length:++value);return view.Length==2?view[0]:0;");
        yield return Case("slice_receiver_and_argument_order", "Span<int> data=stackalloc int[]{1,7,9};int trace=0;int result=Data(data,ref trace).Slice(length:Mark(ref trace,2,1),start:Mark(ref trace,3,1))[0];return trace==123?result:0;", 0,
            "static Span<int> Data(Span<int> value,ref int trace){trace=trace*10+1;return value;}static int Mark(ref int trace,int digit,int value){trace=trace*10+digit;return value;}");
        yield return Case("array_receiver_and_argument_order", "int[] data=[1,7,9];int trace=0;int result=Data(ref data,ref trace).AsSpan(length:Mark(ref trace,2,1),start:Mark(ref trace,3,1))[0];return trace==123?result:0;", methods:
            "static ref int[] Data(ref int[] value,ref int trace){trace=trace*10+1;return ref value;}static int Mark(ref int trace,int digit,int value){trace=trace*10+digit;return value;}");
        yield return Case("temporary_array_and_range_once", "int trace=0;int result=Data(ref trace).AsSpan(Window(ref trace))[0];return trace==12?result:0;", methods:
            "static int[] Data(ref int trace){trace=trace*10+1;return [1,7,9];}static Range Window(ref int trace){trace=trace*10+2;return 1..^1;}");
        yield return Case("temporary_array_and_index_once", "int trace=0;int result=Data(ref trace).AsSpan(At(ref trace))[0];return trace==12?result:0;", methods:
            "static int[] Data(ref int trace){trace=trace*10+1;return [1,7];}static Index At(ref int trace){trace=trace*10+2;return ^1;}");
        yield return Case("unrelated_extension", "return 7.AsSpan();", 0, types:"static class More{public static int AsSpan(this int value)=>value;}");
        yield return Case("user_member", "Other value=default;return value.Slice();", 0, types:"struct Other{public int Slice()=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Views_match_csharp_without_new_allocations(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int[] data=[1,7];return data.AsSpan(^3).Length;")]
    [InlineData("int[] data=[1,7];return data.AsSpan(startIndex:-1).Length;")]
    [InlineData("int[] data=[1,7];return data.AsSpan(2..1).Length;")]
    [InlineData("int[] data=[1,7];data.AsSpan(0..3);return 7;")]
    [InlineData("int[] data=[1,7];return data.AsSpan(^3..).Length;")]
    [InlineData("int[] data=[1,7];return data.AsSpan(length:-1,start:0).Length;")]
    [InlineData("Span<int> data=stackalloc int[2];return data.Slice(length:int.MaxValue,start:int.MaxValue).Length;")]
    public void Invalid_offsets_panic_even_when_unused(string body)
    {
        var source = Source(body);
        var failure = Assert.Throws<TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<ArgumentOutOfRangeException>(failure.InnerException);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int[] data=[1,7];return data.AsSpan(start:-1,length:Fail()).Length;")]
    [InlineData("int[] data=[1,7];return data.AsSpan(length:-1,start:Fail()).Length;")]
    [InlineData("Span<int> data=stackalloc int[2];return data.Slice(length:-1,start:Fail()).Length;")]
    public void All_arguments_run_before_range_validation(string body)
    {
        var source = Source(body, "static int Fail(){int zero=0;return 1/zero;}");
        var failure = Assert.Throws<TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<DivideByZeroException>(failure.InnerException);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("除数为零", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [Theory]
    [InlineData("int[] data=[1,7];return data.AsSpan(startIndex:1,length:1).Length;", "", "SHP3013")]
    [InlineData("int[] data=[1,7];return data.AsSpan(length:1,0).Length;", "", "SHP3013")]
    [InlineData("int[] data=[1,7];return data.AsSpan(start:0,start:1).Length;", "", "SHP3013")]
    [InlineData("int[] data=[1,7];return data.AsSpan(ref data[0]).Length;", "", "SHP3013")]
    [InlineData("Span<int> data=stackalloc int[2];return data.Slice(^1).Length;", "", "SHP1004")]
    [InlineData("Span<int> data=stackalloc int[2];return data.Slice(0..1).Length;", "", "SHP1004")]
    [InlineData("int[] data=[1,7];ReadOnlySpan<int> view=data.AsSpan(1..);view[0]=9;return 0;", "", "SHP3006")]
    [InlineData("int[] data=[1,7];var view=data.AsSpan(1..);data=[9];return view[0];", "", "OWN2002")]
    [InlineData("int[] data=[1,7];var view=data.AsSpan(^1);data[0]=9;return view[0];", "", "OWN2002")]
    [InlineData("int[] data=[1,7];var view=data.AsSpan(Change(ref data));return 0;", "static Range Change(ref int[] data){data=[9];return ..;}", "OWN2002")]
    [InlineData("int[] data=[1,7];var view=data.AsSpan(Change(ref data));return 0;", "static Index Change(ref int[] data){data=[9];return ^1;}", "OWN2002")]
    [InlineData("int[] data=[1,7];return data.AsSpan(length:Change(ref data),start:0).Length;", "static int Change(ref int[] data){data=[9];return 1;}", "OWN2002")]
    [InlineData("return 0;", "static Span<int> Bad(){int[] data=[1,7];return data.AsSpan(1..);}", "SHP3010")]
    [InlineData("return 0;", "static Span<int> Bad(in int[] data)=>data.AsSpan(^1);", "SHP3006")]
    [InlineData("var view=Make().AsSpan(1..);return view[0];", "static int[] Make()=>[1,7];", "SHP3013")]
    public void Names_permissions_and_lifetimes_remain_checked(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory] [InlineData("default")] [InlineData("new()")] [InlineData("new(1)")]
    public void Untyped_single_arguments_keep_overload_ambiguity(string argument)
    {
        var source = Source("int[] data=[1,7];return data.AsSpan(" + argument + ").Length;");
        var reference = CSharpCompilation.Create("ViewAmbiguity", [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Id == "CS0121");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3063");
    }

    [Theory] [InlineData("Index", "startIndex")] [InlineData("Range", "range")]
    public void Same_named_source_types_do_not_gain_builtin_position_representation(string type, string parameter)
    {
        var source = "namespace System{public struct " + type + "{public int Value;}}static class Program{static int Main(){int[] data=[1,7];System."
            + type + " position=default;return data.AsSpan(" + parameter + ":position).Length;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Range_access_does_not_become_a_legal_statement()
    {
        var compilation = FrontendTests.Compile(Source("Span<int> data=stackalloc int[2];data[0..1];return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP1004");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_views_keep_writes_order_and_generic_borrowed_returns(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("""
            int[] data=[1,3,9];int value=1;
            {var view=data.AsSpan(length:value,start:++value);if(view[0]!=9)return 1;}
            {var view=Cut<int>(ref data,1..^1);view[0]=7;}
            if(data[1]!=7||data.AsSpan(^0).Length!=0)return 2;
            Span<int> stack=stackalloc int[]{1,3,9};
            {var view=stack.Slice(length:1,start:1);view[0]=7;}
            int trace=0;int answer=Data(ref data,ref trace).AsSpan(length:Mark(ref trace,2,1),start:Mark(ref trace,3,1))[0];
            return stack[1]==7&&trace==123&&data.AsSpan(^2)[0]==7?answer:0;
            """, "static Span<T> Cut<T>(ref T[] data,Range range)=>data.AsSpan(range);static ref int[] Data(ref int[] data,ref int trace){trace=trace*10+1;return ref data;}static int Mark(ref int trace,int digit,int value){trace=trace*10+digit;return value;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "sequence-views.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory] [InlineData("0..3")] [InlineData("^3")]
    public async Task Native_unused_invalid_views_keep_release_guards(string argument)
    {
        var compilation = FrontendTests.Compile(Source("int[] data=[1,7];data.AsSpan(" + argument + ");return 7;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "invalid-view.exe"), true);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
