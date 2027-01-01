using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListRemoveAllTests
{
    private const string Types = "class Leaf{public int Value;}struct Point{public int Value;}struct Empty{}enum E{A=1,B=2}";
    private static string Source(string body, string methods = "", string imports = "using System;using System.Collections.Generic;") =>
        imports + Types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 1, string methods = "", string imports = "using System;using System.Collections.Generic;") =>
        [name, Source(body, methods, imports), allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach (var type in new[] { "int", "sbyte", "byte", "short", "ushort", "char" })
            yield return Case(type, $$"""
                List<{{type}}> values=new(9){ ({{type}})1, ({{type}})2, ({{type}})3, ({{type}})2, ({{type}})4 };
                int removed=values.RemoveAll(match:static value=>value%2==0);
                return removed==3&&values.Count==2&&values.Capacity==9&&values[0]==1&&values[1]==3?7:0;
                """);
        yield return Case("bool", "List<bool> values=new(7){true,false,true,false};return values.RemoveAll(static value=>value)==2&&values.Count==2&&!values[0]&&!values[1]&&values.Capacity==7?7:0;");
        yield return Case("none", "List<int> values=new(7){1,3,5};return values.RemoveAll(static value=>value%2==0)==0&&values.Count==3&&values[0]==1&&values[1]==3&&values[2]==5?7:0;");
        yield return Case("all_then_reuse", "List<int> values=new(7){2,4,6};if(values.RemoveAll(static value=>value%2==0)!=3||values.Count!=0||values.Capacity!=7)return 1;values.Add(7);return values[0];");
        yield return Case("empty", "List<int> values=new();return values.RemoveAll(static value=>1/value==0)==0&&values.Count==0&&values.Capacity==0?7:0;", 0);
        yield return Case("reserved_empty", "List<int> values=new(7);return values.RemoveAll(static value=>1/value==0)==0&&values.Capacity==7?7:0;");
        yield return Case("cleared_prefix", "List<int> values=new(7){0};values.Clear();return values.RemoveAll(static value=>1/value==0)==0&&values.Count==0?7:0;");
        yield return Case("predicate_variable", "List<int> values=new(){1,2,3};Predicate<int> match=static value=>value==2;return values.RemoveAll(match)==1&&values.Count==2&&values[1]==3?7:0;");
        yield return Case("method_group", "List<int> values=new(){1,2,3};return values.RemoveAll(Even)==1&&values.Count==2&&values[1]==3?7:0;", methods: "static bool Even(int value)=>value%2==0;");
        yield return Case("generic_method_group", "List<int> values=new(){1,2,3};return values.RemoveAll(All<int>)==3&&values.Count==0?7:0;", methods: "static bool All<T>(T value)where T:unmanaged=>true;");
        yield return Case("unmanaged_generic", "List<short> values=new(){1,2,3};return Trim(ref values,static value=>value==2)==1&&values.Count==2&&values[1]==3?7:0;", methods:
            "static int Trim<T>(ref List<T> values,Predicate<T> match)where T:unmanaged=>values.RemoveAll(match);");
        yield return Case("callback_factory_once", "List<int> values=new(){1,2,3};int calls=0;return values.RemoveAll(Build(ref calls))==1&&calls==1&&values[1]==3?7:0;", methods:
            "static Predicate<int> Build(ref int calls){calls++;return static value=>value==2;}");
        yield return Case("empty_evaluates_factory", "List<int> values=new();int calls=0;return values.RemoveAll(Build(ref calls))==0&&calls==1?7:0;", 0, methods:
            "static Predicate<int> Build(ref int calls){calls++;return static value=>value==2;}");
        yield return Case("receiver_before_match", "List<int> values=new(){1,2,3};int trace=0;return Once(ref values,ref trace).RemoveAll(Build(ref trace))==1&&trace==12&&values[1]==3?7:0;", methods:
            "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static Predicate<int> Build(ref int trace){trace=trace*10+2;return static value=>value==2;}");
        yield return Case("shared_argument", "List<int> values=new(){1,2};return values.RemoveAll(Select(in values))==1&&values[0]==1?7:0;", methods:
            "static Predicate<int> Select(in List<int> values)=>values.Count==2?Even:All;static bool Even(int value)=>value%2==0;static bool All(int value)=>true;");
        yield return Case("temporary", "return Make().RemoveAll(static value=>value%2==0)==2?7:0;", methods: "static List<int> Make()=>new(){1,2,4};");
        yield return Case("move_after", "List<int> values=new(){1,2,3};int removed=values.RemoveAll(static value=>value==2);List<int> moved=values;return removed==1&&moved.Count==2&&moved[1]==3?7:0;");
        yield return Case("ignored", "List<int> values=new(){1,2,3};values.RemoveAll(static value=>value==2);return values.Count==2&&values[1]==3?7:0;");
        yield return Case("point_parameter_is_a_copy", "List<Point> values=new(){new(){Value=1},new(){Value=2},new(){Value=3}};int removed=values.RemoveAll(static value=>{int original=value.Value;value.Value=99;return original==2;});return removed==1&&values[0].Value==1&&values[1].Value==3?7:0;");
        yield return Case("enum", "List<E> values=new(){E.A,E.B,E.A};return values.RemoveAll(static value=>value==E.A)==2&&values.Count==1&&values[0]==E.B?7:0;");
        yield return Case("nullable", "List<int?> values=new(){null,1,2};return values.RemoveAll(static value=>!value.HasValue||value.Value==2)==2&&values.Count==1&&values[0].Value==1?7:0;");
        yield return Case("tuple", "List<(int id,bool remove)> values=new(){(1,false),(2,true),(3,false)};return values.RemoveAll(static value=>value.remove)==1&&values[0].id==1&&values[1].id==3?7:0;");
        yield return Case("zero_size", "List<Empty> values=new(7){new(),new(),new()};return values.RemoveAll(static value=>true)==3&&values.Count==0&&values.Capacity==7?7:0;", 0);
        yield return Case("predicate_element", "Predicate<int> yes=static value=>true;Predicate<int> no=static value=>false;List<Predicate<int>> values=new(){yes,no,yes};return values.RemoveAll(static match=>match(7))==2&&values.Count==1&&!values[0](7)?7:0;");
        yield return Case("callback_once_per_original_item", "List<int> values=new(7){1,2,3,4};return values.RemoveAll(Check)==2&&values.Count==2&&values[0]==1&&values[1]==3?7:0;", 5, methods:
            "static bool Check(int value){Leaf probe=new(){Value=value};return probe.Value%2==0;}");
        yield return Case("alias", "List<int> values=new(){1,2};Match match=static value=>value==2;return values.RemoveAll(match)==1&&values[0]==1?7:0;", imports:
            "using System;using System.Collections.Generic;using Match=System.Predicate<int>;");
        yield return Case("predicate_then_func", "Predicate<int> match=static value=>value==7;Func<int> read=static ()=>7;return match(obj:read())?7:0;", 0);
        yield return Case("func_then_predicate", "Func<int> read=static ()=>7;Predicate<int> match=static value=>value==7;return match.Invoke(obj:read())?7:0;", 0);
        yield return Case("predicate_generic_inference", "Predicate<int> match=static value=>value==7;return Apply(match);", 0, methods:
            "static int Apply<T>(Predicate<T> match)=>7;");
        yield return Case("nominal_overload", "Predicate<int> match=static value=>value==7;return Pick(match);", 0, methods:
            "static int Pick(Predicate<int> match)=>match(7)?7:0;static int Pick(Func<int,bool> match)=>0;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Stable_compaction_and_predicate_types_match_fixed_csharp(string name, string source, int allocations)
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
    [InlineData("List<int> values=new();values.RemoveAll();return 0;", "SHP3015")]
    [InlineData("List<int> values=new();values.RemoveAll(static value=>true,static value=>false);return 0;", "SHP3015")]
    [InlineData("List<int> values=new();values.RemoveAll(predicate:static value=>true);return 0;", "SHP3015")]
    [InlineData("List<int> values=new();Predicate<int> match=static value=>true;values.RemoveAll(ref match);return 0;", "SHP3015")]
    [InlineData("List<int> values=new();values.RemoveAll<int>(static value=>true);return 0;", "SHP3015")]
    [InlineData("List<Leaf> values=new();values.RemoveAll(static value=>true);return 0;", "SHP3057")]
    [InlineData("List<string> values=new();values.RemoveAll(static value=>true);return 0;", "SHP3057")]
    [InlineData("List<int> values;values.RemoveAll(static value=>true);return 0;", "SHP2001")]
    [InlineData("List<int> values=new();Predicate<int> match;values.RemoveAll(match);return 0;", "SHP2001")]
    [InlineData("List<int> values=new();List<int> moved=values;values.RemoveAll(static value=>true);return 0;", "OWN2001")]
    [InlineData("List<int> values=new();ref readonly List<int> alias=ref values;alias.RemoveAll(static value=>true);return 0;", "SHP3006")]
    [InlineData("List<int> values=new(){7};ref int first=ref values[0];values.RemoveAll(static value=>false);return first;", "OWN2002")]
    [InlineData("List<int> values=new(){7};var view=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(values);values.RemoveAll(static value=>false);return view[0];", "OWN2002")]
    [InlineData("List<int> values=new(){7};values.RemoveAll(Change(ref values));return 0;", "OWN2002")]
    [InlineData("List<int> values=new(){7};values.RemoveAll(Consume(values));return 0;", "OWN2002")]
    public void Invalid_shapes_ownership_and_borrows_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body,
            "static Predicate<int> Change(ref List<int> values){values.Clear();return static value=>true;}static Predicate<int> Consume(List<int> values)=>static value=>true;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("List<int> values=new();Func<int,bool> match=static value=>true;values.RemoveAll(match);return 0;")]
    [InlineData("List<int> values=new();values.RemoveAll(static value=>value+1);return 0;")]
    [InlineData("List<int> values=new();values.RemoveAll(static (short value)=>true);return 0;")]
    [InlineData("List<int> values=new();values.RemoveAll(null);return 0;")]
    [InlineData("List<int> values=new();values.RemoveAll(default(Predicate<int>));return 0;")]
    [InlineData("List<int> values=new();int threshold=7;values.RemoveAll(value=>value<threshold);return 0;")]
    [InlineData("Predicate<int> match=static value=>true;Func<int,bool> other=match;return 0;")]
    [InlineData("Func<int> read=static ()=>7;Predicate<int> other=read;return 0;")]
    public void Invalid_predicates_captures_nulls_and_nominal_conversions_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static int Bad(in List<int> values)=>values.RemoveAll(static item=>true);", "SHP3006")]
    [InlineData("static int Bad<T>(ref List<T> values,Predicate<T> match)=>values.RemoveAll(match);", "SHP3057")]
    public void Readonly_parameters_and_unproven_copy_templates_are_rejected(string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Predicate_inference_cannot_treat_func_as_the_same_generic_definition()
    {
        var compilation = FrontendTests.Compile(Source("Func<int> read=static ()=>7;return Apply(read);", "static int Apply<T>(Predicate<T> match)=>7;"));
        Assert.False(compilation.Success);
    }

    [Fact]
    public void Predicate_uses_one_pointer_and_has_no_default_value()
    {
        var compilation = FrontendTests.Compile(Source("Predicate<int> match=static item=>item==7;return match(obj:7)?7:0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var predicate = Assert.Single(compilation.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>(), type => type.FullName == "System.Predicate<int>");
        Assert.True(predicate.IsCopy);
        Assert.False(predicate.HasDefaultValue);
        Assert.Equal(8, TargetLayout.Get(predicate).Size);
        Assert.Equal(8, TargetLayout.Get(predicate).Alignment);
    }

    [Theory]
    [InlineData("0,int.MinValue", "DivideByZeroException", "除数为零")]
    [InlineData("int.MinValue,0", "OverflowException", "溢出")]
    public void Predicate_panics_follow_original_element_order(string values, string exception, string message)
    {
        var source = Source("List<int> values=new(){" + values + "};return values.RemoveAll(Check);",
            "static bool Check(int value){if(value==0)return 1/value==0;return checked(-value)==0;}");
        var reference = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.Equal(exception, (reference is TargetInvocationException invocation ? invocation.InnerException : reference)!.GetType().Name);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains(message, Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_compaction_preserves_generic_scalar_and_aggregate_values(bool optimize)
    {
        var source = Source("""
            List<int> values=new(40);for(int i=1;i<=33;i++)values.Add(i);
            if(values.RemoveAll(static value=>value%2==0)!=16||values.Count!=17||values.Capacity!=40)return 1;
            for(int i=0;i<17;i++)if(values[i]!=i*2+1)return 2;
            List<short> small=new(7){1,2,3};if(Trim(ref small,static value=>value==2)!=1||small[1]!=3)return 3;
            List<Point> points=new(7){new(){Value=1},new(){Value=2},new(){Value=3}};
            if(points.RemoveAll(static value=>{int original=value.Value;value.Value=99;return original==2;})!=1||points[1].Value!=3)return 4;
            List<bool> bits=new(7){true,false,true};if(bits.RemoveAll(static value=>value)!=2||bits[0])return 5;
            List<int?> optional=new(7){null,7};if(optional.RemoveAll(static value=>!value.HasValue)!=1||optional[0].Value!=7)return 6;
            List<Empty> empty=new(7){new(),new()};if(empty.RemoveAll(static value=>true)!=2||empty.Count!=0||empty.Capacity!=7)return 8;
            return 7;
            """, "static int Trim<T>(ref List<T> values,Predicate<T> match)where T:unmanaged=>values.RemoveAll(match);");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "remove-all.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
