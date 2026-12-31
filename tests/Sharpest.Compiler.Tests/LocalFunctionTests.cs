using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class LocalFunctionTests
{
    private static string Source(string body, string methods = "", string types = "") => """
        using System;
        public class Leaf{public int Value;}
        """ + types + "static class Program{" + methods + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["forward", "return Plus(4);static int Plus(int value)=>value+3;", "", "", 0];
        yield return ["block", "static int Plus(int value){int next=value+1;return next+2;}return Plus(4);", "", "", 0];
        yield return ["recursive", "static int Sum(int value)=>value==0?1:value+Sum(value-1);return Sum(3);", "", "", 0];
        yield return ["mutual", "return Even(8)?7:0;static bool Even(int value)=>value==0||Odd(value-1);static bool Odd(int value)=>value!=0&&Even(value-1);", "", "", 0];
        yield return ["nested", "static int Outer(int value){return Inner(value);static int Inner(int item)=>item+3;}return Outer(4);", "", "", 0];
        yield return ["nested_block", "int result=0;{static int Plus(int value)=>value+3;result=Plus(4);}return result;", "", "", 0];
        yield return ["siblings", "int result;{static int Local(int value)=>value+3;result=Local(4);}{static int Local(int value)=>value*2;return result+Local(4)-8;}", "", "", 0];
        yield return ["method_shadow", "static int Pick(int value)=>value+3;return Pick(4);", "static int Pick(int value)=>value*2;", "", 0];
        yield return ["method_group", "Func<int,int> callback=Plus;return callback(4);static int Plus(int value)=>value+3;", "", "", 0];
        yield return ["return_callback", "return Make()(4);", "static Func<int,int> Make(){return Plus;static int Plus(int value)=>value+3;}", "", 0];
        yield return ["lambda_calls_local", "static int Plus(int value)=>value+3;Func<int,int> callback=static value=>Plus(value);return callback(4);", "", "", 0];
        yield return ["local_calls_outer_local", "static int Plus(int value)=>value+3;static int Forward(int value)=>Plus(value);return Forward(4);", "", "", 0];
        yield return ["named_order", "int trace=0;return Local(right:Next(ref trace),left:Next(ref trace))==21&&trace==2?7:0;static int Local(int left,int right)=>left*10+right;", "static int Next(ref int trace){trace++;return trace;}", "", 0];
        yield return ["ref_void", "int value=6;Increment(ref value);return value;static void Increment(ref int item)=>item++;", "", "", 0];
        yield return ["owned", "Leaf value=Keep(new(){Value=7});return value.Value;static Leaf Keep(Leaf item)=>item;", "", "", 1];
        yield return ["out", "Make(out Leaf result);return result.Value;static void Make(out Leaf item){item=new(){Value=7};}", "", "", 1];
        yield return ["readonly", "Leaf value=new(){Value=7};return Read(in value);static int Read(in Leaf item)=>item.Value;", "", "", 1];
        yield return ["ref_return", "int value=3;ref int alias=ref Keep(ref value);alias=7;return value;static ref int Keep(ref int item)=>ref item;", "", "", 0];
        yield return ["span_return", "int[] values={3,7};ReadOnlySpan<int> view=Tail(values);return view[0];static ReadOnlySpan<int> Tail(ReadOnlySpan<int> items)=>items[1..];", "", "", 1];
        yield return ["generic_outer", "return Outer(7);", "static T Outer<T>(T value){return Keep(value);static T Keep(T item)=>item;}", "", 0];
        yield return ["generic_callback", "return Outer(7);", "static T Outer<T>(T value){Func<T,T> callback=Keep;return callback(value);static T Keep(T item)=>item;}", "", 0];
        yield return ["generic_owner", "return Holder<int>.Forward(7);", "", "public static class Holder<T>{public static T Forward(T value){return Keep(value);static T Keep(T item)=>item;}}", 0];
        yield return ["inline_out", "Touch();return 7;static void Touch()=>Make(out int ignored);", "static void Make(out int value){value=7;}", "", 0];
        yield return ["nested_name_spaces", "static int Outer(int value){int item=value;return Keep(item);static int Keep(int item)=>item;}return Outer(7);", "", "", 0];
        yield return ["callback_inference", "return Apply(Plus,4);static int Plus(int value)=>value+3;", "static T Apply<T>(Func<T,T> callback,T value)=>callback(value);", "", 0];
        yield return ["field_shadow", "Holder value=new(){Callback=static item=>item*2};return value.Run();", "", "public struct Holder{public Func<int,int> Callback;public int Run(){Func<int,int> target=Callback;return target(4);static int Callback(int value)=>value+3;}}", 0];
        yield return ["lambda_inline_out", "Action callback=static ()=>Make(out int ignored);callback();return 7;", "static void Make(out int value){value=7;}", "", 0];
        yield return ["parameter_shadows_function", "return Apply(static item=>item+3);static int Apply(Func<int,int> Plus)=>Plus(4);static int Plus(int item)=>item*2;", "", "", 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name, string body, string methods, string types, int allocations)
    {
        _ = name;
        var source = Source(body, methods, types);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "mutual" or "return_callback" or "named_order" or "ref_void" or "out" or "ref_return" or "span_return" or "generic_outer" or "generic_callback" or "generic_owner" or "inline_out" or "field_shadow" or "lambda_inline_out")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1], (string)row[2], (string)row[3]), optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_local_functions_obey_signature_and_ownership(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("int value=7;static int Read()=>value;return 0;", "", "SHP3058")]
    [InlineData("static int Read()=>value;int value=7;return 0;", "", "SHP3058")]
    [InlineData("int value=7;static void Change(){value++;}return 0;", "", "SHP3058")]
    [InlineData("Func<int> callback=static ()=>7;static int Read()=>callback();return 0;", "", "SHP3058")]
    [InlineData("int Read()=>7;return 0;", "", "SHP3059")]
    [InlineData("static T Keep<T>(T value)=>value;return 0;", "", "SHP3059")]
    [InlineData("static int Read(int value=7)=>value;return 0;", "", "SHP3059")]
    [InlineData("static int Read()=>7;static int Read()=>8;return 0;", "", "SHP1003")]
    [InlineData("int Read=0;static int Read()=>7;return 0;", "", "SHP1003")]
    [InlineData("static int Read()=>7;{int Read=0;}return 0;", "", "SHP1003")]
    [InlineData("static int Read()=>7;Make(out int Read);return 0;", "static void Make(out int value){value=7;}", "SHP1003")]
    [InlineData("static int Read()=>7;if(7 is int Read)return 0;return 0;", "", "SHP1003")]
    [InlineData("{static int Read()=>7;}return Read();", "", "SHP1002")]
    [InlineData("return 0;static int Missing(){int value=7;}", "", "SHP2002")]
    [InlineData("return 0;static ref int Bad(){int value=7;return ref value;}", "", "SHP3010")]
    [InlineData("Leaf value=new(){Value=7};Consume(value);return value.Value;static void Consume(Leaf item){}", "", "OWN2001")]
    [InlineData("return Outer(7);", "static T Outer<T>(T value){return value;static T Bad(T item){T second=item;return item;}}", "OWN2001")]
    [InlineData("return 0;static void Bad()=>7;", "", "SHP1004")]
    [InlineData("static int Read()=>7;const int Read=7;return 0;", "", "SHP1003")]
    [InlineData("static int Read()=>7;int[] values={7};foreach(int Read in values){}return 0;", "", "SHP1003")]
    [InlineData("static int Read()=>7;(int Read,int other)=(7,8);return 0;", "", "SHP1003")]
    [InlineData("static int Read()=>7;Func<int,int> callback=Read=>Read;return 0;", "", "SHP1003")]
    [InlineData("return 0;static int Outer(int Handler)=>Handler(7);static int Handler(int value)=>value;", "", "SHP1002")]
    [InlineData("while(true){static void Bad(){break;}break;}return 0;", "", "SHP1005")]
    public void Invalid_captures_names_and_bodies_are_rejected(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("this.Value")]
    [InlineData("Value")]
    public void Local_static_function_cannot_capture_instance_members(string expression)
    {
        var source = Source("return 0;", types: "public struct Holder{public int Value;public int Read(){return Local();static int Local()=>" + expression + ";}}");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP1002");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
