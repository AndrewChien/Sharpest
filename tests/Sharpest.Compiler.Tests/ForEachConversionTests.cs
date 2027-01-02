using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class ForEachConversionTests
{
    private const string Types = """
        using System;
        using System.Collections.Generic;
        struct Numbers{public int Count;public readonly Cursor GetEnumerator()=>new Cursor{Count=Count};}
        struct Cursor{public int Count;int next;public bool MoveNext(){if(next>=Count)return false;next++;return true;}public readonly int Current=>next;}
        struct N{public int Value;public static implicit operator N(int value)=>new(){Value=value};public static explicit operator int(N value)=>value.Value;}
        class Leaf{public int Value;public static explicit operator int(in Leaf value)=>value.Value;}
        """;
    private static string Source(string body, string methods = "", string types = "") =>
        Types + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int expected, int allocations = 1, string methods = "", string types = "") =>
        [name, Source(body, methods, types), expected, allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("array_widen", "int[] data={1,2,3};long sum=0;foreach(long value in data)sum+=value;return (int)sum;", 6);
        yield return Case("list_narrow", "List<int> data=new(2){257,258};int sum=0;foreach(byte value in data)sum+=value;return sum;", 3);
        yield return Case("span_widen", "ReadOnlySpan<byte> data=stackalloc byte[]{1,2,3};long sum=0;foreach(long value in data)sum+=value;return (int)sum;", 6, 0);
        yield return Case("float_to_integer", "double[] data={3.9,4.8};int sum=0;foreach(int value in data)sum+=value;return sum;", 7);
        yield return Case("signed_to_unsigned", "int[] data={-1};foreach(uint value in data)return value==uint.MaxValue?7:0;return 0;", 7);
        yield return Case("enum", "int[] data={1,2};int sum=0;foreach(Kind value in data)sum+=(int)value;return sum;", 3, types:"enum Kind{One=1,Two=2}");
        yield return Case("nullable_widen", "int?[] data={1,null,2};long sum=0;foreach(long? value in data)if(value.HasValue)sum+=value.Value;return (int)sum;", 3);
        yield return Case("nullable_unwrap", "int?[] data={257,258};int sum=0;foreach(byte value in data)sum+=value;return sum;", 3);
        yield return Case("nullable_lift", "int[] data={1,2};long sum=0;foreach(long? value in data)sum+=value.Value;return (int)sum;", 3);
        yield return Case("tuple_value", "(int A,int B)[] data={(1,2),(3,4)};long sum=0;foreach((long Left,long Right) pair in data)sum+=pair.Left+pair.Right;return (int)sum;", 10);
        yield return Case("pattern_value", "long sum=0;foreach(long value in new Numbers{Count=3})sum+=value;return (int)sum;", 6, 0);
        yield return Case("user_target", "int[] data={1,2,3};int sum=0;foreach(N value in data)sum+=value.Value;return sum;", 6);
        yield return Case("user_source", "N[] data={new(){Value=3},new(){Value=4}};int sum=0;foreach(int value in data)sum+=value;return sum;", 7);
        yield return Case("user_lifted", "N?[] data={new N(){Value=3},null,new N(){Value=4}};int sum=0;foreach(int? value in data)if(value.HasValue)sum+=value.Value;return sum;", 7);
        yield return Case("borrow_owned_in", "Leaf[] data={new(){Value=3},new(){Value=4}};int sum=0;foreach(int value in data)sum+=value;return sum+data.Length;", 9, 3);
        yield return Case("owned_output", "int[] data={3,4};int sum=0;foreach(Made value in data)sum+=value.Value;return sum;", 7, 3, types:"class Made{public int Value;public static explicit operator Made(int value)=>new(){Value=value};}");
        yield return Case("generic_interface", "N2[] data={new(){Value=3},new(){Value=4}};return Read(data);", 7,
            methods:"static int Read<T>(T[] data)where T:unmanaged,I<T>{int sum=0;foreach(int value in data)sum+=value;return sum;}",
            types:"interface I<T>where T:I<T>{static abstract explicit operator int(T value);}struct N2:I<N2>{public int Value;public static explicit operator int(N2 value)=>value.Value;}");
        yield return Case("frozen_identity", "Box<int>[] data={new(){Value=7}};return Read(data);", 8,
            methods:"static int Read<V>(Box<V>[] data){int sum=0;foreach(Box<int> value in data)sum+=value.Value;return sum;}",
            types:"struct Box<T>{public int Value;public static explicit operator Box<int>(Box<T> value)=>new(){Value=value.Value+1};}");
        yield return Case("source_and_element_sites", "int sum=0;foreach(N value in (Numbers)new Input())sum+=value.Value;return sum;", 6, 0,
            types:"struct Input{public static explicit operator Numbers(Input value)=>new Numbers{Count=3};}");
        yield return Case("source_checked_context_is_separate", "unchecked{foreach(byte value in checked(new int[]{257}))return value;}return 0;", 1);
        yield return Case("checked_user_operator", "checked{int sum=0;foreach(CheckedN value in new int[]{1,2})sum+=value.Value;return sum;}", 23,
            types:"struct CheckedN{public int Value;public static explicit operator CheckedN(int value)=>new(){Value=value};public static explicit operator checked CheckedN(int value)=>new(){Value=value+10};}");
        yield return Case("array_element_to_view", "int[][] data={new int[]{3},new int[]{4}};int sum=0;foreach(ReadOnlySpan<int> value in data)sum+=value[0];return sum;", 7, 3);
        yield return Case("borrowed_conversion_result", "Buffer[] data={new(){Data=new int[]{3}},new(){Data=new int[]{4}}};int sum=0;foreach(ReadOnlySpan<int> value in data)sum+=value[0];return sum;", 7, 3,
            types:"struct Buffer{public int[] Data;public static implicit operator ReadOnlySpan<int>(in Buffer value)=>value.Data;}");
        yield return Case("span_current_to_readonly", "Views source=new(){Data=new int[]{3,4}};int sum=0;foreach(ReadOnlySpan<int> value in source)sum+=value[0];return sum;", 7,
            types:"struct Views{public int[] Data;public ViewCursor GetEnumerator(){var moved=Data;Data=new int[0];return new ViewCursor{Data=moved};}}struct ViewCursor{public int[] Data;int next;public bool MoveNext(){if(next>=Data.Length)return false;next++;return true;}public Span<int> Current=>Data.AsSpan(next-1,1);}");
        yield return Case("continue_break", "int[] data={257,258,259};int sum=0;foreach(byte value in data){if(value==1)continue;sum+=value;break;}data[0]=9;return sum+data[0];", 11);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Value_conversions_match_csharp_and_keep_resources(string name, string source, int expected, int allocations)
    {
        _ = name;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, languageVersion:LanguageVersion.CSharp13));
        Check(source, expected, allocations);
    }

    [Fact]
    public void A_type_alias_in_the_header_is_not_a_local_constant_expression()
    {
        var source = "using Small=byte;" + Source("const int Small=7;checked{foreach(Small value in new int[]{257})return value;}return 0;");
        Assert.IsType<OverflowException>(Assert.Throws<System.Reflection.TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source)).InnerException);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
    }

    [Theory]
    [InlineData("checked{foreach(byte value in unchecked(new int[]{257}))return value;}return 0;")]
    [InlineData("int?[] data={null};foreach(int value in data)return value;return 0;")]
    public void Runtime_conversion_failures_happen_before_the_body(string body)
    {
        Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(Source(body)));
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
    }

    [Fact]
    public void Owning_current_may_be_consumed_by_the_conversion_once()
    {
        var source = Source("int sum=0;foreach(int value in new Numbers{Count=3})sum+=value;return sum;")
            .Replace("public readonly int Current=>next;", "public Leaf Current=>new Leaf{Value=next};")
            .Replace("operator int(in Leaf value)", "operator int(Leaf value)");
        Assert.Equal(6, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, 6, 3);
    }

    [Fact]
    public void Reference_current_is_read_once_before_converting_the_snapshot()
    {
        const string types = "struct RefValues{public int[] Data;public RefCursor GetEnumerator(){var moved=Data;Data=new int[0];return new RefCursor{Data=moved};}}struct RefCursor{public int[] Data;int next;int reads;public bool MoveNext(){if(next>=Data.Length)return false;next++;return true;}public ref int Current=>ref Data[reads++];}";
        var source = Source("RefValues source=new(){Data=new int[]{3,4}};long sum=0;foreach(long value in source)sum+=value;return (int)sum;", types:types);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, 7, 1);
    }

    [Theory]
    [InlineData("int[] data={1};foreach(bool value in data){}return 0;", "SHP1004")]
    [InlineData("int[] data={1};foreach(ref long value in data.AsSpan()){}return 0;", "SHP1004")]
    [InlineData("int[] data={1};foreach(ref readonly long value in data.AsSpan()){}return 0;", "SHP1004")]
    [InlineData("int[] data={1};foreach(long value in data)value++;return 0;", "SHP3006")]
    public void Invalid_conversions_and_reference_headers_remain_rejected(string body, string code)
        => Reject(Source(body), code);

    [Fact]
    public void Borrowed_owned_elements_cannot_be_consumed_by_a_value_conversion()
    {
        var source = Source("Leaf[] data={new(){Value=7}};foreach(int value in data)return value;return 0;")
            .Replace("operator int(in Leaf value)", "operator int(Leaf value)");
        Reject(source, "SHP3014");
    }

    [Fact]
    public void Consuming_iteration_can_move_owned_elements_into_a_conversion()
    {
        var source = Source("Leaf[] data={new(){Value=3},new(){Value=4}};int sum=0;foreach(int value in data.IntoIter())sum+=value;return sum;")
            .Replace("operator int(in Leaf value)", "operator int(Leaf value)");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, IterationCases.CSharpAdapter));
        Check(source, 7, 3);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Converted_borrowed_aggregate_results_keep_the_original_lifetime(bool localSource)
    {
        const string types = "readonly ref struct Row{public readonly ReadOnlySpan<int> Data;public Row(ReadOnlySpan<int> data){Data=data;}public static implicit operator ReadOnlySpan<int>(Row value)=>value.Data;}ref struct Rows{readonly ReadOnlySpan<int> data;int next;public Rows(ReadOnlySpan<int> input){data=input;next=0;}public readonly Rows GetEnumerator()=>this;public bool MoveNext(){next++;return next==1;}public readonly Row Current=>new Row(data);}";
        var method = localSource
            ? "static ReadOnlySpan<int> Read(){int[] data={7};foreach(ReadOnlySpan<int> value in new Rows(data))return value;return ReadOnlySpan<int>.Empty;}"
            : "static ReadOnlySpan<int> Read(ReadOnlySpan<int> data){foreach(ReadOnlySpan<int> value in new Rows(data))return value;return ReadOnlySpan<int>.Empty;}";
        var source = Source(localSource ? "return 0;" : "int[] data={7};ReadOnlySpan<int> value=Read(data);return value[0];", method, types);
        if (localSource) Reject(source, "SHP3010");
        else
        {
            Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
            Check(source, 7, 1);
        }
    }

    [Theory]
    [InlineData("", "static void Bad<T>(T[] data){foreach(int value in data){}}", "SHP1004")]
    [InlineData("struct A{public static explicit operator B(A value)=>new();}struct B{public static explicit operator B(A value)=>new();}", "static void Bad(A[] data){foreach(B value in data){}}", "SHP3066")]
    public void Unused_bodies_require_an_available_unambiguous_conversion(string types, string methods, string code)
        => Reject(Source("return 0;", methods, types), code);

    [WindowsTheory] [InlineData(true)]
    public async Task Native_conversions_keep_source_width_and_owned_results(bool optimize)
    {
        const string types = "class Made{public int Value;public static explicit operator Made(int value)=>new(){Value=value};}";
        var source = Source("int[] data={257,258};int sum=0;foreach(byte value in data)sum+=value;long wide=0;foreach(long value in data)wide+=value;foreach(Made value in new int[]{3,4})sum+=value.Value;Console.Write(sum);Console.Write(wide);return 0;", types:types);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "foreach-conversion.exe"), optimize:optimize);
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("10515", result.StandardOutput);
    }

    private static void Check(string source, int expected, int allocations)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
