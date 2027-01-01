using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ListConvertAllTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;using System.Collections.Generic;class Leaf{public int Value;}struct Point{public int Value;}struct Empty{}enum E{A,B}" +
        types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int allocations = 2, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        foreach (var type in new[] { "int", "sbyte", "byte", "short", "ushort", "char" })
            yield return Case(type, $$"""
                List<{{type}}> values=new(9){({{type}})1,({{type}})2,({{type}})3};
                List<int> mapped=values.ConvertAll(static value=>value+4);
                return mapped.Count==3&&mapped.Capacity==3&&mapped[0]==5&&mapped[2]==7&&values.Count==3&&values.Capacity==9?7:0;
                """);
        yield return Case("bool", "List<bool> values=new(){false,true};var mapped=values.ConvertAll(static value=>value?7:0);return mapped.Count==2&&mapped[0]==0&&mapped[1]==7?7:0;");
        yield return Case("explicit_output", "List<int> values=new(){1,7};var mapped=values.ConvertAll<byte>(converter:static value=>(byte)value);return mapped.Count==2&&mapped[1]==7?7:0;");
        yield return Case("empty_owned_output", "List<int> values=new();var mapped=values.ConvertAll(static value=>new Leaf{Value=1/value});return mapped.Count==0&&mapped.Capacity==0?7:0;", 0);
        yield return Case("reserved_empty", "List<int> values=new(7);var mapped=values.ConvertAll(static value=>1/value);return mapped.Count==0&&mapped.Capacity==0&&values.Capacity==7?7:0;", 1);
        yield return Case("cleared_prefix", "List<int> values=new(7){0};values.Clear();var mapped=values.ConvertAll(static value=>1/value);return mapped.Count==0&&values.Capacity==7?7:0;", 1);
        yield return Case("removed_prefix", "List<int> values=new(7){7,0};values.RemoveAt(1);var mapped=values.ConvertAll(static value=>49/value);return mapped.Count==1&&mapped[0]==7?7:0;");
        yield return Case("owning_objects", "List<int> values=new(){1,7};var mapped=values.ConvertAll(static value=>new Leaf{Value=value});values.Clear();return mapped.Count==2&&mapped[0].Value==1&&mapped[1].Value==7?7:0;", 4);
        yield return Case("owning_structs", "List<int> values=new(){1,7};var mapped=values.ConvertAll(static value=>new Owned{Item=new Leaf{Value=value}});return mapped.Count==2&&mapped[1].Item.Value==7?7:0;", 4, types: "struct Owned{public Leaf Item;}");
        yield return Case("owning_strings", "List<int> values=new(){1,7};var mapped=values.ConvertAll(static value=>$\"{value}\");return mapped.Count==2&&mapped[0]==\"1\"&&mapped[1]==\"7\"?7:0;", 4);
        yield return Case("owning_arrays", "List<int> values=new(){1,7};var mapped=values.ConvertAll(static value=>new int[]{value});return mapped.Count==2&&mapped[0][0]==1&&mapped[1][0]==7?7:0;", 4);
        yield return Case("delegate_output", "List<int> values=new(){1,7};var mapped=values.ConvertAll(Make);return mapped.Count==2&&mapped[0](7)&&mapped[1](7)?7:0;", methods: "static Predicate<int> Make(int ignored)=>static value=>value==7;");
        yield return Case("delegate_input", "Predicate<int> yes=static value=>true;Predicate<int> no=static value=>false;List<Predicate<int>> values=new(){yes,no};var mapped=values.ConvertAll(static match=>match(7));return mapped.Count==2&&mapped[0]&&!mapped[1]?7:0;");
        yield return Case("tuple_output", "List<int> values=new(){1,7};var mapped=values.ConvertAll(static value=>(id:value,active:value>0));return mapped.Count==2&&mapped[1].id==7&&mapped[1].active?7:0;");
        yield return Case("nullable_output", "List<int> values=new(){1,7};var mapped=values.ConvertAll(static value=>(int?)value);return mapped[1].HasValue&&mapped[1].Value==7?7:0;");
        yield return Case("enum_output", "List<int> values=new(){0,7};var mapped=values.ConvertAll(static value=>value==0?E.A:E.B);return mapped[0]==E.A&&mapped[1]==E.B?7:0;");
        yield return Case("zero_size_output", "List<int> values=new(){1,7};var mapped=values.ConvertAll(static value=>new Empty());return mapped.Count==2&&mapped.Capacity==2?7:0;", 1);
        yield return Case("zero_size_input", "List<Empty> values=new(7){new(),new()};var mapped=values.ConvertAll(static value=>7);return mapped.Count==2&&mapped[1]==7?7:0;", 1);
        yield return Case("readonly_generic", "List<short> values=new(){1,7};Converter<short,Leaf> create=static value=>new(){Value=value};var mapped=Map(in values,create);values.Clear();return mapped.Count==2&&mapped[1].Value==7?7:0;", 4, "static List<U> Map<T,U>(in List<T> values,Converter<T,U> converter)where T:unmanaged=>values.ConvertAll(converter);");
        yield return Case("shared_alias", "List<int> values=new(){7};ref readonly List<int> alias=ref values;var mapped=alias.ConvertAll(static value=>value);return mapped[0]==7&&values.Count==1?7:0;");
        yield return Case("generic_method_group", "List<int> values=new(){1,7};var mapped=values.ConvertAll(Identity);return mapped[1]==7?7:0;", methods: "static T Identity<T>(T value)=>value;");
        yield return Case("explicit_lambda_result", "List<int> values=new(){7};var mapped=values.ConvertAll(short (int value)=>(short)value);return mapped[0]==7?7:0;");
        yield return Case("block_inference", "List<int> values=new(){1,7};var mapped=values.ConvertAll(static value=>{if(value==1)return new Leaf{Value=1};return new Leaf{Value=7};});return mapped[1].Value==7?7:0;", 4);
        yield return Case("target_typed_output", "List<int> values=new(){7};var mapped=values.ConvertAll<Leaf>(static value=>new(){Value=value});return mapped[0].Value;", 3);
        yield return Case("point_input_copy", "List<Point> values=new(){new(){Value=7}};var mapped=values.ConvertAll(static value=>{value.Value=3;return value.Value;});return values[0].Value==7&&mapped[0]==3?7:0;");
        yield return Case("independent_buffers", "List<int> values=new(){7};var mapped=values.ConvertAll(static value=>value);values[0]=1;mapped[0]=3;return values[0]==1&&mapped[0]==3?7:0;");
        yield return Case("replace_source", "List<int> values=new(){6};values=values.ConvertAll(static value=>value+1);return values[0];");
        yield return Case("temporary_source", "var mapped=Make().ConvertAll(static value=>new Leaf{Value=value});return mapped[0].Value;", 3, "static List<int> Make()=>new(){7};");
        yield return Case("ignored_owning_output", "List<int> values=new(){1,7};values.ConvertAll(static value=>new Leaf{Value=value});values.Clear();return values.Count==0?7:0;", 4);
        yield return Case("factory_once", "List<int> values=new(){7};int trace=0;var mapped=Once(ref values,ref trace).ConvertAll(Build(ref trace));return trace==12&&mapped[0]==7?7:0;", methods: "static ref List<int> Once(ref List<int> values,ref int trace){trace=trace*10+1;return ref values;}static Converter<int,int> Build(ref int trace){trace=trace*10+2;return static value=>value;}");
        yield return Case("empty_factory", "List<int> values=new();int calls=0;var mapped=values.ConvertAll(Build(ref calls));return calls==1&&mapped.Count==0?7:0;", 0, "static Converter<int,int> Build(ref int calls){calls++;return static value=>value;}");
        yield return Case("shared_factory", "List<int> values=new(){7};var mapped=values.ConvertAll(Build(in values));return mapped[0];", methods: "static Converter<int,int> Build(in List<int> values)=>values.Count==1?Identity:Zero;static int Identity(int value)=>value;static int Zero(int value)=>0;");
        yield return Case("converter_first", "Converter<int,int> map=static value=>value*2;Func<int,int> add=static value=>value+1;return map(input:3)==6&&map.Invoke(input:4)==8&&add(6)==7?7:0;", 0);
        yield return Case("func_first", "Func<int,int> add=static value=>value+1;Converter<int,int> map=static value=>value*2;return add(6)==7&&map(input:3)==6?7:0;", 0);
        yield return Case("nominal_overloads", "Converter<int,int> map=static value=>value;return Pick(map);", 0, "static int Pick(Converter<int,int> map)=>7;static int Pick(Func<int,int> map)=>0;");
        yield return Case("converter_generic_inference", "Converter<int,Leaf> map=static value=>new(){Value=value};return Apply(map);", 1, "static int Apply<T>(Converter<int,T> map){var result=map(7);return 7;}");
        yield return Case("standalone_owning_input", "Converter<Leaf,int> read=static value=>value.Value;return read(new Leaf{Value=7});", 1);
        yield return Case("user_method", "Other other=default;return other.ConvertAll(7);", 0, types: "struct Other{public readonly int ConvertAll(int value)=>value;}");
        yield return ["alias", "using Map=System.Converter<int,int>;" + Source("Map map=static value=>value;return map(input:7);"), 0];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Converter_types_and_mapped_values_match_fixed_csharp(string name, string source, int allocations)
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
    [InlineData("values.ConvertAll();")]
    [InlineData("values.ConvertAll(0,static value=>value);")]
    [InlineData("values.ConvertAll(map:static value=>value);")]
    [InlineData("values.ConvertAll<int,int>(static value=>value);")]
    [InlineData("Converter<int,int> map=static value=>value;values.ConvertAll(ref map);")]
    public void Invalid_call_shapes_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new();" + body + "return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3015");
    }

    [Theory]
    [InlineData("Converter<int,int> map;values.ConvertAll(map);", "SHP2001")]
    [InlineData("List<int> moved=values;values.ConvertAll(static value=>value);", "OWN2001")]
    [InlineData("ref int first=ref values[0];values.ConvertAll(static value=>value);first=3;", "OWN2002")]
    [InlineData("values.ConvertAll(Build(ref values));", "OWN2002")]
    [InlineData("values.ConvertAll(Consume(values));", "OWN2002")]
    public void Uninitialized_values_and_source_invalidation_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(){7};" + body + "return 0;", "static Converter<int,int> Build(ref List<int> values){values.Clear();return static value=>value;}static Converter<int,int> Consume(List<int> values)=>static value=>value;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("List<Leaf> values=new();values.ConvertAll(static value=>value.Value);return 0;", "")]
    [InlineData("return 0;", "static List<U> Bad<T,U>(in List<T> values,Converter<T,U> converter)=>values.ConvertAll(converter);")]
    public void Owning_or_unproven_copy_inputs_are_rejected(string body, string methods)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3057");
    }

    [Theory]
    [InlineData("Func<int,int> map=static value=>value;values.ConvertAll(map);")]
    [InlineData("Func<int,int> map=static value=>value;values.ConvertAll<int>(map);")]
    [InlineData("values.ConvertAll<int>(null);")]
    [InlineData("values.ConvertAll<int>(default);")]
    [InlineData("values.ConvertAll(static value=>{});")]
    [InlineData("values.ConvertAll(static value=>new());")]
    [InlineData("int limit=7;values.ConvertAll(value=>value+limit);")]
    [InlineData("values.ConvertAll(static (ref int value)=>value);")]
    [InlineData("values.ConvertAll<ReadOnlySpan<int>>(static value=>new int[]{value});")]
    public void Invalid_converters_results_and_captures_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(){7};" + body + "return 0;"));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Converter_identity_is_preserved_in_layout_and_generic_matching()
    {
        var compilation = FrontendTests.Compile(Source("Converter<int,int> map=static value=>value;return map(input:7);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var converter = Assert.Single(compilation.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>(), type => type.FullName == "System.Converter<int,int>");
        Assert.True(converter.IsCopy);
        Assert.False(converter.HasDefaultValue);
        Assert.Equal(8, TargetLayout.Get(converter).Size);
        Assert.Equal(8, TargetLayout.Get(converter).Alignment);
        var mismatch = FrontendTests.Compile(Source("Func<int,int> map=static value=>value;return Apply(map);", "static int Apply<T>(Converter<int,T> map)=>7;"));
        Assert.False(mismatch.Success);
    }

    [Fact]
    public void Mapped_lists_preserve_the_existing_contiguous_element_restriction()
    {
        var compilation = FrontendTests.Compile(Source("List<int> values=new(){7};var mapped=values.ConvertAll(static value=>new List<int>(1){value});return mapped.Count;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3012");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("0,int.MinValue", "DivideByZeroException", "除数为零")]
    [InlineData("int.MinValue,0", "OverflowException", "溢出")]
    public void Callback_panics_follow_original_element_order(string values, string exception, string message)
    {
        var source = Source("List<int> values=new(){" + values + "};var mapped=values.ConvertAll(Map);return mapped.Count;", "static int Map(int value){if(value==0)return 1/value;return checked(-value);}");
        var reference = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.Equal(exception, (reference is TargetInvocationException invocation ? invocation.InnerException : reference)!.GetType().Name);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains(message, Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_conversion_transfers_owned_outputs_and_keeps_empty_results_valid(bool optimize)
    {
        var source = Source("""
            List<int> values=new(40);for(int i=0;i<33;i++)values.Add(i);
            var mapped=values.ConvertAll(static value=>new Leaf{Value=value});if(mapped.Count!=33||mapped.Capacity!=33)return 1;
            values.Clear();for(int i=0;i<33;i++)if(mapped[i].Value!=i)return 2;
            List<short> small=new(){1,7};Converter<short,Leaf> create=static value=>new(){Value=value};var generic=Map(in small,create);if(generic[1].Value!=7)return 3;
            List<int> none=new();var empty=none.ConvertAll(static value=>new Leaf{Value=1/value});if(empty.Count!=0||empty.Capacity!=0)return 4;
            var zero=small.ConvertAll(static value=>new Empty());if(zero.Count!=2)return 5;
            var owned=small.ConvertAll(static value=>new Owned{Item=new Leaf{Value=value}});if(owned[1].Item.Value!=7)return 6;
            return values.Count==0?7:8;
            """, "static List<U> Map<T,U>(in List<T> values,Converter<T,U> converter)where T:unmanaged=>values.ConvertAll(converter);", "struct Owned{public Leaf Item;}");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.InterpretWithResources().ExitCode);
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "convert-all.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
