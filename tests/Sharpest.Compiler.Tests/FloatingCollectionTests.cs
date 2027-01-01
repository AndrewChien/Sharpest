using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FloatingCollectionTests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{" + members +
        "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["nan_index", "double[] data=[1,-double.NaN,3,double.NaN];return data.AsSpan().IndexOf(double.NaN)==1?7:1;", "", ""];
        yield return ["float_nan_index", "float[] data=[1,-float.NaN,3];ReadOnlySpan<float> view=data;return view.IndexOf(float.NaN)==1?7:1;", "", ""];
        yield return ["zero", "float[] data=[1,-0f,0f];return data.AsSpan().IndexOf(0f)==1&&data.AsSpan().IndexOf(-0f)==1?7:1;", "", ""];
        yield return ["any_nan", "double[] data=[1,-double.NaN,3];return data.AsSpan().IndexOfAny(3,double.NaN)==1?7:1;", "", ""];
        yield return ["any_zero", "double[] data=[1,-0.0,3];return data.AsSpan().IndexOfAny(3,0)==1?7:1;", "", ""];
        yield return ["slice", "double[] data=[double.NaN,1,2,-double.NaN];ReadOnlySpan<double> view=data;return view[1..3].IndexOf(double.NaN)==-1&&view[1..].IndexOf(double.NaN)==2?7:1;", "", ""];
        yield return ["empty", "return ReadOnlySpan<float>.Empty.IndexOf(float.NaN)==-1&&ReadOnlySpan<double>.Empty.IndexOfAny(0,double.NaN)==-1?7:1;", "", ""];
        yield return ["infinity_subnormal", "double[] data=[double.NegativeInfinity,double.Epsilon,double.PositiveInfinity];return data.AsSpan().IndexOf(double.PositiveInfinity)==2&&data.AsSpan().IndexOf(double.Epsilon)==1&&data.AsSpan().IndexOf(0)==-1?7:1;", "", ""];
        yield return ["implicit_value", "double[] data=[1,2.5];float item=2.5f;return data.AsSpan().IndexOf(item)==1?7:1;", "", ""];
        yield return ["equal_nan_zero", "double[] left=[double.NaN,-0.0,double.Epsilon],right=[-double.NaN,0.0,double.Epsilon];return left.AsSpan().SequenceEqual(right)?7:1;", "", ""];
        yield return ["equal_float", "float[] left=[float.NaN,-0f,float.PositiveInfinity],right=[-float.NaN,0f,float.PositiveInfinity];ReadOnlySpan<float> view=left;return view.SequenceEqual(right)?7:1;", "", ""];
        yield return ["not_equal_nan_number", "double[] a=[double.NaN],b=[1.0];return !a.AsSpan().SequenceEqual(b)&&!b.AsSpan().SequenceEqual(a)?7:1;", "", ""];
        yield return ["not_equal_length", "float[] a=[float.NaN],b=[float.NaN,0f];return !a.AsSpan().SequenceEqual(b)&&!b.AsSpan().SequenceEqual(a)?7:1;", "", ""];
        yield return ["empty_equal", "return ReadOnlySpan<float>.Empty.SequenceEqual(ReadOnlySpan<float>.Empty)?7:1;", "", ""];
        yield return ["equal_slice", "double[] a=[1,double.NaN,-0.0,9],b=[8,-double.NaN,0.0,2];return a.AsSpan(1,2).SequenceEqual(b.AsSpan(1,2))?7:1;", "", ""];
        yield return ["stack", "Span<float> a=stackalloc float[]{float.NaN,-0f,2};ReadOnlySpan<float> b=[-float.NaN,0f,2];return a.SequenceEqual(b)&&a.IndexOf(float.NaN)==0?7:1;", "", ""];
        yield return ["list", "List<double> data=new(9){1,-double.NaN,-0.0,double.NaN};return data.IndexOf(double.NaN)==1&&data.Contains(0)&&data.Remove(double.NaN)&&data.Count==3&&data.IndexOf(double.NaN)==2&&data.Capacity==9?7:1;", "", ""];
        yield return ["list_zero", "List<float> data=new(8){-0f,1,0f};return data.Remove(0f)&&data.Count==2&&data[0]==1&&data.IndexOf(-0f)==1?7:1;", "", ""];
        yield return ["list_prefix", "List<double> data=new(8){double.NaN,2};data.Clear();data.Add(3);return !data.Contains(double.NaN)&&data.IndexOf(0)==-1&&!data.Remove(double.NaN)&&data.Count==1?7:1;", "", ""];
        yield return ["list_removed_tail", "List<float> data=new(8){1,float.NaN};data.RemoveAt(1);return !data.Contains(float.NaN)&&!data.Remove(float.NaN)?7:1;", "", ""];
        yield return ["readonly_list", "List<double> data=new(){double.NaN};return Query(in data);", "static int Query(in List<double> data)=>data.Contains(double.NaN)&&data.IndexOf(double.NaN)==0?7:1;", ""];
        yield return ["remove_self_read", "List<double> data=new(3){double.NaN,2};return data.Remove(data[0])&&data.Count==1&&data[0]==2?7:1;", "", ""];
        yield return ["named_order", "int trace=0;float[] data=[2f];int found=data.AsSpan().IndexOfAny(value1:Next(ref trace,1),value0:Next(ref trace,2));return found==0&&trace==12?7:1;", "static float Next(ref int trace,int n){trace=trace*10+n;return n;}", ""];
        yield return ["empty_order", "int calls=0;int found=ReadOnlySpan<double>.Empty.IndexOfAny(Next(ref calls),Next(ref calls));return found==-1&&calls==2?7:1;", "static double Next(ref int calls){calls++;return double.NaN;}", ""];
        yield return ["list_empty_order", "int calls=0;List<float> data=new();bool removed=data.Remove(Next(ref calls));return !removed&&calls==1?7:1;", "static float Next(ref int calls){calls++;return float.NaN;}", ""];
        yield return ["temporary", "return Make().Contains(double.NaN)?7:1;", "static List<double> Make()=>new(){-double.NaN};", ""];
        yield return ["generic_owner", "Query<bool> query=default;List<float> data=new(){float.NaN};return query.Has(in data)?7:1;", "", "struct Query<T>{public readonly bool Has(in List<float> data)=>data.Contains(float.NaN);}"];
        yield return ["mixed_widths", "int[] a=[7];float[] b=[float.NaN];long[] c=[long.MaxValue];double[] d=[double.NaN];return a.AsSpan().IndexOf(7)==0&&b.AsSpan().IndexOf(float.NaN)==0&&c.AsSpan().IndexOf(long.MaxValue)==0&&d.AsSpan().IndexOf(double.NaN)==0?7:1;", "", ""];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Floating_collection_values_and_resources_match_csharp(string name, string body, string members, string types)
    {
        _ = name;
        var source = Source(body, members, types);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("float[] a=[1f];return a.AsSpan().IndexOf(1.0);", "SHP1004")]
    [InlineData("float[] a=[1f];double[] b=[1.0];return a.AsSpan().SequenceEqual(b)?7:1;", "SHP1004")]
    [InlineData("List<float> a=new();a.Remove(double.NaN);return 0;", "SHP1004")]
    [InlineData("float[] a=[1f];return a.AsSpan().IndexOf(true);", "SHP1004")]
    [InlineData("double[] a=[1.0];return a.AsSpan().IndexOfAny(1);", "SHP3045")]
    [InlineData("double[] a=[1.0];return a.AsSpan().IndexOf<double>(1);", "SHP3045")]
    [InlineData("double[] a=[1.0];return a.AsSpan().SequenceEqual(other:ref a)?1:0;", "SHP3037")]
    [InlineData("List<double> a=new();ref readonly List<double> r=ref a;return r.Remove(1)?1:0;", "SHP3006")]
    [InlineData("List<double> a=new(){1};ref double r=ref a[0];a.Remove(double.NaN);return (int)r;", "OWN2002")]
    [InlineData("List<double> a=new(){1};return a.Contains(Change(ref a))?7:1;", "OWN2002")]
    [InlineData("List<double> a=new(){1};return a.Remove(Change(ref a))?7:1;", "OWN2002")]
    [InlineData("double[] a=[1.0];ReadOnlySpan<double> view=a;return view.IndexOf(Replace(ref a));", "OWN2002")]
    [InlineData("double[] a=[1.0];ReadOnlySpan<double> view=a;return view.SequenceEqual(ReplaceArray(ref a))?7:1;", "OWN2002")]
    public void Floating_collection_types_and_borrow_contracts_are_checked(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body,
            "static double Change(ref List<double> a){a.Clear();return double.NaN;}static double Replace(ref double[] a){a=[2.0];return 1;}static double[] ReplaceArray(ref double[] a){a=[2.0];return [1.0];}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    private static string BoundarySource(string type) => Source($$"""
        for(int length=0;length<=9;length++){
            {{type}}[] left=new {{type}}[length+2],right=new {{type}}[length+2];
            left[0]=99;right[0]=98;left[length+1]=99;right[length+1]=98;
            Span<{{type}}> a=left.AsSpan(1,length);Span<{{type}}> b=right.AsSpan(1,length);
            for(int i=0;i<length;i++){a[i]=i%2==0?{{type}}.NaN:-0.0{{(type == "float" ? "f" : "d")}};b[i]=i%2==0?-{{type}}.NaN:0;}
            if(!a.SequenceEqual(b)||a.IndexOf(99)!=-1||a.IndexOfAny(98,99)!=-1)return 1;
            for(int hit=0;hit<length;hit++){
                {{type}} saved=b[hit];b[hit]=7;
                if(a.SequenceEqual(b)||b.IndexOf(7)!=hit||b.IndexOfAny(8,7)!=hit)return 2;
                b[hit]=saved;
            }
            if(length>0&&(a.IndexOf({{type}}.NaN)!=0||a.IndexOf(0)!=(length>1?1:-1)))return 3;
        }
        return 7;
        """);

    [Theory]
    [InlineData("float")]
    [InlineData("double")]
    public void Short_lengths_offsets_vector_lanes_and_tails_match_csharp(string type)
    {
        var source = BoundarySource(type);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Floating_helpers_are_typed_and_do_not_use_bytewise_sequence_comparison()
    {
        var compilation = FrontendTests.Compile(Source("float[] a=[float.NaN];double[] b=[double.NaN];ReadOnlySpan<float> x=a;ReadOnlySpan<double> y=b;return x.IndexOf(float.NaN)+y.IndexOf(double.NaN)+(x.SequenceEqual(x)&&y.SequenceEqual(y)?7:1);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        Assert.Contains("@sharpest_index_of_any_float", ir);
        Assert.Contains("@sharpest_index_of_any_double", ir);
        Assert.Contains("@sharpest_sequence_equal_float", ir);
        Assert.Contains("@sharpest_sequence_equal_double", ir);
        Assert.Contains("fcmp oeq <4 x float>", ir);
        Assert.Contains("fcmp uno <2 x double>", ir);
        Assert.DoesNotContain("@memcmp", ir);
        Assert.DoesNotContain("fcmp fast", ir);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Default_equality_accepts_distinct_nan_payloads_and_signed_zeros(bool single)
    {
        var type = single ? TypeSymbol.Float : TypeSymbol.Double;
        long infinity = single ? 0x7f800000L : 0x7ff0000000000000L;
        long sign = single ? 0x80000000L : long.MinValue;
        Assert.True(NumericTypes.ValueEquals(infinity + 1, (infinity + 17) | sign, type));
        Assert.True(NumericTypes.ValueEquals(0, sign, type));
        Assert.False(NumericTypes.ValueEquals(infinity, infinity | sign, type));
        Assert.False(NumericTypes.ValueEquals(infinity + 1, 0, type));
        Assert.False(NumericTypes.ValueEquals(1, 0, type));
    }

    [WindowsTheory]
    [InlineData("float")]
    [InlineData("double")]
    public async Task Native_floating_search_and_sequences_respect_logical_bounds(string type)
    {
        var compilation = FrontendTests.Compile(BoundarySource(type));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, type + ".exe"), optimize: true);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_floating_lists_remove_first_nan_or_zero_without_reallocating(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("List<float> a=new(9){1,-float.NaN,0f,float.NaN};List<double> b=new(9){1,-double.NaN,-0.0,double.NaN};int[] c=[7];long[] d=[long.MaxValue];return a.IndexOf(float.NaN)==1&&a.Contains(-0f)&&a.Remove(float.NaN)&&a.IndexOf(float.NaN)==2&&a.Remove(-0f)&&a.Count==2&&a.Capacity==9&&b.Remove(double.NaN)&&b.IndexOf(double.NaN)==2&&b.Contains(0)&&b.Remove(0)&&b.Count==2&&b.Capacity==9&&c.AsSpan().IndexOf(7)==0&&d.AsSpan().IndexOf(long.MaxValue)==0?7:1;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "lists.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
