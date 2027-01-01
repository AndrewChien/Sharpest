using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class GenericTypeTests
{
    private static string Source(string body, string types, string methods = "") => """
        using System;
        using System.Collections.Generic;
        using Sharpest;
        using Sharpest.Collections;
        public class Leaf { public int Value; }
        public static class Program { public static int Main() {
        """ + body + "}" + methods + "}" + types;

    public static IEnumerable<object[]> Values()
    {
        yield return ["field", "Box<int> value=new(){Value=7};return value.Value;", "struct Box<T>{public T Value;}", "", 7, 0];
        yield return ["parameter-type-name-collision", "Box<T> value=new(){Value=new(){Number=7}};return value.Value.Number;", "struct T{public int Number;}struct Box<T>{public T Value;}", "", 7, 0];
        yield return ["record-parameter-name-collision", "Box<T> value=new(new T{Number=7});return value.Value.Number;", "struct T{public int Number;}readonly record struct Box<T>(T Value);", "", 7, 0];
        yield return ["class", "Box<int> value=new(){Value=7};return value.Value;", "class Box<T>{public T Value;}", "", 7, 1];
        yield return ["owned", "Box<Leaf> value=new(){Value=new(){Value=7}};return value.Value.Value;", "struct Box<T>{public T Value;}", "", 7, 1];
        yield return ["two", "Pair<byte,int> value=new(){First=(byte)3,Second=7};return value.Second;", "struct Pair<A,B>{public A First;public B Second;}", "", 7, 0];
        yield return ["method", "Box<int> value=new(){Value=7};return value.Read();", "struct Box<T> where T:unmanaged{public T Value;public readonly T Read()=>Value;}", "", 7, 0];
        yield return ["constructor", "Box<int> value=new(7);return value.Value;", "struct Box<T>{public T Value;public Box(T value){Value=value;}}", "", 7, 0];
        yield return ["auto-property", "Box<int> value=new(7);return value.Value;", "readonly struct Box<T>{public T Value{get;}public Box(T value){Value=value;}}", "", 7, 0];
        yield return ["getter", "Box<int> value=new(){Value=7};return value.Read;", "struct Box<T> where T:unmanaged{public T Value;public readonly T Read=>Value;}", "", 7, 0];
        yield return ["static", "return Box<int>.Keep(7);", "static class Box<T>{public static T Keep(T value)=>value;}", "", 7, 0];
        yield return ["nested-shape", "Box<Box<int>> value=new(){Value=new(){Value=7}};return value.Value.Value;", "struct Box<T>{public T Value;}", "", 7, 0];
        yield return ["method-inference", "Box<int> value=Wrap(7);return Unwrap(value);", "struct Box<T>{public T Value;}", "static Box<T> Wrap<T>(T value)=>new(){Value=value};static T Unwrap<T>(Box<T> value)=>value.Value;", 7, 0];
        yield return ["member-generic", "return Box<int>.Second<bool>(false,7);", "static class Box<T>{public static T Second<U>(U first,T second)=>second;}", "", 7, 0];
        yield return ["replace", "Box<Leaf> value=new(){Value=new(){Value=3}};Leaf old=value.Replace(new(){Value=7});return value.Value.Value;", "struct Box<T>{public T Value;public T Replace(T value){T old=Value;Value=value;return old;}}", "", 7, 2];
        yield return ["recursive", "Node<int> value=new(){Value=7,Next=Option<Node<int>>.None};return value.Value;", "class Node<T>{public T Value;public Option<Node<T>> Next;}", "", 7, 1];
        yield return ["char", "Box<char> value=new(){Value=(char)65535};return value.Value==(char)65535?7:0;", "struct Box<T>{public T Value;}", "", 7, 0];
        yield return ["bool", "Box<bool> value=new(){Value=true};return value.Value?7:0;", "struct Box<T>{public T Value;}", "", 7, 0];
        yield return ["copy", "Box<int> value=new(){Value=7};Box<int> other=value;return value.Value+other.Value-7;", "struct Box<T>{public T Value;}", "", 7, 0];
        yield return ["default", "Box<int> value=default;value.Value=7;return value.Value;", "struct Box<T>{public T Value;}", "", 7, 0];
        yield return ["array", "Box<Leaf>[] values={new Box<Leaf>{Value=new Leaf{Value=7}}};return values[0].Value.Value;", "struct Box<T>{public T Value;}", "", 7, 2];
        yield return ["list", "List<Box<Leaf>> values=new();values.Add(new Box<Leaf>{Value=new Leaf{Value=7}});return values[0].Value.Value;", "struct Box<T>{public T Value;}", "", 7, 2];
        yield return ["field-ref", "Box<Leaf> value=new(){Value=new(){Value=3}};ref Leaf item=ref Box<Leaf>.Get(ref value);item.Value=7;return value.Value.Value;", "struct Box<T>{public T Value;public static ref T Get(ref Box<T> value)=>ref value.Value;}", "", 7, 1];
        yield return ["field-in", "Box<Leaf> value=new(){Value=new(){Value=7}};ref readonly Leaf item=ref Box<Leaf>.Get(in value);return item.Value;", "struct Box<T>{public T Value;public static ref readonly T Get(in Box<T> value)=>ref value.Value;}", "", 7, 1];
        yield return ["private-specialization", "return Box<bool>.Read(Box<int>.Make(7));", "struct Box<T>{T value;public static Box<T> Make(T item)=>new(){value=item};public static int Read(Box<int> item)=>item.value;}", "", 7, 0];
        yield return ["class-constraint", "Box<Leaf> value=new(){Value=new(){Value=7}};return value.Value.Value;", "struct Box<T> where T:class{public T Value;}", "", 7, 1];
        yield return ["struct-constraint-owned", "Box<Item> value=new(){Value=new(){Value=new(){Value=7}}};return value.Value.Value.Value;", "struct Item{public Leaf Value;}struct Box<T> where T:struct{public T Value;}", "", 7, 1];
        yield return ["unmanaged", "Box<Item> value=new(){Value=new(){Value=7}};return value.Value.Value;", "struct Item{public int Value;}struct Box<T> where T:unmanaged{public T Value;}", "", 7, 0];
        yield return ["method-shadows-type", "return Box<bool>.Keep(7);", "static class Box<T>{public static T Keep<T>(T value)=>value;}", "", 7, 0];
        yield return ["view-field-return", "int[] values={7};Box<int> container=new(){Values=values};ReadOnlySpan<int> view=Box<int>.View(in container);return view[0];", "struct Box<T>{public T[] Values;public static ReadOnlySpan<T> View(in Box<T> value)=>value.Values;}", "", 7, 1];
        yield return ["type-member-recursion", "return Box<int>.Repeat(7,4);", "static class Box<T>{public static T Repeat(T value,int count){if(count==0)return value;return Repeat(value,count-1);}}", "", 7, 0];
        yield return ["ref-struct", "int[] values={7};Window<int> window=new(values);return window.First;", "readonly ref struct Window<T> where T:unmanaged{public readonly ReadOnlySpan<T> Values;public Window(ReadOnlySpan<T> values){Values=values;}public T First=>Values[0];}", "", 7, 1];
        yield return ["out-member", "Box<int> value;Box<int>.Assign(7,out value);return value.Value;", "struct Box<T>{public T Value;public static void Assign(T item,out Box<T> value){value=new(){Value=item};}}", "", 7, 0];
    }

    public static IEnumerable<object[]> CSharpValues()=>Values().Where(c=>(string)c[0]!="recursive");
    [Theory] [MemberData(nameof(CSharpValues))]
    public void Values_match_csharp(string name,string body,string types,string methods,int expected,int allocations)
    {
        _=name;_=allocations;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(Source(body,types,methods).Replace("using Sharpest;","").Replace("using Sharpest.Collections;","")));
    }

    [Theory] [MemberData(nameof(Values))]
    public void Values_and_resources(string name, string body, string types, string methods, int expected, int allocations)
    {
        _=name;var compilation=FrontendTests.Compile(Source(body,types,methods));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
    }

    public static IEnumerable<object[]> NativeValues()=>Values().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    [WindowsTheory] [MemberData(nameof(NativeValues))]
    public async Task Native_values(string name,string body,string types,string methods,int expected,int allocations,bool optimize)
    {
        _=allocations;var compilation=FrontendTests.Compile(Source(body,types,methods));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("struct Box<T>{public T Value;public readonly T Read()=>Value;}","OWN2006")]
    [InlineData("struct Box<T>{public T Value;public static T Bad(T value){T second=value;return value;}}","OWN2001")]
    [InlineData("struct Box<T> where T:struct{public static T Bad(T value){T second=value;return value;}}","OWN2001")]
    [InlineData("struct Box<T>{public static T Bad()=>default;}","SHP3005")]
    [InlineData("struct Box<T>{public static T Bad(){T value;return value;}}","SHP2001")]
    public void Unused_templates_are_checked(string types,string code)
    {
        var compilation=FrontendTests.Compile(Source("return 0;",types));Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [Theory]
    [InlineData("Box<Leaf> value=new(){Value=new(){Value=7}};Box<Leaf> other=value;return value.Value.Value;","struct Box<T>{public T Value;}","OWN2001")]
    [InlineData("Box<int> value=new(){Value=7};return value.Value;","struct Box<T> where T:class{public T Value;}","SHP3038")]
    [InlineData("Box<Leaf> value=new(){Value=new(){Value=7}};return 0;","struct Box<T> where T:struct{public T Value;}","SHP3038")]
    [InlineData("Box<Leaf> value=new(){Value=new(){Value=7}};return 0;","struct Box<T> where T:unmanaged{public T Value;}","SHP3038")]
    [InlineData("return 0;","struct Forward{public Box<Item> Value;}struct Box<T> where T:unmanaged{public T Value;}struct Item{public Leaf Value;}","SHP3038")]
    [InlineData("return 0;","struct Loop<T>{public Loop<T> Value;}","SHP3002")]
    [InlineData("Box<int> value=new(){Value=7};return value.Value;","struct Box<T>{T Value;}","SHP1006")]
    public void Invalid_instances_and_ownership_are_rejected(string body,string types,string code)
    {
        var compilation=FrontendTests.Compile(Source(body,types));Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [Fact]
    public void Unused_open_types_do_not_enter_final_layouts()
    {
        var compilation=FrontendTests.Compile(Source("return 0;","struct Box<T>{public T Value;public static T Keep(T value)=>value;}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Single(compilation.Hir!.Functions);Assert.DoesNotContain(compilation.Lir!.LayoutTypes,t=>t is TypeParameterSymbol or NamedTypeSymbol{TypeArguments.Count:>0});
    }

    [Fact]
    public void Repeated_instances_share_identity_and_distinct_arguments_keep_distinct_layouts()
    {
        var compilation=FrontendTests.Compile(Source("Box<int> a=new(){Value=7};Box<int> b=a;Box<bool> c=new(){Value=true};return c.Value?b.Value:0;","struct Box<T>{public T Value;}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var types=compilation.Lir!.LayoutTypes.OfType<NamedTypeSymbol>().Where(t=>t.TypeArguments.Count!=0).ToArray();
        Assert.Equal(2,types.Length);Assert.Equal(4,TargetLayout.Get(Assert.Single(types,t=>t.TypeArguments[0]==TypeSymbol.Int)).Size);
        Assert.Equal(1,TargetLayout.Get(Assert.Single(types,t=>t.TypeArguments[0]==TypeSymbol.Bool)).Size);
    }

    [Theory]
    [InlineData("class Growing<T>{public Growing<List<T>> Value;}")]
    [InlineData("static class Growing<T>{public static int Read()=>Growing<List<T>>.Read();}")]
    public void Expanding_types_are_bounded(string types)
    {
        var compilation=FrontendTests.Compile(Source("return 0;",types));Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP3039");
    }

    [Theory]
    [InlineData("Box<Leaf> value=new(){Value=new(){Value=7}};ref readonly Leaf item=ref Box<Leaf>.Get(in value);Box<Leaf> moved=value;return item.Value;","OWN2002")]
    [InlineData("Box<Leaf> value=new(){Value=new(){Value=7}};ref readonly Leaf item=ref Box<Leaf>.Get(in value);value.Value=new(){Value=3};return item.Value;","OWN2002")]
    public void Constructed_field_return_keeps_owner_alive(string body,string code)
    {
        var compilation=FrontendTests.Compile(Source(body,"struct Box<T>{public T Value;public static ref readonly T Get(in Box<T> value)=>ref value.Value;}"));
        Assert.False(compilation.Success);Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [Fact]
    public void Namespaces_imports_and_original_argument_context_are_preserved()
    {
        var compilation=Compilation.Create(new SourceFile("library.sp","namespace Library { public struct Box<T>{public T Value;}public struct Item{public int Value;} }"),
            new SourceFile("main.sp","using Library;static class Program{static int Main(){Box<Item> value=new(){Value=new(){Value=7}};return value.Value.Value;}}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));Assert.Equal(7,compilation.Interpret());
    }

    [Fact]
    public void Generic_method_metrics_retain_constructed_owner_name()
    {
        var timings=new BuildTimings();var compilation=Compilation.CreateWithTimings(timings,new SourceFile("metrics.sp",Source("return Box<int>.Keep<bool>(true,7);","static class Box<T>{public static T Keep<U>(U unused,T value)=>value;}")));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));compilation.EmitLlvm();
        var metric=Assert.Single(timings.GenericInstantiations);Assert.Equal("Box<int>.Keep",metric.Definition);
        Assert.Equal("Box<int>.Keep<bool>",metric.Instance);Assert.Contains(timings.GenericDefinitions,d=>d.Definition==metric.Definition && d.InstanceCount==1);
    }

    [Fact]
    public void Explicit_in_temporary_is_still_rejected()
    {
        var compilation=FrontendTests.Compile(Source("int[] values={7};ReadOnlySpan<int> view=Box<int>.View(in new Box<int>{Values=values});return view[0];",
            "struct Box<T>{public T[] Values;public static ReadOnlySpan<T> View(in Box<T> value)=>value.Values;}"));
        Assert.False(compilation.Success);Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP3004");
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Box<Leaf> value=new(){Value=new(){Value=7}};return value.Value.Value;","struct Box<T>{public T Value;}"),["a1:4","d1"]);
        yield return (Source("Box<Leaf> value=new(){Value=new(){Value=3}};Leaf old=value.Replace(new(){Value=7});return value.Value.Value;","struct Box<T>{public T Value;public T Replace(T value){T old=Value;Value=value;return old;}}"),["a1:4","a2:4","d1","d2"]);
        yield return (Source("Box<Leaf>[] values={new Box<Leaf>{Value=new Leaf{Value=7}}};return values[0].Value.Value;","struct Box<T>{public T Value;}"),["a1:8","a2:4","d2","d1"]);
    }
}
