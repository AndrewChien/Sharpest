using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ParamsTests
{
    private const string Sum = "static int Sum(params int[] values){int result=0;foreach(int value in values)result+=value;return result;}";
    private static string Source(string body, string members = Sum, string declarations = "") =>
        "using System;" + declarations + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Shared()
    {
        yield return ["expanded", Source("return Sum(1,2,4);"), 1];
        yield return ["empty", Source("return Sum();"), 0];
        yield return ["normal", Source("int[] values=[1,2,4];return Sum(values);"), 1];
        yield return ["named_array", Source("return Sum(values:[1,2,4]);"), 1];
        yield return ["collection", Source("return Sum([1,2,4]);"), 1];
        yield return ["collection_order", Source("int trace=0;int result=Sum([Next(ref trace,1),Next(ref trace,2)]);return trace+result;", Sum+"static int Next(ref int trace,int n){trace=trace*10+n;return n;}"), 1];
        yield return ["collection_empty", Source("return Sum([]);"), 0];
        yield return ["collection_spread", Source("int[] source=[1,2];return Sum([..source,4]);"), 2];
        yield return ["jagged_collection_normal", Source("return Read([[3],[4]]);", "static int Read(params int[][] values)=>values[0][0]+values[1][0];"), 3];
        yield return ["jagged_empty_normal", Source("return Read([]);", "static int Read(params int[][] values)=>values.Length;"), 0];
        yield return ["jagged_collection_expanded", Source("return Read([3],[4]);", "static int Read(params int[][] values)=>values[0][0]+values[1][0];"), 3];
        yield return ["generic_collection_numeric", Source("return (int)First([7,1L]);", "static T First<T>(params T[] values)where T:unmanaged=>values[0];"), 1];
        yield return ["constructor_collection", Source("Box value=new([3,4]);return value.Value;", "", "struct Box{public int Value;public Box(params int[] values){Value=values[0]+values[1];}}"), 1];
        yield return ["ref_prefix", Source("int result=3;Read(ref result,1,3);return result;", "static void Read(ref int result,params int[] values){foreach(int value in values)result+=value;}"), 1];
        yield return ["in_prefix", Source("int start=3;return Read(in start,1,3);", "static int Read(in int start,params int[] values){int result=start;foreach(int value in values)result+=value;return result;}"), 1];
        yield return ["open_array_forward", Source("return Forward(7);", "static T Forward<T>(T value)where T:unmanaged=>First([value,value]);static T First<T>(params T[] values)where T:unmanaged=>values[0];"), 1];
        yield return ["delegate_static_contract", Source("Read read=First;return read(7,1);", "static int First(int[] values)=>values[0];", "delegate int Read(params int[] values);"), 1];
        yield return ["interface_normal_contract", Source("Reader reader=new();return Forward(in reader);", "static int Forward<T>(in T reader)where T:I=>reader.Read([3,4]);", "interface I{[Sharpest.CompilerServices.ReadOnlyReceiver]int Read(int[] data);}struct Reader:I{public readonly int Read(params int[] values)=>values[0]+values[1];}"), 1];
        yield return ["optional_empty", Source("return Sum();", "static int Sum(int start=7,params int[] values)=>start+values.Length;"), 0];
        yield return ["optional_expanded", Source("return Sum(4,1,2,3);", "static int Sum(int start=7,params int[] values)=>start+values.Length;"), 1];
        yield return ["named_fixed", Source("return Sum(start:4,1,2,3);", "static int Sum(int start,params int[] values)=>start+values.Length;"), 1];
        yield return ["named_reordered", Source("int trace=0;int result=Read(values:Array(ref trace),start:Next(ref trace));return result+trace;", "static int Read(int start,params int[] values)=>start+values[0];static int Next(ref int trace){trace=trace*10+2;return 3;}static int[] Array(ref int trace){trace=trace*10+1;return [4];}"), 1];
        yield return ["single_evaluation", Source("int trace=0;int result=Sum(Next(ref trace,1),Next(ref trace,2),Next(ref trace,3));return result+trace;", Sum+"static int Next(ref int trace,int n){trace=trace*10+n;return n;}"), 1];
        yield return ["normal_over_expanded", Source("return Read(7);", "static int Read(int value)=>value;static int Read(params int[] values)=>1;"), 0];
        yield return ["array_normal_over_generic", Source("return Read(new int[]{7});", "static int Read<T>(T value)=>1;static int Read(params int[] values)=>values[0];"), 1];
        yield return ["generic_vs_expanded", Source("return Read(7);", "static int Read<T>(T value)=>1;static int Read(int value,params int[] rest)=>2;"), 0];
        yield return ["more_fixed", Source("return Read(7,1);", "static int Read(params int[] values)=>1;static int Read(int first,params int[] values)=>2;"), 1];
        yield return ["element_conversions", Source("return Read(7,1);", "static int Read(params long[] values)=>1;static int Read(params int[] values)=>2;"), 1];
        yield return ["generic_numeric", Source("return (int)First(7,1L);", "static T First<T>(params T[] values)where T:unmanaged=>values[0];"), 1];
        yield return ["generic_normal", Source("return First(new int[]{7});", "static T First<T>(params T[] values)where T:unmanaged=>values[0];"), 1];
        yield return ["generic_explicit_empty", Source("return Size<int>();", "static int Size<T>(params T[] values)=>values.Length;"), 0];
        yield return ["generic_callback", Source("return Apply(x=>x+3,4,0);", "static T Apply<T>(Func<T,T> f,params T[] values)where T:unmanaged=>f(values[0]);"), 1];
        yield return ["local", Source("static int Read(params int[] values)=>values[0];return Read(7,1);", ""), 1];
        yield return ["generic_local", Source("static T Read<T>(params T[] values)where T:unmanaged=>values[0];return Read(7,1);", ""), 1];
        yield return ["instance", Source("Reader reader=new();return reader.Read(7,1);", "", "struct Reader{public readonly int Read(params int[] values)=>values[0];}"), 1];
        yield return ["generic_owner", Source("Reader<int> reader=new();return reader.Read(7,1);", "", "struct Reader<T>where T:unmanaged{public readonly T Read(params T[] values)=>values[0];}"), 1];
        yield return ["extension", Source("return (4).Add(1,2);", "", "static class Extensions{public static int Add(this int start,params int[] values){foreach(int value in values)start+=value;return start;}}"), 1];
        yield return ["class_constructor", Source("Box value=new(1,2,4);return value.Value;", "", "class Box{public int Value;public Box(params int[] values){foreach(int value in values)Value+=value;}}"), 2];
        yield return ["empty_class_constructor", Source("Box value=new();return value.Value;", "", "class Box{public int Value;public Box(params int[] values){Value=values.Length;}}"), 1];
        yield return ["struct_constructor", Source("Box value=new(1,2,4);return value.Value;", "", "struct Box{public int Value;public Box(params int[] values){Value=0;foreach(int value in values)Value+=value;}}"), 1];
        yield return ["struct_zero_default", Source("Box value=new();return value.Value;", "", "struct Box{public int Value;public Box(params int[] values){Value=99;}}"), 0];
        yield return ["constructor_chain", Source("Box value=new();return value.Value;", "", "class Box{public int Value;public Box():this(7){}public Box(params int[] values){Value=values[0];}}"), 2];
        yield return ["user_delegate", Source("Read read=Sum;return read(1,2,4);", Sum, "delegate int Read(params int[] values);"), 1];
        yield return ["delegate_lambda", Source("Read read=values=>Sum(values);return read.Invoke(1,2,4);", Sum, "delegate int Read(params int[] values);"), 1];
        yield return ["generic_delegate", Source("Read<int> read=Sum;return read(1,2,4);", Sum, "delegate int Read<T>(params T[] values);"), 1];
        yield return ["natural_method", Source("var read=Sum;return read(1,2,4);"), 1];
        yield return ["natural_lambda", Source("var read=(params int[] values)=>Sum(values);return read(1,2,4);"), 1];
        yield return ["natural_optional_lambda", Source("var read=(int start=7,params int[] values)=>start+values.Length;return read();", ""), 0];
        yield return ["func_array_signature", Source("Func<int[],int> read=(params int[] values)=>Sum(values);return read([1,2,4]);"), 1];
        yield return ["return_array", Source("int[] values=Pack(1,2,4);return values[2];", "static int[] Pack(params int[] values)=>values;"), 1];
        yield return ["owned_elements", Source("return Read(new Box{Value=3},new Box{Value=4});", "static int Read(params Box[] values)=>values[0].Value+values[1].Value;", "class Box{public int Value;}"), 3];
        yield return ["jagged", Source("return Read(new int[]{3},new int[]{4});", "static int Read(params int[][] values)=>values[0][0]+values[1][0];"), 3];
        yield return ["out_prefix", Source("Read(out int result,1,2,4);return result;", "static void Read(out int result,params int[] values){result=0;foreach(int value in values)result+=value;}"), 1];
        yield return ["out_in_elements", Source("return Sum(Next(out int value),value);", Sum+"static int Next(out int value){value=4;return 3;}"), 1];
        yield return ["open_forward", Source("return Forward(7);", "static T Forward<T>(T value)where T:unmanaged=>First(value,value);static T First<T>(params T[] values)where T:unmanaged=>values[0];"), 1];
        yield return ["interface_contract", Source("Reader reader=new();return Forward(in reader);", "static int Forward<T>(in T reader)where T:I=>reader.Read(1,2,4);", "interface I{[Sharpest.CompilerServices.ReadOnlyReceiver]int Read(params int[] values);}struct Reader:I{public readonly int Read(int[] data){int result=0;foreach(int value in data)result+=value;return result;}}"), 1];
    }

    [Theory]
    [MemberData(nameof(Shared))]
    public void Parameter_arrays_match_csharp_and_release_resources(string name,string source,int allocations)
    {
        _=name;
        const string attributes="namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}}";
        var expected=CSharpDifferentialTests.ExecuteCSharp(source,attributes);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("static int Read(params int value)=>0;","return 0;")]
    [InlineData("static int Read(params int[] values,int extra)=>0;","return 0;")]
    [InlineData("static int Read(params int[] values=null)=>0;","return 0;")]
    [InlineData("static int Read(ref params int[] values)=>0;","return 0;")]
    [InlineData("static int Read(params ReadOnlySpan<int> values)=>0;","return 0;")]
    [InlineData(Sum,"return Sum(values:1);")]
    [InlineData(Sum,"int[] values=[1];return Sum(ref values);")]
    [InlineData(Sum,"return Sum(values:[1],2);")]
    [InlineData("static int Size<T>(params T[] values)=>values.Length;","return Size();")]
    [InlineData("static int Read(params int[] values)=>0;static int Read(int[] other)=>1;","return 0;")]
    [InlineData("static int Read(params int[] values)=>0;static int Read(params long[] values)=>1;","return Read();")]
    [InlineData("static int Read(params int[] values)=>0;","Func<int,int> read=Read;return 0;")]
    [InlineData(Sum,"int[] values=[1];_=Sum(values);return values.Length;")]
    [InlineData("static ReadOnlySpan<int> View(params int[] values)=>values;","return 0;")]
    [InlineData(Sum,"Func<int[],int> read=Sum;return read(1,2);")]
    public void Invalid_shapes_and_ownership_remain_diagnostics(string members,string body)=>
        Assert.False(FrontendTests.Compile(Source(body,members)).Success);

    [Fact]
    public void Expanded_owned_elements_cannot_be_used_after_the_call()
    {
        var compilation=FrontendTests.Compile(Source("Box value=new();_=Read(value);return value.Value;",
            "static int Read(params Box[] values)=>0;", "class Box{public int Value;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="OWN2001");
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_calls_cover_packing_inference_and_delegates(bool optimize)
    {
        var source=Source("int trace=0;var read=Sum;int value=read(Next(ref trace,1),Next(ref trace,2),Next(ref trace,4));int[] values=Pack(value,trace);return values[0]==7&&values[1]==124&&First(7,1L)==7?0:1;",
            "[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]"+Sum+"static int Next(ref int trace,int n){trace=trace*10+n;return n;}static int[] Pack(params int[] values)=>values;static T First<T>(params T[] values)where T:unmanaged=>values[0];");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var built=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"params.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(built.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }
}
