using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class GenericLocalFunctionTests
{
    private static string Source(string body, string methods = "", string types = "") => """
        using System;
        using System.Collections.Generic;
        public class Leaf{public int Value;}
        public interface IEntry{int Read();}
        public struct Entry:IEntry{public int Value;public readonly int Read()=>Value;}
        """ + types + "static class Program{" + methods + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["explicit", "return Keep<int>(7);static T Keep<T>(T value)=>value;", "", "", 0];
        yield return ["inferred", "static T Keep<T>(T value)=>value;return Keep(7);", "", "", 0];
        yield return ["multiple", "return Keep(7,true);static T Keep<T,U>(T value,U ignored)=>value;", "", "", 0];
        yield return ["recursive", "return Keep(7,3);static T Keep<T>(T value,int rounds)=>rounds==0?value:Keep(value,rounds-1);", "", "", 0];
        yield return ["mutual", "return First(7,3);static T First<T>(T value,int rounds)=>rounds==0?value:Second(value,rounds-1);static U Second<U>(U value,int rounds)=>First(value,rounds);", "", "", 0];
        yield return ["callback", "Func<int,int> callback=Keep<int>;return callback(7);static T Keep<T>(T value)=>value;", "", "", 0];
        yield return ["callback_inference", "return Apply(Keep<int>,7);static T Apply<T>(Func<T,T> callback,T value)=>callback(value);static T Keep<T>(T value)=>value;", "", "", 0];
        yield return ["escaping_callback", "return Make()(7);", "static Func<int,int> Make(){return Keep<int>;static T Keep<T>(T value)=>value;}", "", 0];
        yield return ["owned", "Leaf result=Keep(new Leaf{Value=7});return result.Value;static T Keep<T>(T value)=>value;", "", "", 1];
        yield return ["class_constraint", "Leaf result=Keep(new Leaf{Value=7});return result.Value;static T Keep<T>(T value)where T:class=>value;", "", "", 1];
        yield return ["struct_constraint", "return Keep(new Entry{Value=7}).Read();static T Keep<T>(T value)where T:struct=>value;", "", "", 0];
        yield return ["unmanaged", "return Zero<int>()+7;static T Zero<T>()where T:unmanaged=>default;", "", "", 0];
        yield return ["interface_constraint", "return Read(new Entry{Value=7});static int Read<T>(T value)where T:IEntry=>value.Read();", "", "", 0];
        yield return ["in", "int value=7;return Keep(in value);static T Keep<T>(in T item)where T:unmanaged=>item;", "", "", 0];
        yield return ["ref", "int left=3;int right=7;Swap(ref left,ref right);return left;static void Swap<T>(ref T first,ref T second){T saved=first;first=second;second=saved;}", "", "", 0];
        yield return ["out", "Make(new Leaf{Value=7},out Leaf result);return result.Value;static void Make<T>(T input,out T output){output=input;}", "", "", 1];
        yield return ["ref_return", "int value=3;ref int alias=ref Keep(ref value);alias=7;return value;static ref T Keep<T>(ref T item)=>ref item;", "", "", 0];
        yield return ["span_return", "int[] items={7};ReadOnlySpan<int> view=Keep<int>(items);return view[0];static ReadOnlySpan<T> Keep<T>(ReadOnlySpan<T> values)=>values;", "", "", 1];
        yield return ["array_inference", "int[] items=Keep(new int[]{7});return items[0];static T[] Keep<T>(T[] values)=>values;", "", "", 1];
        yield return ["named_order", "int trace=0;return Pick(right:Next(ref trace),left:Next(ref trace))==21&&trace==2?7:0;static int Pick<T>(T left,T right)where T:IEntry=>left.Read()*10+right.Read();", "static Entry Next(ref int trace){trace++;return new(){Value=trace};}", "", 0];
        yield return ["outer_types", "return Outer(7);", "static T Outer<T>(T value){return Local(value,false);static T Local<U>(T input,U ignored)=>input;}", "", 0];
        yield return ["outer_owned", "Leaf result=Outer(new Leaf{Value=7});return result.Value;", "static T Outer<T>(T value){return Local(value,false);static T Local<U>(T input,U ignored)=>input;}", "", 1];
        yield return ["outer_instances", "return Outer(3)+(int)Outer((byte)4);", "static T Outer<T>(T value){return Local(value,false);static T Local<U>(T input,U ignored)=>input;}", "", 0];
        yield return ["generic_owner", "return Holder<int>.Forward(7,true);", "", "public static class Holder<T>{public static T Forward<U>(T value,U ignored){return Local(value,ignored);static T Local<V>(T input,V other)=>input;}}", 0];
        yield return ["nested_generic", "return Outer(7);static T Outer<T>(T value){return Inner(value);static U Inner<U>(U input)=>input;}", "", "", 0];
        yield return ["nested_plain", "return Outer(7);static T Outer<T>(T value){return Inner(value);static T Inner(T input)=>input;}", "", "", 0];
        yield return ["nested_lambda", "return Apply(7);static T Apply<T>(T value){Func<T,T> callback=static item=>item;return callback(value);}", "", "", 0];
        yield return ["outer_ref_return", "int value=3;ref int alias=ref Outer(ref value);alias=7;return value;", "static ref T Outer<T>(ref T value){return ref Local(ref value);static ref U Local<U>(ref U item)=>ref item;}", "", 0];
        yield return ["shadowed_type_parameter", "return Outer(new Leaf());", "static int Outer<T>(T value){return Local(7);static int Local<T>(T item)where T:unmanaged{T copy=item;return 7;}}", "", 1];
        yield return ["outer_interface", "return Outer<int,Number>(new Number{Value=7});", "static T Outer<T,U>(U value)where U:IValue<T>{return Local(value);static T Local<V>(V item)where V:IValue<T> =>item.Read();}", "public interface IValue<T>{T Read();}public struct Number:IValue<int>{public int Value;public readonly int Read()=>Value;}", 0];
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
        .Where(row => (string)row[0] is "mutual" or "escaping_callback" or "out" or "ref" or "span_return" or "interface_constraint" or "named_order" or "outer_instances" or "nested_generic" or "outer_ref_return" or "outer_interface")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1], (string)row[2], (string)row[3]), optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_instances_obey_signature_and_ownership(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("return 0;static T Bad<T>(T value){T copy=value;return value;}", "OWN2001")]
    [InlineData("return Bad(7);static T Bad<T>(T value){T copy=value;return value;}", "OWN2001")]
    [InlineData("return 0;static T Bad<T>(T value)where T:struct{T copy=value;return value;}", "OWN2001")]
    [InlineData("return 0;static T Bad<T>(in T value)=>value;", "OWN2006")]
    [InlineData("return 0;static T Bad<T>()=>default;", "SHP3005")]
    [InlineData("return 0;static T Bad<T>(T value)=>value+1;", "SHP1004")]
    [InlineData("return 0;static ref T Bad<T>(T value)=>ref value;", "SHP3010")]
    [InlineData("return 0;static void Bad<T>(out T value){}", "SHP2001")]
    [InlineData("return 0;static T Bad<T,T>(T value)=>value;", "SHP1003")]
    [InlineData("return 0;static T Bad<T>(T value)where T:new()=>value;", "SHP3038")]
    [InlineData("return Keep<int,bool>(7);static T Keep<T>(T value)=>value;", "SHP3038")]
    [InlineData("return Keep(7);static T Keep<T>(T value)where T:class=>value;", "SHP3038")]
    [InlineData("return Keep(7);static T Keep<T>(T value)where T:IEntry=>value;", "SHP3038")]
    [InlineData("Leaf value=new();Keep(value);return 0;static T Keep<T>(T input)where T:unmanaged=>input;", "SHP3038")]
    [InlineData("return Keep(7,true);static T Keep<T>(T left,T right)=>left;", "SHP3038")]
    [InlineData("Func<int,int> callback=Keep;return 0;static T Keep<T>(T value)=>value;", "SHP3058")]
    [InlineData("int outer=7;return 0;static T Bad<T>(T value){int copy=outer;return value;}", "SHP3058")]
    [InlineData("return 0;static T Bad<T>(T value){int copy=outer;return value;}int outer=7;", "SHP3058")]
    [InlineData("int[] items={7};ReadOnlySpan<int> view=items;Keep(view);return 0;static T Keep<T>(T value)=>value;", "SHP3038")]
    [InlineData("return 0;static T Bad<T>(T value)=>Other(value);static U Other<U>(U input)where U:unmanaged=>input;", "SHP3038")]
    [InlineData("Leaf value=new(){Value=7};Leaf result=Keep(value);return value.Value;static T Keep<T>(T input)=>input;", "OWN2001")]
    [InlineData("return Expand(7);static int Expand<T>(T value)=>Expand(new T[]{value});", "SHP3039")]
    public void Invalid_calls_and_unused_templates_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Repeated_instances_are_shared_and_unused_templates_are_not_emitted()
    {
        var timings = new BuildTimings();
        var compilation = Compilation.CreateWithTimings(timings, new SourceFile("generic-local.sp", Source(
            "return Keep(3)+Keep<int>(4);static T Keep<T>(T value)=>value;static T Unused<T>(T value)=>value;")));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var instance = Assert.Single(compilation.Hir!.Functions, f => f.Symbol.TypeArguments.Count != 0);
        Assert.Equal(TypeSymbol.Int, Assert.Single(instance.Symbol.TypeArguments));
        Assert.DoesNotContain(compilation.Hir.Functions, f => f.Symbol.Name.Contains(":Unused>"));
        Assert.Equal(2, timings.GenericDefinitions.Count);
        Assert.Single(timings.GenericInstantiations);
    }

    [Fact]
    public void Sibling_definitions_with_the_same_name_keep_distinct_instances()
    {
        var source = Source("int result;{static int Read<T>(T item)=>3;result=Read(0);}{static int Read<T>(T item)=>4;return result+Read(0);}");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.Equal(2, compilation.Hir!.Functions.Count(f => f.Symbol.TypeArguments.Count != 0));
    }

    [Fact]
    public void Local_type_constraints_do_not_leak_into_the_enclosing_template()
    {
        var source = Source("return Outer(7);", "static int Outer<T>(T value){return Consume(value);static int Consume<T>(T item)where T:unmanaged=>7;}");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3038");
    }

    [Fact]
    public void Concrete_callees_of_unused_local_templates_are_not_emitted()
    {
        var compilation = FrontendTests.Compile(Source("return 7;static int Unused<T>(T value)=>Keep(7);static T Keep<T>(T value)=>value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.Single(compilation.Hir!.Functions, f => f.Symbol.Container == "Program");
    }

    [Fact]
    public void Generic_method_groups_cannot_look_past_a_shadowing_parameter()
    {
        var source = Source("return Run(7);static int Run(int Keep){Func<int,int> callback=Keep<int>;return callback(7);}static T Keep<T>(T value)=>value;",
            "static T Keep<T>(T value)=>value;");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
