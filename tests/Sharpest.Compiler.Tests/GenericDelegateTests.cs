using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class GenericDelegateTests
{
    private static string Source(string body, string methods = "", string types = "") => """
        using System;
        using System.Collections.Generic;
        public delegate T Map<T>(T value);
        public delegate TResult Convert<T,TResult>(T value);
        public delegate void Update<T>(ref T value);
        public delegate void Produce<T>(out T value);
        public delegate int Read<T>(in T value);
        public class Leaf{public int Value;}
        """ + types + "static class Program{static T Identity<T>(T value)=>value;" + methods + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["method", "Map<int> callback=Identity<int>;return callback(value:7);", "", "", 0];
        yield return ["lambda", "Map<int> callback=static value=>value+3;return callback(4);", "", "", 0];
        yield return ["builtin_inference", "Func<int> callback=static ()=>7;return Apply(callback);", "static T Apply<T>(Func<T> callback)=>callback();", "", 0];
        yield return ["user_inference", "Map<int> callback=Identity<int>;return Apply(callback,7);", "static T Apply<T>(Map<T> callback,T value)=>callback(value);", "", 0];
        yield return ["two_arguments", "Convert<byte,int> callback=static value=>value;return Apply(callback,(byte)7);", "static U Apply<T,U>(Convert<T,U> callback,T value)=>callback(value);", "", 0];
        yield return ["deferred_lambda", "return Apply(static value=>value,7);", "static T Apply<T>(Map<T> callback,T value)=>callback(value);", "", 0];
        yield return ["deferred_method", "return Apply(Identity<int>,7);", "static T Apply<T>(Map<T> callback,T value)=>callback(value);", "", 0];
        yield return ["deferred_named", "return Apply(value:7,callback:static item=>item);", "static T Apply<T>(T value,Map<T> callback)=>callback(value);", "", 0];
        yield return ["generic_forward", "return Forward(7);", "static T Apply<T>(Map<T> callback,T value)=>callback(value);static T Forward<T>(T value)=>Apply(static item=>item,value);", "", 0];
        yield return ["array", "Map<int>[] callbacks={Identity<int>,static value=>value+3};return callbacks[1](4);", "", "", 1];
        yield return ["list", "List<Map<int>> callbacks=new(){Identity<int>};return callbacks[0](7);", "", "", 1];
        yield return ["generic_field", "Holder<int> value=new(){Callback=Identity<int>};return value.Callback(7);", "", "public struct Holder<T>{public Map<T> Callback;}", 0];
        yield return ["nullable", "Map<int>? callback=null;callback=Identity<int>;return (callback??Identity<int>)(7);", "", "", 0];
        yield return ["owned", "Map<Leaf> callback=static item=>item;Leaf value=Apply(callback,new Leaf(){Value=7});return value.Value;", "static T Apply<T>(Map<T> callback,T value)=>callback(value);", "", 1];
        yield return ["owned_out", "Produce<Leaf> callback=static (out Leaf value)=>{value=new(){Value=7};};callback(out Leaf result);return result.Value;", "", "", 1];
        yield return ["readonly", "Leaf value=new(){Value=7};Read<Leaf> callback=static (in Leaf item)=>item.Value;return callback(in value);", "", "", 1];
        yield return ["ref", "int value=6;Update<int> callback=static (ref int item)=>item++;callback(ref value);return value;", "", "", 0];
        yield return ["extension", "Map<int> callback=Identity<int>;return callback.Apply(7);", "", "public static class Extensions{public static T Apply<T>(this Map<T> callback,T value)=>callback(value);}", 0];
        yield return ["recursive", "Next<int> callback=Again;Next<int> again=callback(1)(2);return 7;", "static Next<int> Again(int ignored)=>Again;", "public delegate Next<T> Next<T>(int depth);", 0];
        yield return ["constraints", "Small<int> callback=Identity<int>;return callback(7);", "", "public delegate T Small<T>(T value) where T:unmanaged;", 0];
        yield return ["interface_constraint", "Checked<Entry> callback=static value=>value;Entry item=callback(new(){Value=7});return item.Read();", "", "public interface IEntry{int Read();}public struct Entry:IEntry{public int Value;public readonly int Read()=>Value;}public delegate T Checked<T>(T value) where T:IEntry;", 0];
        yield return ["qualified", "Callbacks.Callback<int> callback=Identity<int>;return callback(7);", "", "namespace Callbacks{public delegate T Callback<T>(T value);}", 0];
        yield return ["nominal_arity", "Map callback=Plus;Map<int> generic=Identity<int>;return callback(4)+generic(7)-7;", "static int Plus(int value)=>value+3;", "public delegate int Map(int value);", 0];
        yield return ["nested", "Local<int> callback=Identity<int>;return callback(7);", "private delegate T Local<T>(T value);", "", 0];
        yield return ["two_open_parameters", "return First(7)+Second((byte)7)-7;", "static T First<T>(T value){Map<T> callback=static item=>item;return callback(value);}static T Second<T>(T value){Map<T> callback=static item=>item;return callback(value);}", "", 0];
        yield return ["builtin_two_arguments", "Func<byte,int> callback=static item=>item;return Apply(callback,(byte)7);", "static U Apply<T,U>(Func<T,U> callback,T value)=>callback(value);", "", 0];
        yield return ["nested_arguments", "Map<int[]> callback=static item=>item;int[] values={7};int[] result=Apply(callback,values);return result[0];", "static T[] Apply<T>(Map<T[]> callback,T[] value)=>callback(value);", "", 1];
        yield return ["delegate_class_constraint", "Checked<Leaf> callback=static item=>item;Leaf value=callback(new(){Value=7});return value.Value;", "", "public delegate T Checked<T>(T value) where T:class;", 1];
        yield return ["action_inference", "Action<Leaf> callback=static item=>item.Value++;return Apply(callback,new Leaf(){Value=6});", "static int Apply<T>(Action<T> callback,T value){callback(value);return 7;}", "", 1];
        yield return ["optional_inference", "Map<int>? callback=Identity<int>;return Apply(callback);", "static int Apply<T>(Map<T>? callback)=>callback.HasValue?7:0;", "", 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name, string body, string methods, string types, int allocations)
    {
        _ = name;
        var source = Source(body, methods, types);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source.Replace("callback.HasValue", "(callback is not null)")));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "user_inference" or "deferred_lambda" or "generic_forward" or "generic_field" or "owned" or "owned_out" or "readonly" or "ref" or "extension" or "two_open_parameters")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1], (string)row[2], (string)row[3]), optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_generic_callbacks_preserve_values_and_ownership(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("Map<int> first=Identity<int>;Other<int> second=first;return 0;", "", "delegate T Other<T>(T value);", "SHP1004")]
    [InlineData("Map<int> callback=Identity<int>;return Apply(callback,true);", "static T Apply<T>(Map<T> callback,T value)=>callback(value);", "", "SHP3038")]
    [InlineData("Map<int> callback=Identity<int>;return callback(other:7);", "", "", "SHP3049")]
    [InlineData("Map<int> callback=default;return 0;", "", "", "SHP3005")]
    [InlineData("Map<int> callback=null;return 0;", "", "", "SHP3029")]
    [InlineData("Bad<Leaf> callback=Identity<Leaf>;return 0;", "", "delegate T Bad<T>(T value) where T:unmanaged;", "SHP3038")]
    [InlineData("return 0;", "", "delegate T Bad<out T>(T value);", "SHP3038")]
    [InlineData("return 0;", "", "delegate T Bad<T,T>(T value);", "SHP1003")]
    [InlineData("return 0;", "", "delegate T Bad<T>(T value) where U:class;", "SHP3038")]
    [InlineData("return 0;", "static T Bad<T>(T value){Map<T> callback=item=>{T other=item;return item;};return callback(value);}", "", "OWN2001")]
    [InlineData("return 0;", "static Map<T> Bad<T>(T value)=>ignored=>value;", "", "SHP3058")]
    [InlineData("return 0;", "", "delegate ReadOnlySpan<T> Bad<T>(T value);", "SHP3040")]
    [InlineData("Map<Span<int>> callback;return 0;", "", "", "SHP3038")]
    [InlineData("Map<Leaf> callback=static item=>item;Leaf value=new(){Value=7};callback(value);return value.Value;", "", "", "OWN2001")]
    [InlineData("Checked<int> callback=Identity<int>;return 0;", "", "interface IEntry{int Read();}delegate T Checked<T>(T value) where T:IEntry;", "SHP3038")]
    [InlineData("return 0;", "", "delegate int Bad<T>(T value,T value2) where T:struct,new();", "SHP3038")]
    [InlineData("return 0;", "", "delegate Grow<Grow<T>> Grow<T>();", "SHP3039")]
    [InlineData("return 0;", "", "delegate T Small<T>(T value) where T:unmanaged;delegate Item Early(Small<Item> callback);struct Item{public Leaf Value;}", "SHP3038")]
    [InlineData("return Apply(static value=>value);", "static int Apply<T>(Map<T> callback)=>0;", "", "SHP3038")]
    [InlineData("Map<int> callback=Identity<int>;return Apply(callback);", "static int Apply<T>(Func<T,T> callback)=>0;", "", "SHP3038")]
    public void Invalid_shapes_and_unsafe_templates_are_rejected(string body, string methods, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Repeated_constructions_share_one_nominal_type_and_one_pointer_layout()
    {
        var compilation = FrontendTests.Compile(Source("Map<int> first=Identity<int>;Map<int> second=first;return first(7)+second(7)-7;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var type = Assert.Single(compilation.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>(), t => t.FullName == "Map<int>");
        Assert.Equal(8, TargetLayout.Get(type).Size);
        Assert.Equal(7, compilation.Interpret());
    }
}
