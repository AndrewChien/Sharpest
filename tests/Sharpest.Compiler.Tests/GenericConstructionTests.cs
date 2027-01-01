using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class GenericConstructionTests
{
    private const string Factory = "static T Make<T>()where T:new()=>new T();";
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;class Leaf{public int Value;}" + types +
        "static class Program{static int Main(){" + body + "}" + Factory + members + "}";
    private static object[] Case(string name, string body, string members = "", string types = "", int allocations = 0) =>
        [name, Source(body, members, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("int", "return Make<int>()+7;");
        yield return Case("byte", "return Make<byte>()+7;");
        yield return Case("char", "return Make<char>()+7;");
        yield return Case("bool", "return Make<bool>()?0:7;");
        yield return Case("enum", "return (int)Make<Kind>()+7;", types: "enum Kind{Zero}");
        yield return Case("nullable", "return Make<int?>().HasValue?0:7;");
        yield return Case("implicit_struct", "return Make<Item>().Value+7;", types: "struct Item{public int Value;}");
        yield return Case("explicit_struct", "return Make<Item>().Value;", types: "struct Item{public int Value;public Item(){Value=7;}}");
        yield return Case("implicit_class", "return Make<Leaf>().Value+7;", allocations: 1);
        yield return Case("explicit_class", "return Make<Item>().Value;", types: "class Item{public int Value;public Item(){Value=7;}}", allocations: 1);
        yield return Case("member_initializer", "return Make<Item>().Value;", types: "class Item{public int Value=7;}", allocations: 1);
        yield return Case("parameterless_selected", "return Make<Item>().Value;", types: "class Item{public int Value;public Item(){Value=7;}public Item(int value=0){Value=value;}}", allocations: 1);
        yield return Case("constructor_chain", "return Make<Item>().Value;", types: "class Item{public int Value;public Item():this(7){}public Item(int value){Value=value;}}", allocations: 1);
        yield return Case("owned_class", "return Make<Owner>().Item.Value;", types: "class Owner{public Leaf Item;public Owner(){Item=new(){Value=7};}}", allocations: 2);
        yield return Case("owned_struct", "return Make<Owner>().Item.Value;", types: "struct Owner{public Leaf Item;public Owner(){Item=new(){Value=7};}}", allocations: 1);
        yield return Case("list", "List<int> values=Make<List<int>>();values.Add(7);return values[0];", allocations: 1);
        yield return Case("record", "return Make<Row>().Value+7;", types: "readonly record struct Row(int Value);");
        yield return Case("target_typed", "return Create<int>()+7;", "static T Create<T>()where T:new()=>new();");
        yield return Case("empty_initializer", "return Create<int>()+7;", "static T Create<T>()where T:new()=>new T(){};");
        yield return Case("class_constraint", "return Create<Leaf>().Value+7;", "static T Create<T>()where T:class,new()=>new T();", allocations: 1);
        yield return Case("struct_constructor", "return Create<Item>().Value;", "static T Create<T>()where T:struct=>new T();", "struct Item{public int Value;public Item(){Value=7;}}");
        yield return Case("unmanaged_constructor", "return Create<Item>().Value;", "static T Create<T>()where T:unmanaged=>new T();", "struct Item{public int Value;public Item(){Value=7;}}");
        yield return Case("default_stays_zero", "Item zero=default;return Make<Item>().Value-zero.Value;", types: "struct Item{public int Value;public Item(){Value=7;}}");
        yield return Case("forward", "return Forward<Leaf>().Value+7;", "static T Forward<T>()where T:new()=>Make<T>();", allocations: 1);
        yield return Case("forward_struct", "return Forward<int>()+7;", "static T Forward<T>()where T:struct=>Make<T>();");
        yield return Case("forward_unmanaged", "return Forward<int>()+7;", "static T Forward<T>()where T:unmanaged=>Make<T>();");
        yield return Case("forward_nullable", "return Forward<int>().HasValue?0:7;", "static T? Forward<T>()where T:struct=>Make<T?>();");
        yield return Case("local_function", "static T Create<T>()where T:new()=>new T();return Create<int>()+7;");
        yield return Case("lambda", "Func<int> create=Build<int>();return create()+7;", "static Func<T> Build<T>()where T:new()=>static()=>new T();");
        yield return Case("generic_owner", "Factory<Leaf> factory=default;return factory.Create().Value+7;", types: "struct Factory<T>where T:new(){public T Create()=>new T();}", allocations: 1);
        yield return Case("delegate_constraint", "Creator<Leaf> create=Make<Leaf>;return create().Value+7;", types: "delegate T Creator<T>()where T:new();", allocations: 1);
        yield return Case("interface_generic", "Factory factory=default;return Build<Factory,Leaf>(ref factory).Value+7;",
            "static T Build<F,T>(ref F factory)where F:IFactory where T:new()=>factory.Create<T>();",
            "interface IFactory{T Create<T>()where T:new();}struct Factory:IFactory{public U Create<U>()where U:new()=>new U();}", 1);
        yield return Case("static_interface_generic", "return Build<Factory,Leaf>().Value+7;",
            "static T Build<F,T>()where F:IFactory where T:new()=>F.Create<T>();",
            "interface IFactory{static abstract T Create<T>()where T:new();}struct Factory:IFactory{public static U Create<U>()where U:new()=>new U();}", 1);
        yield return Case("interface_combination", "return Read<Item>();", "static int Read<T>()where T:IValue,new(){T value=new();return value.Read();}",
            "interface IValue{int Read();}struct Item:IValue{public int Read()=>7;}");
        yield return Case("distinct_instances", "Item first=Make<Item>(),second=Make<Item>();first.Value=7;return second.Value==0?first.Value:0;", types: "class Item{public int Value;}", allocations: 2);
        yield return Case("replacement", "Leaf value=new(){Value=3};Reset(ref value);return value.Value+7;", "static void Reset<T>(ref T value)where T:new(){value=new T();}", allocations: 2);
        yield return Case("constructor_resources", "return Make<Item>().Value;", types: "struct Item{public int Value;public Item(){Leaf value=new(){Value=7};Value=value.Value;}}", allocations: 1);
        yield return Case("overload_constraint", "Hidden value=Hidden.Create();return Pick(value);",
            "static int Pick<T>(T value)where T:new()=>0;static int Pick<T>(in T value)=>7;",
            "class Hidden{private Hidden(){}public static Hidden Create()=>new Hidden();}", 1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Constructors_and_resources_match_csharp(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("Make<string>();return 0;", "", "")]
    [InlineData("Make<int[]>();return 0;", "", "")]
    [InlineData("Make<Func<int>>();return 0;", "", "")]
    [InlineData("Make<Item>();return 0;", "", "class Item{private Item(){}}")]
    [InlineData("Make<Item>();return 0;", "", "class Item{internal Item(){}}")]
    [InlineData("Make<Item>();return 0;", "", "class Item{public Item(int value=7){}}")]
    [InlineData("return 0;", "static T Bad<T>()=>new T();", "")]
    [InlineData("return 0;", "static T Bad<T>()where T:class=>new T();", "")]
    [InlineData("return 0;", "static T Bad<T>()where T:new()=>new T(7);", "")]
    [InlineData("return 0;", "static T Bad<T>()=>Make<T>();", "")]
    [InlineData("return 0;", "static T Bad<T>()where T:struct,new()=>new T();", "")]
    [InlineData("return 0;", "static T Bad<T>()where T:unmanaged,new()=>new T();", "")]
    [InlineData("return 0;", "static T Bad<T>()where T:new(),new()=>new T();", "")]
    [InlineData("return 0;", "static T Bad<T>()where T:new(),IValue=>new T();", "interface IValue{}")]
    [InlineData("return 0;", "", "interface IFactory{T Create<T>(T value)where T:new();}struct Factory:IFactory{public T Create<T>(T value)=>value;}")]
    [InlineData("return 0;", "", "interface IFactory{T Create<T>();}struct Factory:IFactory{public T Create<T>()where T:new()=>new T();}")]
    [InlineData("return 0;", "", "struct Needs<T>where T:new(){public int Value;}struct Invalid{public Needs<Item> Value;}class Item{private Item(){}}")]
    [InlineData("return new int(7);", "", "")]
    public void Invalid_constraints_and_construction_are_rejected_by_both_compilers(string body, string members, string types)
    {
        var source = Source(body, members, types);
        var reference = CSharpCompilation.Create("InvalidGenericConstruction",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("return 0;", "static T Bad<T>()where T:new()=>default;", "", "SHP3005")]
    [InlineData("return 0;", "static T Bad<T>()where T:new(){T first=new();T second=first;return first;}", "", "OWN2001")]
    [InlineData("return 0;", "static T Bad<T>()where T:new(){T value;return value;}", "", "SHP2001")]
    [InlineData("return 0;", "static ref T Bad<T>()where T:new(){T value=new();return ref value;}", "", "SHP3010")]
    [InlineData("Make<Owner>();return 0;", "", "class Owner{public Leaf Item;}", "SHP3007")]
    [InlineData("Make<Owner>();return 0;", "", "struct Owner{public Leaf Item;}", "SHP3007")]
    public void Construction_keeps_existing_safety_boundaries(string body, string members, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, members, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Scalar_parameterless_construction_uses_existing_zero_values()
    {
        var source = Source("return new int()+new byte()+new char()+(new bool()?0:7);");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Fact]
    public void Concrete_factory_reuses_one_instance_and_calls_the_real_constructor()
    {
        var source = Source("Item first=Make<Item>(),second=Make<Item>();return first.Value+second.Value-7;",
            types: "struct Item{public int Value;public Item(){Value=7;}}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var factory = Assert.Single(compilation.Hir!.Functions, function => function.Symbol.Name.StartsWith("Make<", StringComparison.Ordinal));
        Assert.Equal("Item", Assert.Single(factory.Symbol.TypeArguments).Name);
        var result = Assert.IsType<HirReturn>(Assert.Single(factory.Body.Statements));
        var creation = Assert.IsType<HirNewStruct>(result.Value);
        Assert.NotNull(creation.Constructor);
        Assert.Equal("<new>", creation.Constructor.Function.Name);
        compilation.EmitLlvm();
    }
}
