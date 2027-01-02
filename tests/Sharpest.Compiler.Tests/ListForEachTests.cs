using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListForEachTests
{
    private static string Source(string body, string methods = "", string types = "", string imports = "") =>
        imports + "using System;using System.Collections.Generic;class Leaf{public int Key;}" +
        types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 1, string methods = "", string types = "", string imports = "") =>
        [name, Source(body, methods, types, imports), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("ordered_visits", "List<int> values=new(9){1,3,7};values.ForEach(static x=>{Leaf probe=new(){Key=x};int check=7/probe.Key;});return values.Count==3&&values.Capacity==9&&values[2]==7?7:0;", 4);
        yield return Case("long_enum", "List<Code> values=new(){Code.Low,Code.High};values.ForEach(static x=>{Leaf probe=new(){Key=x==Code.Low?1:7};});return values[1]==Code.High?7:0;", 3, types: "enum Code:long{Low=-9,High=0x100000007}");
        yield return Case("double", "List<double> values=new(){1.0,7.5};values.ForEach(static x=>{Leaf probe=new(){Key=(int)x};});return values[1]==7.5?7:0;", 3);
        yield return Case("nullable", "List<bool?> values=new(){true,null,false};values.ForEach(static x=>{Leaf probe=new(){Key=x.HasValue?7:1};});return values[1] is null?7:0;", 4);
        yield return Case("wide_copy", "List<Row> values=new(){new(){Key=7,A=11,B=13,C=17,D=19}};values.ForEach(static x=>{Leaf probe=new(){Key=(int)x.D};x.Key=99;});return values[0].Key==7&&values[0].D==19?7:0;", 2, types: "struct Row{public long Key,A,B,C,D;}");
        yield return Case("record", "List<Row> values=new(){new(7,true)};values.ForEach(static x=>{Leaf probe=new(){Key=x.Key};});return values[0].Active?7:0;", 2, types: "readonly record struct Row(int Key,bool Active);");
        yield return Case("tuple", "List<(int Key,bool Active)> values=new(){(7,true)};values.ForEach(static x=>{Leaf probe=new(){Key=x.Key};});return values[0].Active?7:0;", 2);
        yield return Case("delegate_elements", "List<Func<int>> values=new(){static()=>1,static()=>7};values.ForEach(static read=>{Leaf probe=new(){Key=read()};});return values[1]();", 3);
        yield return Case("required_delegate_field", "List<Row> values=new(){new(){Read=static()=>7}};values.ForEach(static x=>{Leaf probe=new(){Key=x.Read()};});return values[0].Read();", 2, types: "struct Row{public Func<int> Read;}");
        yield return Case("mutable_copy", "List<Row> values=new(){new(){Key=7}};values.ForEach(static x=>x.Key++);return values[0].Key;", types: "struct Row{public int Key;}");
        yield return Case("zero_size", "List<Unit> values=new(9){new(),new(),new()};values.ForEach(static x=>{Leaf probe=new(){Key=7};});return values.Count==3&&values.Capacity==9?7:0;", 3, types: "struct Unit{}");
        yield return Case("empty_factory", "List<int> values=new();int calls=0;values.ForEach(Build(ref calls));return calls==1?7:0;", 0, "static Action<int> Build(ref int calls){calls++;return static x=>{int fail=1/x;};}");
        yield return Case("reserved_empty", "List<int> values=new(9);values.ForEach(static x=>{int fail=1/x;});return values.Count==0&&values.Capacity==9?7:0;");
        yield return Case("cleared_prefix", "List<int> values=new(9){0};values.Clear();values.ForEach(static x=>{int fail=1/x;});return values.Capacity==9?7:0;");
        yield return Case("removed_suffix", "List<int> values=new(9){7,0};values.RemoveAt(1);values.ForEach(static x=>{Leaf probe=new(){Key=7/x};});return values.Count==1&&values.Capacity==9?7:0;", 2);
        yield return Case("readonly_generic", "List<short> values=new(){1,7};ref readonly List<short> read=ref values;Each(in read,static x=>{Leaf probe=new(){Key=x};});return values[1];", 3, "static void Each<T>(in List<T> values,Action<T> action)where T:unmanaged=>values.ForEach(action);");
        yield return Case("method_group", "List<int> values=new(){1,7};values.ForEach(action:Visit);return values[1];", 3, "static void Visit(int x){Leaf probe=new(){Key=x};}");
        yield return Case("generic_method_group", "List<int> values=new(){1,7};values.ForEach(Ignore);return values[1];", methods: "static void Ignore<T>(T value){}");
        yield return Case("anonymous_method", "List<int> values=new(){7};values.ForEach(delegate(int x){Leaf probe=new(){Key=x};});return values[0];", 2);
        yield return Case("temporary", "Make().ForEach(static x=>{Leaf probe=new(){Key=x};});return 7;", 2, "static List<int> Make()=>new(){7};");
        yield return Case("source_factory_order", "List<int> values=new(){7};int trace=0;Once(ref values,ref trace).ForEach(Build(ref trace));return trace==12?7:0;", methods: "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static Action<int> Build(ref int trace){trace=trace*10+2;return static x=>{};}");
        yield return Case("shared_factory", "List<int> values=new(){7};values.ForEach(Build(in values));return values[0];", methods: "static Action<int> Build(in List<int> values)=>Ignore;static void Ignore(int x){}");
        yield return Case("reuse_and_move", "List<int> values=new(){1};values.ForEach(static x=>{});values.Clear();values.Add(7);List<int> moved=values;return moved[0];");
        yield return Case("nested", "List<int> values=new(){1,7};values.ForEach(Visit);return values[1];", 5, "static void Visit(int x){List<int> inner=new(){x};inner.ForEach(static y=>{Leaf probe=new(){Key=y};});}");
        yield return Case("alias", "L values=new(){7};values.ForEach(static x=>{});return values[0];", imports: "using L=System.Collections.Generic.List<int>;");
        yield return Case("user_method", "Other other=default;return other.ForEach(static x=>{});", 0, types: "struct Other{public readonly int ForEach(Action<int> action)=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Visits_match_csharp_and_only_traverse_initialized_prefix(string name, string source, int allocations)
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
    [InlineData("values.ForEach();")]
    [InlineData("values.ForEach(static x=>{},static x=>{});")]
    [InlineData("values.ForEach(match:static x=>{});")]
    [InlineData("values.ForEach<int>(static x=>{});")]
    [InlineData("Action<int> action=static x=>{};values.ForEach(ref action);")]
    public void Invalid_call_shapes_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new();" + body + "return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3015");
    }

    [Theory]
    [InlineData("Action<int> action;values.ForEach(action);", "SHP2001")]
    [InlineData("List<int> moved=values;values.ForEach(static x=>{});", "OWN2001")]
    [InlineData("ref int first=ref values[0];values.ForEach(static x=>{});first=3;", "OWN2002")]
    [InlineData("values.ForEach(Build(ref values));", "OWN2002")]
    [InlineData("values.ForEach(Consume(values));", "OWN2002")]
    public void Source_invalidation_and_uninitialized_actions_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(){7};" + body + "return 0;",
            "static Action<int> Build(ref List<int> values){values.Clear();return static x=>{};}static Action<int> Consume(List<int> values)=>static x=>{};"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("List<Leaf> values=new();values.ForEach(static x=>{});return 0;", "")]
    [InlineData("return 0;", "static void Bad<T>(in List<T> values,Action<T> action)=>values.ForEach(action);")]
    public void Owning_or_unproven_copy_inputs_are_rejected(string body, string methods)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3057");
    }

    [Theory]
    [InlineData("values.ForEach(null);")]
    [InlineData("values.ForEach(default);")]
    [InlineData("Predicate<int> action=static x=>true;values.ForEach(action);")]
    [InlineData("Action<int,int> action=static (x,y)=>{};values.ForEach(action);")]
    [InlineData("values.ForEach(static x=>true);")]
    [InlineData("int key=7;values.ForEach(x=>{int item=key+x;});")]
    [InlineData("values.ForEach(static (ref int x)=>x++);")]
    [InlineData("int result=values.ForEach(static x=>{});")]
    [InlineData("Action<Action<int>> each=values.ForEach;")]
    public void Invalid_actions_captures_and_void_value_use_are_rejected(string body) =>
        Assert.False(FrontendTests.Compile(Source("List<int> values=new(){7};" + body + "return 0;")).Success);

    [Theory]
    [InlineData("0,int.MinValue", "DivideByZeroException", "除数为零")]
    [InlineData("int.MinValue,0", "OverflowException", "溢出")]
    public void Callbacks_execute_in_original_order(string values, string exception, string message)
    {
        var source = Source("List<int> values=new(){" + values + "};values.ForEach(Visit);return 0;",
            "static void Visit(int x){if(x==0){int fail=1/x;}else{int fail=checked(-x);}}");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.Equal(exception, ((error as TargetInvocationException)?.InnerException ?? error).GetType().Name);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains(message, Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_traversal_preserves_prefix_copy_values_and_zero_size_effects(bool panic)
    {
        var source = panic
            ? Source("List<Unit> values=new(9){new(),new(),new()};values.ForEach(static x=>{int zero=0;int fail=1/zero;});return 7;", types: "struct Unit{}")
            : Source("""
                List<int> values=new(9){1,3,7,0};values.RemoveAt(3);values.ForEach(static x=>{Leaf probe=new(){Key=7/x};});
                if(values.Count!=3||values.Capacity!=9)return 1;
                int trace=0;Once(ref values,ref trace).ForEach(Build(ref trace));if(trace!=12)return 2;
                List<Row> rows=new(){new(){Key=7,A=11,B=13,C=17,D=19}};rows.ForEach(static x=>{x.Key=99;int check=19/(int)x.D;});if(rows[0].Key!=7)return 3;
                List<Func<int>> readers=new(){static()=>1,static()=>7};readers.ForEach(static read=>{int check=7/read();});
                List<bool?> flags=new(){true,null,false};flags.ForEach(static x=>{Leaf probe=new(){Key=x.HasValue?7:1};});
                List<short> small=new(){1,7};Each(in small,static x=>{int check=7/x;});
                values.Clear();values.ForEach(static x=>{int fail=1/x;});values.Add(7);return values[0];
                """, "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static Action<int> Build(ref int trace){trace=trace*10+2;return static x=>{};}static void Each<T>(in List<T> values,Action<T> action)where T:unmanaged=>values.ForEach(action);",
                "struct Row{public long Key,A,B,C,D;}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        if (!panic) Assert.Equal(7, compilation.InterpretWithResources().ExitCode);
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "list-for-each.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
